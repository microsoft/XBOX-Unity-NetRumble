using System;
using Unity.Profiling;
using UnityEngine.LowLevel;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// The runtime of the PlayFab adapter. It owns PlayFab services, the pump and the subsystems, from start-up to
    /// shutdown.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The game creates the runtime with <see cref="Create"/>, and the game owns it.
    /// The PlayFab adapter has no hidden global instance. One runtime exists in a process at a time,
    /// from its start until its shutdown has ended. <see cref="TryGetLiveRuntimeState"/> tells
    /// whether a runtime holds that place, and its state, also to code that has no runtime object.
    /// The <see cref="KitRuntimeBehaviour"/> component wraps the lifetime of a runtime for simple games.
    /// </para>
    /// <para>
    /// Start-up and shutdown follow one order:
    /// </para>
    /// <list type="number">
    /// <item><description>The game starts the Xbox Gaming Runtime. The PlayFab adapter never starts or stops it.
    /// <see cref="Create"/> checks that it runs.</description></item>
    /// <item><description><see cref="Create"/> starts PlayFab services, and it makes the service
    /// configuration of the title in the settings. The game gives <see cref="Create"/> its GDK
    /// completion dispatcher, which the runtime calls during its shutdown.</description></item>
    /// <item><description>The game adds its subsystems with <see cref="AddSubsystem"/>.
    /// It adds each one after the subsystems that it uses.</description></item>
    /// <item><description>Once a frame, the pump moves each subsystem forward,
    /// in the order in which the game added them.</description></item>
    /// <item><description><see cref="Shutdown"/> shuts the subsystems down in reverse order,
    /// so package handles close first. It closes PlayFab services when every subsystem reports
    /// <see cref="IKitSubsystem.IsShutDown"/> and every task of the PlayFab SDK has ended.</description></item>
    /// <item><description>The shutdown ends when no native work is left:
    /// each subsystem reports <see cref="IKitSubsystem.IsShutDown"/>, each task of the PlayFab SDK has ended,
    /// and the close of PlayFab services has ended. Then <see cref="State"/> is
    /// <see cref="KitRuntimeState.ShutDown"/>, and the game may stop the Gaming Runtime.</description></item>
    /// </list>
    /// <para>
    /// The runtime shuts down by itself when the player quits, when Play Mode stops,
    /// before a script reload and when the Editor quits. From <see cref="Create"/> until its shutdown has ended,
    /// the runtime holds back script reloads in the Editor, and while native work runs at shutdown,
    /// it holds back a quit. The remarks of <see cref="Shutdown"/> say how. When the platform suspends the game,
    /// call <see cref="Suspend"/>: the subsystems drop their online sessions, and the resume goes through the pump.
    /// <see cref="RestartMultiplayerServices"/> restarts only PlayFab Party and the PlayFab Multiplayer library,
    /// and it keeps PlayFab services and the sign-in. Use the runtime on the main thread only.
    /// </para>
    /// </remarks>
    public sealed partial class KitRuntime
    {
        /// <summary>
        /// The time limit, in seconds, of each step of the shutdown.
        /// </summary>
        /// <remarks>
        /// Each subsystem gets this time to shut down. After it, the runtime logs a warning and forces the subsystem
        /// to stop. After the subsystems, each call of <see cref="Shutdown"/> waits this long for native work to end.
        /// </remarks>
        public const int ShutdownTimeLimitSeconds = 5;

        /// <summary>
        /// The time limit, in seconds, that the PlayFab adapter suggests for <see cref="RestartMultiplayerServices"/>.
        /// </summary>
        /// <remarks>
        /// It is shorter than the 30 seconds that the Party owner gives a removal of the local player by default,
        /// so a slow removal after a lost connection does not hold the restart for long.
        /// </remarks>
        public const int DefaultMultiplayerRestartTimeLimitSeconds = 10;

        /// <summary>
        /// The longest time, in seconds, that the runtime holds back a quit while its native work runs.
        /// </summary>
        /// <remarks>
        /// The time starts when the runtime first holds back a quit. After it, the runtime writes an error
        /// to the Unity console, and it no longer holds back a quit, although native work still runs.
        /// </remarks>
        public const int QuitWaitLimitSeconds = 30;

        /// <summary>
        /// The largest number of subsystems that the game can add to a runtime.
        /// </summary>
        public const int MaxSubsystems = 16;

        private const int MaxSdkTaskQueues = 32;
        private const int ShutdownPollMilliseconds = 1;

        // A TimeSpan tick is 100 nanoseconds.
        private const long TicksPerMicrosecond = 10;
        private const string NoSettingsMessage =
            "The PlayFab adapter needs a settings asset. "
                + "Give one to KitRuntime.Create, or to the KitRuntimeBehaviour component.";
        private const string NoGdkCompletionsMessage =
            "The PlayFab adapter needs the game's GDK completion dispatcher. "
                + "Give one to KitRuntime.Create, or give a GdkCompletionDispatcherAsset to the KitRuntimeBehaviour "
                + "component.";
        private const string BadPumpModeMessage = "The pump mode is not a KitPumpMode value.";
        private const string AlreadyRunningMessage =
            "A PlayFab adapter runtime exists already. Shut it down before you create another one.";
        private const string StillShuttingDownMessage =
            "The last PlayFab adapter runtime still waits for its native work, so a new runtime cannot start yet. "
                + "Try again later.";
        private const string GamingRuntimeStoppedMessage =
            "The Xbox Gaming Runtime does not run. Start it before you create the PlayFab adapter runtime.";
        private const string PumpNotAddedMessage = "The PlayFab adapter could not add its pump to the player loop.";
        private const string StartedMessage = "The PlayFab adapter started.";
        private const string ShuttingDownMessage = "The PlayFab adapter is shutting down.";
        private const string ShutDownMessage = "The PlayFab adapter shut down. The game may now stop the Xbox Gaming "
            + "Runtime.";
        private const string ShutDownWithFailureMessage =
            "The PlayFab adapter shut down, but it could not confirm that it closed everything.";
        private const string NativeWorkRunsMessage =
            "The PlayFab adapter could not finish its shutdown in the time limit: its native work still runs. "
                + "The PlayFab adapter keeps waiting for it once a frame. "
                + "Do not stop the Xbox Gaming Runtime before the state of the runtime is ShutDown.";
        private const string DrainNotAddedMessage =
            "The PlayFab adapter could not add its shutdown step to the player loop. Call Shutdown again until it "
                + "succeeds.";
        private const string QuitHeldMessage =
            "The PlayFab adapter holds back the quit until its native work ends, for at most "
                + "KitRuntime.QuitWaitLimitSeconds seconds.";
        private const string SuspendStartedMessage =
            "The platform suspends the game. The PlayFab adapter drops its online sessions.";
        private const string SuspendEndedMessage = "The PlayFab adapter ended its suspend work. Elapsed microseconds:";
        private const string ResumedMessage =
            "The PlayFab adapter runs again after a suspend, and it gives the ends of the dropped sessions now. "
                + "Milliseconds since the suspend:";

        private static readonly ProfilerMarker StartMarker = new ProfilerMarker(KitMarkerNames.Package + "Start");
        private static readonly ProfilerMarker PumpMarker = new ProfilerMarker(KitMarkerNames.Package + "Pump");
        private static readonly ProfilerMarker ConsoleLogMarker =
            new ProfilerMarker(KitMarkerNames.Package + "ConsoleLog");
        private static readonly ProfilerMarker ShutdownMarker = new ProfilerMarker(KitMarkerNames.Package + "Shutdown");
        private static readonly ProfilerMarker SdkTaskResultsMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "TaskResults");

        private readonly KitConfiguration _configuration;
        private readonly KitPumpMode _pumpMode;
        private readonly IMonotonicClock _clock;
        private readonly UnityLogSink _logSink;
        private readonly KitLog _log;
        private readonly SdkTaskCollector _sdkTasks;
        private readonly SubsystemPump _subsystems;
        private readonly MultiplayerRestart _multiplayerRestart;
        private readonly PlayFabServices _services;
        private readonly StateMachine<KitRuntimeState> _state;
        private readonly GuardedGdkCompletions _gdkCompletions;
        private readonly ConnectivityGate _connectivity;
        private readonly PlayerLoopSystem.UpdateFunction _frameStep;
        private readonly bool _writesConsoleLog;
        private bool _pumping;
        private bool _shutdownRunning;
        private bool _shutdownRequested;
        private TimeSpan _lastPumpDuration;
        private KitResult _shutdownOutcome;
        private bool _quitWaitStarted;
        private MonotonicTime _quitDeadline;
        private bool _quitHeld;

        // Set by Suspend. The first frame after it is the resume, and it writes the lifecycle log of the resume.
        private bool _resumePending;
        private MonotonicTime _suspendedAt;

        // Create is the composition root: the runtime makes its own parts here, at start-up, because making
        // them allocates. gdkCompletions: the game's GDK completion dispatcher, not null. Create checks it.
        private KitRuntime(
            KitConfiguration configuration,
            IGdkCompletionDispatcher gdkCompletions,
            KitPumpMode pumpMode)
        {
            _configuration = configuration;
            _pumpMode = pumpMode;
            _clock = new StopwatchClock();
            _logSink = new UnityLogSink(configuration.PoolSizes.LogMessages);
            _log = new KitLog(_logSink, configuration.LogLevel);
            _sdkTasks = new SdkTaskCollector(MaxSdkTaskQueues, configuration.Diagnostics, _log);
            _subsystems = new SubsystemPump(MaxSubsystems, TimeSpan.FromSeconds(ShutdownTimeLimitSeconds), _log);
            _multiplayerRestart = new MultiplayerRestart(_subsystems, MaxSubsystems, _log);
            _services = new PlayFabServices(_log, configuration.Diagnostics);
            _gdkCompletions = new GuardedGdkCompletions(gdkCompletions, _log);
            _connectivity = new ConnectivityGate();
            _state = new StateMachine<KitRuntimeState>(
                KitRuntimeState.Running,
                new StateTransition<KitRuntimeState>(KitRuntimeState.Running, KitRuntimeState.ShuttingDown),
                new StateTransition<KitRuntimeState>(KitRuntimeState.ShuttingDown, KitRuntimeState.ShutDown));

            // While this step is in Unity's player loop, RuntimeSlot holds the runtime,
            // so a static field keeps the delegate alive.
            _frameStep = RunFrame;

            // Writing to the Unity console allocates, so the frame step writes only when the game asks for it.
            _writesConsoleLog = configuration.IsEnabled(KitDiagnostics.ConsoleLog);
        }

        /// <summary>
        /// Gets the state of the runtime.
        /// </summary>
        public KitRuntimeState State
        {
            [HotPath]
            get => _state.Current;
        }

        /// <summary>
        /// Gets the checked settings that the runtime uses. They do not change while the runtime lives.
        /// </summary>
        public KitConfiguration Configuration => _configuration;

        /// <summary>
        /// Gets the log of the PlayFab adapter. It writes at the level of the
        /// settings into buffers that the runtime made at start-up.
        /// </summary>
        /// <remarks>
        /// Subsystems write their messages here. To change the level, call <see cref="KitLog.SetLevel"/>.
        /// The messages reach the Unity console each frame only when <see cref="KitDiagnostics.ConsoleLog"/> is on,
        /// and otherwise only when the start or the shutdown fails.
        /// </remarks>
        public KitLog Log
        {
            [HotPath]
            get => _log;
        }

        /// <summary>
        /// Gets the clock of the deadlines. It never goes back, and it does not follow the time scale of the game.
        /// </summary>
        public IMonotonicClock Clock
        {
            [HotPath]
            get => _clock;
        }

        /// <summary>
        /// Gets how long the last pump took: the read of the SDK tasks,
        /// the pump of the subsystems and the write of the console log.
        /// </summary>
        /// <remarks>
        /// The runtime measures each pump with <see cref="Clock"/>, so the value is there in every build,
        /// also in release players. It is <see cref="TimeSpan.Zero"/> until the first pump.
        /// After the shutdown has begun, it keeps the time of the last pump.
        /// </remarks>
        public TimeSpan LastPumpDuration
        {
            [HotPath]
            get => _lastPumpDuration;
        }

        /// <summary>
        /// Gets the one connectivity gate of online play. Check it before your
        /// game starts online play, for example before it hosts or joins a match.
        /// </summary>
        /// <remarks>
        /// The gate fails open: it says "offline" only when the platform's connectivity hint is sure.
        /// The Party network of the PlayFab adapter uses the same gate.
        /// </remarks>
        public ConnectivityGate Connectivity
        {
            [HotPath]
            get => _connectivity;
        }

        // PlayFab services, for the sign-in of the player (PlayerSignIn).
        internal PlayFabServices Services => _services;

        // The SDK task queues of this runtime. A feature makes its queues here at start-up.
        internal SdkTaskCollector SdkTasks => _sdkTasks;

        /// <summary>
        /// Creates and starts the runtime of the PlayFab adapter.
        /// </summary>
        /// <param name="settings">The settings asset. The runtime checks it and keeps a copy of its values.</param>
        /// <param name="gdkCompletions">
        /// The game's GDK completion dispatcher. The runtime keeps it, and it calls it during
        /// its shutdown only, so that GDK callbacks can still run after Play Mode stops.
        /// <see cref="IGdkCompletionDispatcher"/> gives the rules.
        /// </param>
        /// <param name="pumpMode">Who runs the pump each frame: Unity's player loop, or the game.</param>
        /// <param name="runtime">The running runtime, or null when the start failed.</param>
        /// <returns>
        /// Success, or a failure that says why. The reason also goes to the Unity console.
        /// <see cref="KitErrorCode.InvalidArgument"/>: the settings or the GDK completion dispatcher are missing,
        /// the settings are not valid, or the pump mode is not valid. A destroyed asset counts as missing.
        /// <see cref="KitErrorCode.AlreadyExists"/>: another runtime runs. The same code with a retry hint says
        /// that the last runtime still waits for its native work. Each call of Create waits for that work again,
        /// up to the time limit. <see cref="TryGetLiveRuntimeState"/> tells both cases before the call.
        /// <see cref="KitErrorCode.InvalidState"/>: the Xbox Gaming Runtime does not run.
        /// A retry may help after the game starts it. The same code, with the HRESULT of the SDK,
        /// says that PlayFab services or PlayFab Core were started already. The PlayFab adapter closes only
        /// the services that it started, so it does not use services that something else started.
        /// <see cref="KitErrorCode.SdkError"/>: PlayFab services did not start, with the HRESULT of the SDK.
        /// </returns>
        /// <remarks>
        /// The game must start the Xbox Gaming Runtime first, for example with
        /// <c>PlayFab.XGameRuntime.Initialize()</c>. After a failure, the runtime has closed what it started.
        /// When its native work still runs after the time limit, that runtime keeps its
        /// place in the process, so a new runtime cannot start until the work has ended.
        /// Creation allocates the pools and buffers of the runtime, so do it at start-up.
        /// </remarks>
        public static KitResult Create(
            KitSettings settings,
            IGdkCompletionDispatcher gdkCompletions,
            KitPumpMode pumpMode,
            out KitRuntime runtime)
        {
            runtime = null;
            if (settings == null)
            {
                UnityLogSink.WriteNow(LogLevel.Error, NoSettingsMessage);
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (IsMissing(gdkCompletions))
            {
                UnityLogSink.WriteNow(LogLevel.Error, NoGdkCompletionsMessage);
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (pumpMode != KitPumpMode.PlayerLoop && pumpMode != KitPumpMode.Manual)
            {
                UnityLogSink.WriteNow(LogLevel.Error, BadPumpModeMessage);
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (!settings.TryCreateConfiguration(out KitConfiguration configuration, out string problem))
            {
                UnityLogSink.WriteNow(LogLevel.Error, problem);
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            KitResult slotFree = FreeTheSlot();
            if (slotFree.Failed)
            {
                return slotFree;
            }

            StartMarker.Begin();
            try
            {
                var candidate = new KitRuntime(configuration, gdkCompletions, pumpMode);

                // The runtime holds the slot from now on, so a start that leaves native work behind still blocks a
                // second runtime. In the Editor, the slot also holds back script reloads until the shutdown has ended.
                KitResult claimed = RuntimeSlot.Claim(candidate);
                if (claimed.Failed)
                {
                    UnityLogSink.WriteNow(LogLevel.Error, AlreadyRunningMessage);
                    return claimed;
                }

                HostHooks.Subscribe();
                KitResult started = candidate.Start();

                // The game must see why the start failed, and a failed start
                // is never steady state, so the log goes to the console.
                if (started.Failed || candidate._writesConsoleLog)
                {
                    candidate.WriteLogToConsole();
                }

                if (started.Succeeded)
                {
                    runtime = candidate;
                }

                return started;
            }
            finally
            {
                StartMarker.End();
            }
        }

        /// <summary>
        /// Tells whether a runtime of the PlayFab adapter holds the place of the process, and gives the state of that
        /// runtime.
        /// </summary>
        /// <param name="state">
        /// The state of the runtime that holds the place:
        /// <see cref="KitRuntimeState.Running"/> or <see cref="KitRuntimeState.ShuttingDown"/>.
        /// When no runtime holds the place, it is <see cref="KitRuntimeState.ShutDown"/>.
        /// </param>
        /// <returns>
        /// True while a runtime holds the place: from the start of <see cref="Create"/> until the shutdown
        /// of that runtime has ended. False when no runtime holds it. Then each runtime of the scripts
        /// that Unity has loaded has ended its shutdown, and <see cref="Create"/> can start a new runtime.
        /// </returns>
        /// <remarks>
        /// <para>
        /// A runtime keeps its place while it runs, and while it waits for its native
        /// work after the time limit of its shutdown: also after Play Mode has stopped,
        /// in a later Play Mode session, and after a <see cref="Create"/> that failed.
        /// So code that has no runtime object can read here whether an earlier runtime still runs or still waits.
        /// </para>
        /// <para>
        /// Read it before your game starts or stops the Xbox Gaming Runtime, and start or stop it
        /// only while this method returns false. A runtime that runs needs the Gaming Runtime,
        /// and a runtime that shuts down can still get native callbacks through it. In the Editor,
        /// <c>SDK.XGameRuntimeInitialize()</c> of Unity's GDK package first stops the Gaming Runtime.
        /// </para>
        /// <para>
        /// It sees only the runtimes of the scripts that Unity has loaded now. When Unity reloads the
        /// scripts while a runtime still waits, on a path that does not honor the script reload lock,
        /// the new scripts see no runtime. Then PlayFab services of the old runtime can stay started,
        /// and <see cref="Create"/> returns <see cref="KitErrorCode.InvalidState"/> until the Editor restarts.
        /// </para>
        /// <para>
        /// It does not give the outcome of a shutdown: the code that has the runtime reads it
        /// with <see cref="Shutdown"/>. It allocates nothing. Use it on the main thread only.
        /// </para>
        /// </remarks>
        [HotPath]
        public static bool TryGetLiveRuntimeState(out KitRuntimeState state)
        {
            KitRuntime live = RuntimeSlot.Live;
            if (live is null)
            {
                state = KitRuntimeState.ShutDown;
                return false;
            }

            state = live._state.Current;
            return true;
        }

        /// <summary>
        /// Adds a subsystem. The pump moves it forward once a frame, from the next frame on.
        /// </summary>
        /// <param name="subsystem">
        /// A subsystem that has started its work. Add it after every
        /// subsystem that it uses, because shutdown goes in reverse order.
        /// </param>
        /// <returns>
        /// Success, <see cref="KitErrorCode.InvalidArgument"/> for null, <see cref="KitErrorCode.AlreadyExists"/>
        /// when it is added already, <see cref="KitErrorCode.PoolFull"/> when the runtime has
        /// <see cref="MaxSubsystems"/> subsystems, or <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// </returns>
        /// <remarks>
        /// The runtime owns the shutdown of each subsystem that it accepts.
        /// It never removes a subsystem before its shutdown.
        /// </remarks>
        public KitResult AddSubsystem(IKitSubsystem subsystem)
        {
            if (subsystem == null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (_state.Current != KitRuntimeState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            return _subsystems.Add(subsystem);
        }

        /// <summary>
        /// Runs the work of one frame, when the game pumps the runtime itself (<see cref="KitPumpMode.Manual"/>).
        /// </summary>
        /// <returns>
        /// Success, <see cref="KitErrorCode.InvalidState"/> when the runtime uses the player loop or
        /// the pump runs already, or <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// </returns>
        /// <remarks>
        /// <para>
        /// Call it once a frame, on the main thread. Results and events reach the game during this call.
        /// With Netcode for GameObjects, call it before Netcode reads its
        /// transport in EarlyUpdate, so that Netcode gets this frame's data.
        /// </para>
        /// <para>
        /// The work of a frame has three steps. First, the runtime reads the outcome of each SDK task that has ended.
        /// Then it pumps the subsystems: the static allocation gate checks this step.
        /// Last, when <see cref="KitDiagnostics.ConsoleLog"/> is on, it writes the kept log
        /// messages to the Unity console. The gate does not check the first and the last step,
        /// so this method has no <see cref="HotPathAttribute"/>. The first step reads only tasks that have ended,
        /// but the gate cannot prove that the class library then makes no garbage.
        /// The last step allocates for each message, because Unity's console API takes a string. It is off by default.
        /// </para>
        /// </remarks>
        public KitResult Pump()
        {
            if (_state.Current != KitRuntimeState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (_pumpMode != KitPumpMode.Manual || _pumping)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            RunFrame();
            return KitResult.Success;
        }

        /// <summary>
        /// Tells the PlayFab adapter that the platform suspends the game.
        /// Call it from the suspend handler of your game, on the main thread.
        /// </summary>
        /// <returns>
        /// Success. <see cref="KitErrorCode.InvalidState"/> when a subsystem, a listener or a GDK callback calls
        /// it during the pump or the shutdown. <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// </returns>
        /// <remarks>
        /// <para>
        /// A suspended game may not get another frame, so this call does short work at once and waits for nothing.
        /// Each subsystem with an online session drops it, in reverse start order: the Party network starts a leave and
        /// does not wait for it, the lobbies stop the PlayFab Multiplayer library, as the PlayFab SDK asks for the GDK,
        /// and the Party owner cleans PlayFab Party up, as the GDK asks. The local player leaves Party with
        /// its chat control. The suspend work of your game itself, such as its saves, stays in your game.
        /// </para>
        /// <para>
        /// The resume needs no call: it goes through the pump. In the first pump after the suspend,
        /// each subsystem gives the final results and the events of its dropped sessions, with the reason "suspended",
        /// and it is back in a known state with no session. The lobbies start the PlayFab Multiplayer library
        /// again with the next lobby command, and the next add of the local player initializes Party again.
        /// Both wait while the connectivity gate says that the device is offline.
        /// </para>
        /// <para>
        /// The log records the start and the end of the suspend work,
        /// with its time in microseconds, and the first pump after the suspend,
        /// with the time since the suspend in milliseconds, at the level <see cref="LogLevel.Info"/>.
        /// </para>
        /// <para>
        /// Unity's GDK package has no suspend event on PC.
        /// On a console, the suspend event comes from Unity's console add-on.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult Suspend()
        {
            if (_state.Current != KitRuntimeState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (_pumping || _shutdownRunning)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            MonotonicTime started = _clock.Now;
            _log.Write(LogLevel.Info, SuspendStartedMessage);
            _subsystems.SuspendRunning();
            _suspendedAt = _clock.Now;
            _resumePending = true;
            _log.Write(LogLevel.Info, SuspendEndedMessage, (_suspendedAt - started).Ticks / TicksPerMicrosecond);
            return KitResult.Success;
        }

        /// <summary>
        /// Restarts only the multiplayer services: PlayFab Party,
        /// and the PlayFab Multiplayer library of the lobbies and the matchmaking.
        /// </summary>
        /// <param name="timeLimit">
        /// The time limit of the restart. It must be more than zero.
        /// <see cref="DefaultMultiplayerRestartTimeLimitSeconds"/> is the suggested value.
        /// When your game has its own deadline for the restart, give a shorter limit.
        /// </param>
        /// <param name="operation">The handle of the restart, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the restart started. <see cref="KitErrorCode.InvalidArgument"/> for a time limit that
        /// is not more than zero. <see cref="KitErrorCode.InvalidState"/> with a retry hint during the pump,
        /// so inside each event of the PlayFab SDK and of the PlayFab adapter's pump, inside an event of the lobbies,
        /// and while a restart runs. Call it again after the pump. <see cref="KitErrorCode.PoolFull"/> when your game
        /// has not released four handles of earlier restarts. <see cref="KitErrorCode.ShutDown"/> after the shutdown
        /// has begun.
        /// </returns>
        /// <remarks>
        /// <para>
        /// The restart never touches PlayFab services, the sign-in, the player's account or saves,
        /// and it does not restart the PlayFab adapter. It works with the subsystems that your game added: the lobbies
        /// (<see cref="Lobby.PlayerLobbies"/>) own the PlayFab Multiplayer library, also for the matchmaking, and the
        /// Party owner (<see cref="Networking.PartyOwner"/>) owns Party. Without matchmaking, it works the same way.
        /// </para>
        /// <para>
        /// It ends every lobby, ticket, Party network and chat session, so start it when no
        /// online flow runs, after your game has left its lobbies and networks when it could.
        /// The lobbies stop the PlayFab Multiplayer library at once, as at a suspend: each lobby ends with
        /// <see cref="Lobby.LobbyEndReason.Lost"/>, or with the reason of a leave that the game asked for first,
        /// a ticket ends with <see cref="Matchmaking.MatchTicketState.Ended"/>, and the operations that
        /// still run end with <see cref="KitErrorCode.Canceled"/>. The Party owner removes the local player,
        /// as <see cref="Networking.PartyOwner.RemoveLocalPlayer"/> does, and then it cleans Party up.
        /// So the Party network ends with <see cref="Networking.NetworkEndReason.LocalPlayerRemoved"/>, and the
        /// chat has no chat control any more. The call raises no event: the listeners get these ends in the pump.
        /// </para>
        /// <para>
        /// When the time limit passes before Party has removed the local player, the owner cleans Party up at once,
        /// as the shutdown does. The operation then ends with the result of that cleanup.
        /// </para>
        /// <para>
        /// The operation ends with success when the stop of the PlayFab Multiplayer library and the cleanup
        /// of Party have both returned, and neither service reports that it still runs. It ends with
        /// <see cref="KitErrorCode.SdkError"/> when a stop failed: with the HRESULT of the SDK for the library,
        /// or with Party's error code for Party. <see cref="KitErrorCode.ShutDown"/> when the shutdown began first.
        /// A cancel ends only the operation: the restart goes on until each service has stopped.
        /// </para>
        /// <para>
        /// While the restart runs, a call that would start a service again
        /// returns <see cref="KitErrorCode.InvalidState"/> with a retry hint:
        /// a lobby or matchmaking command that starts the library, and an add of the local player to Party.
        /// After the end, the next call that needs a service starts it again. Add the local player to Party again,
        /// and then create or join a network. The next lobby or matchmaking command starts the library again.
        /// </para>
        /// <para>
        /// The log records the start of the restart, its end with its time in milliseconds, and each failure.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult RestartMultiplayerServices(TimeSpan timeLimit, out OperationHandle operation)
        {
            operation = default;
            if (_state.Current != KitRuntimeState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (timeLimit <= TimeSpan.Zero)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            // Every event of the PlayFab SDK and of the subsystems'
            // pumps runs inside the pump, where a service must not stop.
            if (_pumping || _shutdownRunning)
            {
                return KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true);
            }

            return _multiplayerRestart.Start(_clock.Now, timeLimit, out operation);
        }
    }
}
