// The one writer of the player's rich presence: it follows what the player does, one write at a time, only on a change.
// Ported from Godot NetRumble services.gd, activity_service.gd
// and platform_session.gd.
#nullable enable

using System;
using NetRumble.Platform;
using NetRumble.Platform.Social;

namespace NetRumble.Core.Online
{
    /// <summary>The end of one write of the player's presence, for the log.</summary>
    /// <remarks><see cref="ToString"/> gives the log line, which names no player.</remarks>
    public readonly struct PresenceWriteResult
    {
        internal PresenceWriteResult(PresenceState state, PlatformResult outcome, bool forEarlierAccount)
        {
            State = state;
            Outcome = outcome;
            ForEarlierAccount = forEarlierAccount;
        }

        /// <summary>The state that the write set.</summary>
        public PresenceState State { get; }

        /// <summary>How the write ended.</summary>
        public PlatformResult Outcome { get; }

        /// <summary>True when the account changed while the write ran. The publisher then ignored the result.</summary>
        public bool ForEarlierAccount { get; }

        /// <summary>The result as one log line.</summary>
        public override string ToString()
            => State + " " + Outcome + (ForEarlierAccount ? " (for an earlier account)" : string.Empty);
    }

    /// <summary>
    /// The one writer of the signed-in player's rich presence. At each tick, the start-up gives it the state
    /// of what the player does, and it brings the platform's presence to that state, one write at a time.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Only a change writes.</b> The publisher keeps the state that the service last confirmed.
    /// A tick with that state writes nothing, so the presence costs one write for each change
    /// of what the player does. A write that the service did not confirm may still have landed,
    /// so after it the service's state is unknown, and the next other state writes again.
    /// </para>
    /// <para>
    /// <b>One write at a time.</b> A new write starts only after the earlier one ended,
    /// and it takes the state of the tick that starts it. So an older state never
    /// lands after a newer one, and the states between two writes cost nothing.
    /// </para>
    /// <para>
    /// <b>No retry.</b> XBOX services try each call again within their own limits, so a failed answer stands:
    /// the publisher writes that state again only after another state was wanted, as Godot NetRumble writes
    /// only at its points. A state that the title does not define fails at the service, once for each change.
    /// </para>
    /// <para>
    /// <b>Life.</b> The start-up makes one publisher for each writer, ticks it at each frame while its
    /// kind of player is signed in, forgets the service's state at each change of the signed-in player,
    /// and retires it at a quit, when the quit's drain waits while <see cref="HasWorkLeft"/> is true.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    public sealed class PresencePublisher
    {
        private readonly IPresenceWriter _writer;

        // The state that the service last confirmed for the current account, or none while it is unknown.
        private PresenceState _confirmed;

        // The state whose last write failed, or none. It is not written again while it stays the wanted state.
        private PresenceState _failed;

        private RequestId _write;
        private PresenceState _writeState;
        private int _writeEpoch;
        private int _epoch;
        private bool _retired;
        private int _writesBegun;
        private int _writesEnded;

        /// <param name="writer">The writer of the player's presence.</param>
        /// <exception cref="ArgumentNullException"><paramref name="writer"/> is null.</exception>
        public PresencePublisher(IPresenceWriter writer)
        {
            _writer = writer ?? throw new ArgumentNullException(nameof(writer));
            _writer.Completed += OnWriteCompleted;
        }

        /// <summary>
        /// A write ended. Raised once for each write, also for one that ended after a change of account.
        /// </summary>
        public event Action<PresenceWriteResult>? WriteEnded;

        /// <summary>
        /// The writes that began. With <see cref="WritesEnded"/>, the log shows a write that never ends.
        /// </summary>
        public int WritesBegun => _writesBegun;

        /// <summary>The writes that ended.</summary>
        public int WritesEnded => _writesEnded;

        /// <summary>
        /// True while a write runs. The quit's drain waits while it is true, within the drain's deadline.
        /// </summary>
        public bool HasWorkLeft => !_write.IsNone;

        /// <summary>
        /// Brings the presence toward <paramref name="wanted"/>. Call it once at each frame,
        /// with the state of what the player does now. Starts a write only when no write runs,
        /// and the state differs from the state that the service confirmed.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="wanted"/> is not a state.</exception>
        public void Tick(PresenceState wanted)
        {
            if (!PresenceStates.IsState(wanted))
            {
                throw new ArgumentOutOfRangeException(nameof(wanted), "Not a presence state.");
            }

            // Another wanted state ends the wait after a failed write.
            if (wanted != _failed)
            {
                _failed = default;
            }

            if (_retired || !_write.IsNone || wanted == _confirmed || wanted == _failed)
            {
                return;
            }

            StartWrite(wanted);
        }

        /// <summary>
        /// The signed-in player changed: the presence of the earlier account is out of reach,
        /// so the next account starts with an unknown state, and the publisher
        /// ignores the answer of a write that still runs for the earlier account.
        /// </summary>
        public void ForgetAccount()
        {
            _epoch++;
            _confirmed = default;
            _failed = default;
        }

        /// <summary>
        /// The game quits: no write starts from now on, because the platform drops the presence of a game that ends.
        /// A write that runs still ends, and the publisher takes its answer.
        /// </summary>
        public void Retire() => _retired = true;

        private void StartWrite(PresenceState state)
        {
            var request = _writer.Set(state);

            // A write that the service does not confirm may still land,
            // so what the service has is unknown until the answer.
            _confirmed = default;
            _write = request;
            _writeState = state;
            _writeEpoch = _epoch;
            _writesBegun++;
        }

        private void OnWriteCompleted(RequestId request, PlatformResult result)
        {
            if (request.IsNone || request != _write)
            {
                return;
            }

            _write = RequestId.None;
            _writesEnded++;
            var forEarlierAccount = _writeEpoch != _epoch;

            if (!forEarlierAccount)
            {
                TakeResult(result);
            }

            WriteEnded?.Invoke(new PresenceWriteResult(_writeState, result, forEarlierAccount));
        }

        private void TakeResult(PlatformResult result)
        {
            if (result.Succeeded)
            {
                _confirmed = _writeState;
                return;
            }

            _failed = _writeState;
        }
    }
}
