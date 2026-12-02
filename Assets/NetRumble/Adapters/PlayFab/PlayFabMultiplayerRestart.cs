// The restart of only Party and the PlayFab Multiplayer library, over the PlayFab adapter's restart, for the shared
// cleanup. Ported from Godot NetRumble party_service.gd.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform;
using NetRumble.Platform.Networking;
using IMonotonicClock = NetRumble.Platform.IMonotonicClock;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// Starts the PlayFab adapter's restart of the multiplayer services with a time limit,
    /// as <see cref="KitRuntime.RestartMultiplayerServices"/> does. The restart of the shared cleanup
    /// starts the PlayFab adapter through this seam, so a development run can plant a failed restart.
    /// </summary>
    internal delegate KitResult MultiplayerRestartCall(TimeSpan timeLimit, out OperationHandle operation);

    /// <summary>How a restart of the multiplayer services ended. It holds codes, a count and a time only.</summary>
    public readonly struct MultiplayerRestartEnd
    {
        internal MultiplayerRestartEnd(bool confirmed, string? kitError, int code, int recoveryEpoch, TimeSpan duration)
        {
            Confirmed = confirmed;
            KitError = kitError;
            Code = code;
            RecoveryEpoch = recoveryEpoch;
            Duration = duration;
        }

        /// <summary>
        /// True when the PlayFab adapter confirmed the restart: both services stopped, and neither reports that it
        /// still runs.
        /// </summary>
        public bool Confirmed { get; }

        /// <summary>
        /// The name of the PlayFab adapter's error code of a restart that failed or that the PlayFab adapter refused,
        /// or null.
        /// </summary>
        public string? KitError { get; }

        /// <summary>The HRESULT of a stop that failed, or 0.</summary>
        public int Code { get; }

        /// <summary>How many restarts are confirmed since the game started, this one included.</summary>
        public int RecoveryEpoch { get; }

        /// <summary>How long the restart took, from the request of the shared cleanup to its end.</summary>
        public TimeSpan Duration { get; }
    }

    /// <summary>
    /// NetRumble's restart of the multiplayer services (<see cref="IMultiplayerRestart"/>) over the PlayFab
    /// adapter's <see cref="KitRuntime.RestartMultiplayerServices"/>: Party, and the PlayFab Multiplayer library
    /// of the lobbies and the matchmaking. It never touches the PlayFab sign-in, the account or the saves.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The start.</b> <see cref="Start"/> only asks for a restart. The next update calls the PlayFab adapter,
    /// after the PlayFab adapter's pump, so a restart never starts inside an event of a service.
    /// While the PlayFab adapter refuses with a retry hint, the update asks again in each frame,
    /// and the caller's deadline bounds the wait. Any other refusal fails the restart at once.
    /// </para>
    /// <para>
    /// <b>The time limit.</b> The PlayFab adapter gets the limit that it suggests,
    /// <see cref="KitRuntime.DefaultMultiplayerRestartTimeLimitSeconds"/> (10 s), which is shorter
    /// than a pass of the shared cleanup. At that limit, the PlayFab adapter stops each late service at once,
    /// as its shutdown does, and it ends the restart with the result of those stops.
    /// So the PlayFab adapter answers before the end of the pass, and the cleanup still decides on an answer that it
    /// sees late.
    /// </para>
    /// <para>
    /// <b>The proof.</b> A restart is confirmed only when the PlayFab adapter's operation ends with success:
    /// the stop of the library and the cleanup of Party have returned, and neither service reports that it still runs.
    /// Then <see cref="RecoveryEpoch"/> goes up by one, and the multiplayer side ends the debt of
    /// everything from before the restart: the Party networks end, and no leave of them stays owed.
    /// A failure, a refusal, <c>ShutDown</c> and a handle that no longer refers to its
    /// operation fail the restart, which proves nothing. The adapter never cancels a restart,
    /// because a cancel ends only the operation, while the services stay stopped until each stop has returned.
    /// </para>
    /// <para>
    /// The multiplayer side makes one, and calls <see cref="Update"/> once a frame,
    /// after the PlayFab adapter's pump and after the other adapters. Use it on the main thread only.
    /// It writes no log line: the PlayFab adapter logs the start, the end and each failure,
    /// and <see cref="Began"/> and <see cref="Ended"/> give the start-up codes, a count and a time only.
    /// </para>
    /// </remarks>
    public sealed class PlayFabMultiplayerRestart : IMultiplayerRestart
    {
        private static readonly TimeSpan KitTimeLimit =
            TimeSpan.FromSeconds(KitRuntime.DefaultMultiplayerRestartTimeLimitSeconds);

        private readonly MultiplayerRestartCall _restartServices;
        private readonly IMonotonicClock _clock;
        private readonly Action _confirmed;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private RestartState _state = RestartState.NotStarted;
        private int _recoveryEpoch;
        private bool _startWanted;
        private long _askedAt;
        private OperationHandle _operation;
        private bool _hasOperation;

        /// <param name="restartServices">
        /// The PlayFab adapter's restart of the multiplayer services:
        /// <see cref="KitRuntime.RestartMultiplayerServices"/> of the running the PlayFab adapter, or a planted one.
        /// </param>
        /// <param name="clock">The clock of the time of each restart.</param>
        /// <param name="confirmed">
        /// What the multiplayer side does right after a confirmed restart:
        /// it ends the debt of everything from before it.
        /// </param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        internal PlayFabMultiplayerRestart(
            MultiplayerRestartCall restartServices,
            IMonotonicClock clock,
            Action confirmed)
        {
            _restartServices = restartServices ?? throw new ArgumentNullException(nameof(restartServices));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _confirmed = confirmed ?? throw new ArgumentNullException(nameof(confirmed));
        }

        /// <summary>The PlayFab adapter took a restart. Raised once for each restart that the PlayFab adapter
        /// started.</summary>
        public event Action? Began;

        /// <summary>
        /// A restart ended: the PlayFab adapter confirmed it, it failed, or the PlayFab adapter refused it. Raised once
        /// for each
        /// <see cref="Start"/> that asked for a restart, from <see cref="Update"/>.
        /// </summary>
        public event Action<MultiplayerRestartEnd>? Ended;

        /// <inheritdoc />
        public RestartState State
        {
            get
            {
                _thread.Verify();
                return _state;
            }
        }

        /// <inheritdoc />
        public int RecoveryEpoch
        {
            get
            {
                _thread.Verify();
                return _recoveryEpoch;
            }
        }

        /// <inheritdoc />
        public void Start()
        {
            _thread.Verify();

            if (_state == RestartState.Running)
            {
                return;
            }

            _state = RestartState.Running;
            _startWanted = true;
            _askedAt = _clock.NowMilliseconds;
        }

        /// <summary>
        /// Starts in the PlayFab adapter the restart that <see cref="Start"/> asked for,
        /// and reads the end of a restart that runs. Call it once a frame, after the PlayFab adapter's pump.
        /// </summary>
        public void Update()
        {
            _thread.Verify();

            if (_startWanted)
            {
                StartInKit();
            }
            else if (_hasOperation)
            {
                ReadEnd();
            }
        }

        private void StartInKit()
        {
            var started = _restartServices(KitTimeLimit, out var operation);

            if (started.Succeeded)
            {
                _startWanted = false;
                _operation = operation;
                _hasOperation = true;
                Began?.Invoke();
                return;
            }

            // Inside the PlayFab adapter's pump, or while its own restart still runs: the next frame asks again.
            if (KitResults.IsWorthRetry(started))
            {
                return;
            }

            _startWanted = false;
            End(started);
        }

        private void ReadEnd()
        {
            if (!_operation.TryGetResult(out var ended))
            {
                // A handle that no longer refers to its operation has no result, so nothing proves the restart.
                if (_operation.Status == OperationStatus.Invalid)
                {
                    _hasOperation = false;
                    End(KitResult.Failure(KitErrorCode.InvalidHandle));
                }

                return;
            }

            _ = _operation.Release();
            _hasOperation = false;
            End(ended);
        }

        // Only the PlayFab adapter's success confirms the restart. Every other end proves nothing.
        private void End(KitResult result)
        {
            if (result.Succeeded)
            {
                _recoveryEpoch++;
                _state = RestartState.Confirmed;
                _confirmed();
            }
            else
            {
                _state = RestartState.Failed;
            }

            var duration = TimeSpan.FromMilliseconds(_clock.NowMilliseconds - _askedAt);
            var kitError = result.Succeeded ? null : result.Code.ToString();
            Ended?.Invoke(
                new MultiplayerRestartEnd(result.Succeeded, kitError, result.HResult, _recoveryEpoch, duration));
        }
    }
}
