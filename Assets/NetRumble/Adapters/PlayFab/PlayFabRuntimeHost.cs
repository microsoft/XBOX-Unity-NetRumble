// Starts the PlayFab adapter for the game, pumps it once a frame, and shuts it down before the XBOX side stops.
// Godot NetRumble starts PlayFab in identity_service.gd and ends it in services.gd.
#nullable enable

using System;
using System.Diagnostics;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.PlayFab.SignIn;
using NetRumble.Adapters.Xbox;
using NetRumble.Platform;
using NetRumble.Platform.Networking;
using UnityEngine;
using ConnectivityStatus = NetRumble.Platform.Networking.ConnectivityStatus;
using Debug = UnityEngine.Debug;
using KitConnectivityStatus = NetRumble.Adapters.PlayFab.Runtime.ConnectivityStatus;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// The game's owner of the PlayFab adapter. It starts the PlayFab adapter with NetRumble's settings asset and
    /// the GDK task queue of the Gaming Runtime host, makes the PlayFab sign-in, pumps the PlayFab adapter
    /// once a frame, and shuts the PlayFab adapter down before the XBOX side stops.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The start.</b> The PlayFab adapter checks that the Gaming Runtime runs, so start the host of the
    /// Gaming Runtime first. Then <see cref="Start"/> loads the one settings asset, at the Resources
    /// path <c>NetRumble/PlayFabAdapterSettings</c>, and creates the PlayFab adapter runtime with a
    /// dispatcher of the host's GDK task queue. Right after that, it creates the PlayFab sign-in,
    /// with the PlayFab adapter's default time limit for each operation. The PlayFab adapter makes its pools when it
    /// starts, so the host starts it at start-up, not at the first sign-in. The multiplayer side
    /// (<see cref="PlayFabMultiplayer"/>) then adds its subsystems after the sign-in, so the PlayFab adapter's
    /// shutdown, which goes in reverse order, ends them before the sign-in.
    /// </para>
    /// <para>
    /// <b>The pump.</b> The host pumps the PlayFab adapter itself, in <see cref="Pump"/>. So the start-up
    /// orders the work of each frame in one place: the GDK callbacks, the XBOX user, the PlayFab adapter,
    /// and then the sign-in services. The results of the PlayFab adapter reach the game during the pump.
    /// </para>
    /// <para>
    /// <b>The end.</b> <see cref="Stop"/> follows the order that the PlayFab adapter asks for. The PlayFab adapter
    /// shuts down first: the PlayFab sign-in closes the player's entity, and then PlayFab services
    /// close. Only after a shutdown that ends with success does the host let the XBOX side stop:
    /// the XBOX user closes its handle, which the PlayFab sign-in borrows, and then the host of the
    /// Gaming Runtime closes its queue and stops the runtime, once every GDK call of the game has
    /// called back. When native work of the PlayFab adapter still
    /// runs after its time limit, the Gaming Runtime and its queue stay open, because the PlayFab adapter
    /// still runs GDK callbacks through the dispatcher. In the Editor, the host then waits in Edit
    /// Mode, and it lets the XBOX side stop when the PlayFab adapter has ended that work. In a player, the
    /// game quits at that point, so the XBOX side stays open until the process ends.
    /// </para>
    /// <para>
    /// <b>A later session.</b> Until the XBOX side has stopped, the host of the Gaming Runtime of
    /// this session owns the runtime, so a later Play Mode session does not start the runtime
    /// again, and it has no XBOX or PlayFab services. This session keeps the XBOX side to its end:
    /// when the wait ends during a later session, this host still lets it stop. When the PlayFab adapter
    /// cannot confirm that its work has ended, the XBOX side stays open, and no later session of
    /// the process starts it again.
    /// </para>
    /// <para>
    /// The host writes only fixed text to the log. The results of the PlayFab adapter hold codes and
    /// HRESULTs, never an ID or a token. It gives the codes of its start and the end of the
    /// shutdown to the start-up (<see cref="StartCode"/>, <see cref="ShutdownEnded"/>), which writes
    /// the outcome lines. Use the host on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class PlayFabRuntimeHost
    {
        // NetRumble's settings asset sits in a Resources folder among NetRumble's own assets.
        private const string SettingsPath = "NetRumble/PlayFabAdapterSettings";

        private const string XboxSideKeptAfterFailedStart =
            "NetRumble: the PlayFab adapter did not start, and it can still be closing what it started. "
                + "So the XBOX user and the Xbox Gaming Runtime stay open, "
            + "and no later session of this process starts the XBOX and PlayFab services." + RestartToUseThemAgain;

        private const string XboxSideKeptAfterShutdown =
            "NetRumble: the PlayFab adapter could not confirm that its shutdown closed everything. "
                + "So the XBOX user and the Xbox Gaming Runtime stay open, "
            + "and no later session of this process starts the XBOX and PlayFab "
                + "services." + RestartToUseThemAgain + " ";

#if UNITY_EDITOR
        private const string RestartToUseThemAgain = " Restart the Editor to use them again.";

        private const string KitShutDownAfterWait =
            "NetRumble: the PlayFab adapter has ended its shutdown after the wait, so the XBOX side of the last Play "
                + "Mode session stops now. "
            + "A later line of the log says when the Xbox Gaming Runtime has stopped.";
#else
        private const string RestartToUseThemAgain = "";

        private const string XboxSideKeptWhileNativeWorkRuns =
            "NetRumble: the PlayFab adapter still waits for its native work as the game quits. "
                + "So the XBOX user and the Xbox Gaming Runtime stay open until the process ends.";
#endif

        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private readonly GamingRuntimeHost _gamingRuntime;
        private readonly GdkQueueDispatcher _completions;
        private readonly Stopwatch _stopClock = new Stopwatch();
        private KitRuntime? _runtime;
        private bool _started;
        private bool _stopped;

        // True after a failed creation of the PlayFab adapter runtime. That runtime closes what it started, but its
        // native work can outlive the call, and the host cannot see when it ends. So the XBOX side stays open at the
        // end.
        private bool _createFailed;
#if UNITY_EDITOR
        private KitRuntime? _drainingRuntime;
        private Action? _afterDrain;
#endif

        // The call of the PlayFab adapter's shutdown in Stop.
        // Only a development run gives another call.
        private readonly KitShutdownCall _shutdown;

        /// <param name="gamingRuntime">
        /// The host of the Gaming Runtime. The PlayFab adapter needs the runtime, and at its shutdown it runs
        /// GDK callbacks on the host's queue.
        /// </param>
        /// <param name="xboxUsers">The XBOX user of the game.
        /// The PlayFab sign-in borrows the handle of its user.</param>
        public PlayFabRuntimeHost(GamingRuntimeHost gamingRuntime, XboxUsers xboxUsers)
            : this(gamingRuntime, xboxUsers, runtime => runtime.Shutdown())
        {
        }

        /// <param name="gamingRuntime">The host of the Gaming Runtime.</param>
        /// <param name="xboxUsers">The XBOX user of the game.</param>
        /// <param name="shutdown">The call of the PlayFab adapter's shutdown in <see cref="Stop"/>.</param>
        internal PlayFabRuntimeHost(GamingRuntimeHost gamingRuntime, XboxUsers xboxUsers, KitShutdownCall shutdown)
        {
            _gamingRuntime = gamingRuntime ?? throw new ArgumentNullException(nameof(gamingRuntime));
            _completions = new GdkQueueDispatcher(gamingRuntime);
            XboxIdentity = new XboxIdentityBridge(xboxUsers ?? throw new ArgumentNullException(nameof(xboxUsers)));
            _shutdown = shutdown ?? throw new ArgumentNullException(nameof(shutdown));
        }

        /// <summary>The call of the PlayFab adapter's shutdown, which gives its outcome.</summary>
        internal delegate KitResult KitShutdownCall(KitRuntime runtime);

        /// <summary>
        /// The end of the PlayFab adapter's shutdown: in <see cref="Stop"/>, and in the Editor also when the PlayFab
        /// adapter has ended the native work of its shutdown after Play Mode. It comes before the XBOX side stops.
        /// Only the start-up listens: for its outcome lines, and in a Windows player for the end of the
        /// process after a shutdown that kept the XBOX side open. So a handler only records the end.
        /// </summary>
        public event Action<PlayFabShutdown>? ShutdownEnded;

        /// <summary>
        /// The HRESULT of the PlayFab adapter call that made <see cref="Start"/> fail, or 0.
        /// The start-up writes it in its outcome line, in place of the raw detail of the result.
        /// </summary>
        public int StartCode { get; private set; }

        /// <summary>
        /// The name of the PlayFab adapter's error code of the call that made <see cref="Start"/> fail, or null.
        /// </summary>
        public string? StartKitError { get; private set; }

        /// <summary>
        /// The PlayFab sign-in, or null when the PlayFab adapter does not run. The online account starts the
        /// XBOX sign-in on it with <see cref="XboxIdentity"/>.
        /// </summary>
        internal PlayerSignIn? SignIn { get; private set; }

        /// <summary>
        /// NetRumble's identity for the PlayFab sign-in. It lends the PlayFab adapter the handle of the XBOX
        /// user.
        /// </summary>
        internal IXboxIdentity XboxIdentity { get; }

        /// <summary>
        /// The running the PlayFab adapter runtime, or null when the PlayFab adapter does not run. The multiplayer side
        /// (<see cref="PlayFabMultiplayer"/>) adds its subsystems to it, after the sign-in.
        /// </summary>
        internal KitRuntime? Runtime => _runtime is { State: KitRuntimeState.Running } runtime ? runtime : null;

        /// <summary>
        /// The host of the Gaming Runtime, whose queue runs the callbacks of the game's XBOX services calls.
        /// </summary>
        internal GamingRuntimeHost GamingRuntime => _gamingRuntime;

        /// <summary>
        /// Starts the PlayFab adapter and the PlayFab sign-in. Call it once, after the start of the host of
        /// the Gaming Runtime.
        /// </summary>
        /// <returns>
        /// Ok when both run. Unavailable when the Gaming Runtime does not run, or when this build has
        /// no sign-in that the settings turn on. Failed when the settings asset is missing, or when
        /// the PlayFab adapter did not start. A failed result names the PlayFab adapter call and its code for the
        /// log, and the PlayFab adapter writes its own reason to the Unity console.
        /// </returns>
        /// <exception cref="InvalidOperationException">The host has started before.</exception>
        public PlatformResult Start()
        {
            _thread.Verify();

            if (_started)
            {
                throw new InvalidOperationException("The PlayFab adapter host starts only once.");
            }

            _started = true;

            // The PlayFab adapter writes an error to the console when the Gaming Runtime does not run. Without the
            // runtime the game has no XBOX sign-in at all, so the host does not start the PlayFab adapter then.
            if (!_gamingRuntime.IsRunning)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    "The Xbox Gaming Runtime does not run, so the PlayFab adapter does not start.");
            }

            var settings = Resources.Load<KitSettings>(SettingsPath);

            if (settings == null)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Failed,
                    $"No PlayFab adapter settings asset is at the Resources path {SettingsPath}.");
            }

            var created = KitRuntime.Create(settings, _completions, KitPumpMode.Manual, out var runtime);

            if (created.Failed)
            {
                _createFailed = true;
                KeepStartCode(created);
                return PlatformResult.Fail(PlatformStatus.Failed, KitCallText.Describe("KitRuntime.Create", created));
            }

            _runtime = runtime;
            var signInCreated = PlayerSignIn.Create(
                runtime,
                TimeSpan.FromSeconds(PlayerSignIn.DefaultOperationTimeoutSeconds),
                out var signIn);

            if (signInCreated.Failed)
            {
                // The PlayFab adapter then runs without a sign-in, until Stop shuts it down.
                var status = signInCreated.Code == KitErrorCode.FeatureUnavailable
                    ? PlatformStatus.Unavailable
                    : PlatformStatus.Failed;
                KeepStartCode(signInCreated);
                return PlatformResult.Fail(status, KitCallText.Describe("PlayerSignIn.Create", signInCreated));
            }

            SignIn = signIn;
            return PlatformResult.Ok();
        }

        /// <summary>
        /// Runs the work of one frame of the PlayFab adapter. The start-up calls it once a frame, after the
        /// GDK callbacks and the update of the XBOX user.
        /// </summary>
        /// <remarks>
        /// It does nothing while the PlayFab adapter does not run. For example, when the game wants to quit,
        /// the PlayFab adapter shuts down by itself, and its pump then stops.
        /// </remarks>
        public void Pump()
        {
            _thread.Verify();

            // The pump fails only when the PlayFab adapter no longer runs, or when a call comes from inside its own
            // pump. The check rules out the first, and NetRumble never makes the second.
            if (_runtime is { State: KitRuntimeState.Running } runtime)
            {
                _ = runtime.Pump();
            }
        }

        /// <summary>
        /// Reads the PlayFab adapter's connectivity gate now: the one gate of online play,
        /// which says "offline" only when the platform's hint is sure. Unknown while the PlayFab adapter does not run.
        /// Each read makes one object in Unity's GDK package, so read it at a low rate, never each frame.
        /// </summary>
        internal ConnectivityStatus ReadConnectivity()
        {
            _thread.Verify();

            if (_runtime is not { State: KitRuntimeState.Running } runtime)
            {
                return ConnectivityStatus.Unknown;
            }

            return runtime.Connectivity.ReadStatus() switch
            {
                KitConnectivityStatus.Online => ConnectivityStatus.Online,
                KitConnectivityStatus.NoNetwork => ConnectivityStatus.NoNetwork,
                KitConnectivityStatus.NoInternet => ConnectivityStatus.NoInternet,
                _ => ConnectivityStatus.Unknown,
            };
        }

        /// <summary>
        /// Tells the PlayFab adapter that the platform suspends the game. The PlayFab adapter drops its online sessions
        /// at once and waits for nothing. In its first pump after the resume, it ends each dropped session with
        /// the reason Suspended. Call it from the suspend handler, on the main thread, outside the pump.
        /// </summary>
        /// <returns>
        /// Ok when the PlayFab adapter took the suspend. Unavailable when the PlayFab adapter does not run.
        /// Failed when the PlayFab adapter refused it; the raw detail names the call and its code.
        /// </returns>
        public PlatformResult Suspend()
        {
            _thread.Verify();

            if (_runtime is not { State: KitRuntimeState.Running } runtime)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    "The PlayFab adapter does not run, so it has no online session to drop.");
            }

            var suspended = runtime.Suspend();
            return suspended.Succeeded
                ? PlatformResult.Ok()
                : PlatformResult.Fail(PlatformStatus.Failed, KitCallText.Describe("KitRuntime.Suspend", suspended));
        }

        /// <summary>
        /// Shuts the PlayFab adapter down, and then lets the XBOX side stop. Call it once, at the end,
        /// outside the pump and outside GDK callbacks. A second call does nothing.
        /// </summary>
        /// <param name="afterPlayFabAdapter">
        /// The stop of the XBOX side: the XBOX user, and then the host of the Gaming Runtime. The host
        /// calls it once: when the PlayFab adapter has shut down with success, or when the PlayFab adapter never
        /// started. It never calls it while native work of the PlayFab adapter can still run. In the Editor,
        /// that call can come after Play Mode has stopped, also during a later Play Mode session,
        /// which has not started the Gaming Runtime because this session still owns it.
        /// </param>
        public void Stop(Action afterPlayFabAdapter)
        {
            _thread.Verify();

            if (afterPlayFabAdapter is null)
            {
                throw new ArgumentNullException(nameof(afterPlayFabAdapter));
            }

            if (_stopped)
            {
                return;
            }

            _stopped = true;
            _stopClock.Start();
            SignIn = null;

            if (_createFailed)
            {
                Debug.LogWarning(XboxSideKeptAfterFailedStart);
                ReportShutdown(ShutdownOutcome.StartFailed, KitResult.Success);
                return;
            }

            var runtime = _runtime;
            _runtime = null;

            if (runtime is null)
            {
                ReportShutdown(ShutdownOutcome.NotRunning, KitResult.Success);
                afterPlayFabAdapter();
                return;
            }

            // The call blocks until the PlayFab adapter has closed everything, or until its time limit passes.
            // The PlayFab adapter shuts down by itself when the game quits or Play Mode stops. After such a shutdown,
            // the call gives its outcome, or, while native work still runs, it waits for that work again, up to the
            // time limit.
            var outcome = _shutdown(runtime);

            if (runtime.State == KitRuntimeState.ShuttingDown)
            {
                ReportShutdown(ShutdownOutcome.NativeWorkRuns, outcome);
                KeepXboxSideWhileNativeWorkRuns(runtime, afterPlayFabAdapter);
                return;
            }

            FinishStop(outcome, afterPlayFabAdapter);
        }

        /// <summary>
        /// Lets the XBOX side stop after a shutdown that ended with success. After any other outcome, it stays open.
        /// </summary>
        private void FinishStop(KitResult outcome, Action afterPlayFabAdapter)
        {
            if (outcome.Succeeded)
            {
                ReportShutdown(ShutdownOutcome.Worked, outcome);
                afterPlayFabAdapter();
                return;
            }

            ReportShutdown(ShutdownOutcome.NotConfirmed, outcome);
            Debug.LogWarning(XboxSideKeptAfterShutdown + KitCallText.Describe("KitRuntime.Shutdown", outcome));
        }

        private void KeepStartCode(KitResult failed)
        {
            StartCode = failed.HResult;
            StartKitError = failed.Code.ToString();
        }

        /// <summary>Tells the start-up how the shutdown ended, with its codes, before the XBOX side stops.</summary>
        private void ReportShutdown(ShutdownOutcome outcome, KitResult result)
        {
            var kitError = result.Failed ? result.Code.ToString() : null;
            ShutdownEnded?.Invoke(new PlayFabShutdown(outcome, result.HResult, kitError, _stopClock.Elapsed));
        }

        /// <summary>Keeps the Gaming Runtime and its queue open while native work of the PlayFab adapter still
        /// runs.</summary>
        private void KeepXboxSideWhileNativeWorkRuns(KitRuntime runtime, Action afterPlayFabAdapter)
        {
#if UNITY_EDITOR
            // After Play Mode, the PlayFab adapter keeps waiting in Edit Mode, and the Editor's update checks when that
            // wait ends. A script reload would remove this code first, so the check also runs right before a reload.
            _drainingRuntime = runtime;
            _afterDrain = afterPlayFabAdapter;
            UnityEditor.EditorApplication.update += StopXboxSideAfterDrain;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += StopXboxSideAfterDrain;
#else
            // In a player, the start-up stops only when the game quits,
            // and the PlayFab adapter has held the quit back for its time limit.
            Debug.LogWarning(XboxSideKeptWhileNativeWorkRuns);
#endif
        }

#if UNITY_EDITOR
        /// <summary>
        /// Runs at each Editor update, and right before a script reload, until the PlayFab adapter has ended the work
        /// of its shutdown. Then it lets the XBOX side stop, also during a later Play Mode session.
        /// </summary>
        private void StopXboxSideAfterDrain()
        {
            var runtime = _drainingRuntime;

            if (runtime is not null && runtime.State != KitRuntimeState.ShutDown)
            {
                return;
            }

            UnityEditor.EditorApplication.update -= StopXboxSideAfterDrain;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= StopXboxSideAfterDrain;
            var afterDrain = _afterDrain;
            _drainingRuntime = null;
            _afterDrain = null;

            if (runtime is null || afterDrain is null)
            {
                return;
            }

            // A later Play Mode session did not start the Gaming Runtime while this session owned it,
            // so this session still stops its own XBOX side. The wait has ended,
            // so the call only gives the outcome of the shutdown. The log tells the end of the PlayFab adapter here,
            // and the host of the Gaming Runtime tells its own stop, which can wait for GDK calls of the game.
            var outcome = runtime.Shutdown();

            if (outcome.Succeeded)
            {
                Debug.Log(KitShutDownAfterWait);
            }

            FinishStop(outcome, afterDrain);
        }
#endif
    }
}
