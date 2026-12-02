// Starts the Xbox Gaming Runtime, runs the GDK callbacks on the main thread, and stops it once every GDK call is done.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Platform;
#if MICROSOFT_GDK_SUPPORT
using Gdk = global::Unity.XGamingRuntime;
#endif
using Debug = UnityEngine.Debug;

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// The game's owner of the Xbox Gaming Runtime. It starts the runtime once, makes the task
    /// queue of Unity's GDK package, runs the GDK callbacks that are ready, and at the end
    /// closes the queue and stops the runtime.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every GDK call needs a running Gaming Runtime. The PlayFab adapter never starts or stops it,
    /// because the game owns it. So the start-up starts this host before it makes anything
    /// else, and it stops the host after everything that makes GDK calls has shut down,
    /// the PlayFab adapter too.
    /// </para>
    /// <para>
    /// Unity's GDK package does the work of a GDK call on a thread of its own, but it runs the
    /// callback of the call only when the game dispatches the package's task queue. The host
    /// dispatches it in <see cref="DispatchCompletions"/>, which the start-up calls once a
    /// frame. So every GDK callback runs on the main thread, as NetRumble's services require.
    /// </para>
    /// <para>
    /// <b>The calls that still run.</b> Each GDK call that the game starts on the queue takes a
    /// record from <see cref="BeginCall"/>, and its callback ends the record after it has closed
    /// what the call owns. A call can outlive the step that started it: a sign-out or a deadline
    /// ends the step at once, and the call goes on. The GDK does not say that the end of the queue
    /// ends such a call, or runs its callback. So <see cref="Stop"/> stops the runtime only when
    /// every record has ended. Until then, the queue and the runtime stay open: in the Editor, the
    /// host keeps dispatching after Play Mode; in a player, the end of the process closes them.
    /// Then the thread of Unity's GDK package that dispatches the queue keeps running, and the end
    /// of the IL2CPP runtime can wait for it with no time limit, so the start-up of a Windows player
    /// ends its process at once after its own end.
    /// </para>
    /// <para>
    /// <b>The Editor.</b> While a record is open, the host holds Unity's script reload lock,
    /// because a script reload would remove the code that the callback runs. Every lock ends
    /// with one unlock: when the last record of a running host has ended; when a stop has closed
    /// the queue and stopped the runtime, on every way to a stop; or right before a script reload
    /// that comes anyway, because the host handles such a reload while it holds the lock. While
    /// a stop waits for the calls after Play Mode, Play Mode does not start again, because
    /// entering it can reload the scripts. When a script reload comes anyway while a call runs,
    /// the runtime stays open, and the Editor needs a restart.
    /// </para>
    /// <para>
    /// The package cannot tell whether its queue exists or is open, and a dispatch before the
    /// queue exists throws. So the host keeps that state itself, and it dispatches only while
    /// the queue runs.
    /// </para>
    /// <para>
    /// Only a build with "Build for Microsoft GDK" on compiles the GDK calls. Every other build,
    /// and a computer without the Gaming Runtime library, gets the status Unavailable from
    /// <see cref="Start"/>. In the Editor, the start also needs the game configuration that the
    /// GDK tools give to Play Mode. Without it, <see cref="Start"/> returns Failed, and the
    /// reason names the missing configuration. <see cref="Start"/> returns each expected
    /// failure as a result, so the game goes on without XBOX services.
    /// </para>
    /// <para>
    /// The host is a plain object, not a component. So its dispatch still works after the
    /// game's objects are gone, for example while a service waits for its last GDK callback
    /// at its shutdown. Use the host on the main thread only.
    /// </para>
    /// <para>
    /// One host at a time owns the runtime in the process (<see cref="GamingRuntimeSlot"/>). In
    /// the Editor, each Play Mode session makes a new host, and the host of an earlier session can
    /// still own the runtime after Play Mode, until the PlayFab adapter has ended its shutdown and every GDK
    /// call of that session has called back. While it does, <see cref="Start"/> of a new host starts
    /// nothing, because in the Editor Unity's start stops the runtime first.
    /// </para>
    /// <para>
    /// The PlayFab adapter asks the game to start and to stop the runtime only while no runtime of the PlayFab
    /// adapter holds the process, also a runtime that an earlier session left. So the host asks
    /// the PlayFab adapter before both, through <see cref="IGamingRuntimeHolder"/>. The PlayFab adapter cannot see
    /// a runtime whose scripts a reload removed, so the mark of the slot stays the fence for that case.
    /// </para>
    /// </remarks>
    public sealed class GamingRuntimeHost
    {
        // At most this many callbacks run in one dispatch,
        // so that a burst of callbacks cannot stall a frame; also the reports' queue.
        internal const int MaxCallbacksPerDispatch = 32;

#if UNITY_EDITOR
        private const string WaitsToStop =
            "NetRumble: the Xbox Gaming Runtime of the last session stays open, because {0}. "
                + "The Editor keeps running the GDK callbacks of the game, "
            + "and the runtime stops once nothing needs it any more. "
                + "Until then, Play Mode does not start, and Unity does not load changed scripts. "
            + "A save sync can wait for its system window.";

        private const string NothingNeedsRuntime =
            "NetRumble: nothing of the last session needs the Xbox Gaming Runtime any more.";

        private const string Stopped =
            "NetRumble: the Xbox Gaming Runtime has stopped. "
                + "The next Play Mode session can start the XBOX and PlayFab services.";

        private const string PlayModeHeldBack =
            "NetRumble: Play Mode does not start yet, because the Xbox Gaming Runtime of the last session cannot stop "
                + "yet, and entering Play Mode can "
            + "reload the scripts that its callbacks run. "
                + "Close the system's window of a save sync, or wait, then press Play again. If the log does "
            + "not say that the runtime has stopped, restart the Editor.";

        private const string ReloadWhileCallsRun =
            "NetRumble: a script reload came while GDK calls of the game had not called back, so the code of their "
                + "callbacks is gone. "
            + "The Xbox Gaming Runtime stays open, and no later session of this Editor starts it. Restart the Editor. "
                + "Calls that still ran: ";

        private const string PlayFabAdapterHoldsProcess = "a runtime of the PlayFab adapter still holds this process";
#endif

        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();

        // The PlayFab adapter, whose runtime can outlive its session.
        // The host neither starts nor stops the runtime while it holds the runtime.
        private readonly IGamingRuntimeHolder _playFabAdapter;

        // The records of the GDK calls that the game started on the queue.
        // The dispatch removes the records that have ended.
        private readonly List<GdkCall> _calls = new List<GdkCall>();
        private HostState _state;
        private bool _dispatching;
#if UNITY_EDITOR
        private bool _holdsScriptReload;
#endif

        /// <param name="playFabAdapter">
        /// Tells whether a runtime of the PlayFab adapter holds the process.
        /// The PlayFab adapter asks the game to start and to stop the Gaming Runtime only while none does.
        /// </param>
        public GamingRuntimeHost(IGamingRuntimeHolder playFabAdapter)
        {
            _playFabAdapter = playFabAdapter ?? throw new ArgumentNullException(nameof(playFabAdapter));
        }

        private enum HostState
        {
            NotStarted = 0,
            Running,

            // The stop waits until nothing needs the runtime any more. The queue still runs, and no new call starts.
            Stopping,
            Stopped,
        }

        /// <summary>
        /// A stop of the runtime went one way: it stopped, it had nothing to stop, it waits while the runtime is
        /// still needed, or it keeps the runtime open. A stop that waits reports again when it stops, in the Editor
        /// possibly after Play Mode. Only the start-up listens: for its outcome line, and in a Windows player for
        /// the end of the process after a stop that kept the runtime open. So a handler only records the stop.
        /// </summary>
        public event Action<RuntimeStop>? StopReported;

        /// <summary>
        /// True while the Gaming Runtime and the GDK task queue run, and the host takes new GDK calls.
        /// </summary>
        public bool IsRunning => _state == HostState.Running;

        // True while a GDK call that the game started on the queue has not called back.
        private bool HasRunningCalls => RunningCalls > 0;

        // True while the runtime must stay open:
        // a GDK call of the game has not called back, or the PlayFab adapter holds the process.
        private bool IsNeeded => HasRunningCalls || _playFabAdapter.HoldsRuntime;

        // The queue runs from the start until the stop has closed it, also while the stop waits for the calls.
        private bool QueueRuns => _state == HostState.Running || _state == HostState.Stopping;

        private int RunningCalls
        {
            get
            {
                var running = 0;

                foreach (var call in _calls)
                {
                    if (!call.HasEnded)
                    {
                        running++;
                    }
                }

                return running;
            }
        }

        /// <summary>
        /// The HRESULT of the GDK call that made <see cref="Start"/> fail, or 0. The start-up writes it in its outcome
        /// line, in place of the raw detail of the result.
        /// </summary>
        public int StartCode { get; private set; }

        /// <summary>
        /// Starts the Gaming Runtime and makes the GDK task queue. Call it once, before any
        /// other GDK call.
        /// </summary>
        /// <returns>
        /// Ok when both run. Unavailable when this build or this computer has no Gaming
        /// Runtime. Failed when Play Mode in the Editor has no active game configuration, or
        /// when the GDK refused to start. A failed result keeps the GDK's code, or the message
        /// of the GDK's exception, for the log. Failed also while the host of an earlier session
        /// owns the runtime (<see cref="GamingRuntimeSlot"/>), or while a runtime of the PlayFab adapter
        /// holds the process: then the host makes no GDK call.
        /// </returns>
        /// <exception cref="InvalidOperationException">The host has started before.</exception>
        public PlatformResult Start()
        {
            _thread.Verify();

            if (_state != HostState.NotStarted)
            {
                throw new InvalidOperationException("The Gaming Runtime host starts only once.");
            }

            // Until a start works, the host counts as stopped, so a dispatch and a stop do nothing.
            _state = HostState.Stopped;

#if MICROSOFT_GDK_SUPPORT
            // A start while an earlier session owns the runtime would stop the runtime under that session's work.
            var free = GamingRuntimeSlot.CheckFree();
            if (free.Failed)
            {
                return free;
            }

            // The PlayFab adapter sees its own runtimes also when no session of the game owns them any more. The slot
            // above also sees the runtime of a session whose scripts a reload removed, which the PlayFab adapter cannot
            // see.
            if (_playFabAdapter.HoldsRuntime)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Failed,
                    "A runtime of the PlayFab adapter still holds this process, so this session does not start the "
                        + "Xbox Gaming Runtime. Play again when the "
                    + "log says that the PlayFab adapter has ended its shutdown, or restart the Editor.");
            }

            var runtimeStart = StartRuntime(out int runtimeCode);
            if (runtimeStart.Failed)
            {
                StartCode = runtimeCode;
                return runtimeStart;
            }

            int queueResult = Gdk.SDK.CreateDefaultTaskQueue();
            if (Gdk.HR.FAILED(queueResult))
            {
                // Without the queue, GDK callbacks would run on worker threads, and NetRumble's services
                // take them only on the main thread. So the runtime stops again.
                Gdk.SDK.XGameRuntimeUninitialize();
                StartCode = queueResult;
                return PlatformResult.Fail(
                    PlatformStatus.Failed,
                    GdkCallText.Describe("CreateDefaultTaskQueue", queueResult));
            }

            GamingRuntimeSlot.Take(this);
            _state = HostState.Running;
            return PlatformResult.Ok();
#else
            return PlatformResult.Fail(
                PlatformStatus.Unavailable,
                "This build was made without Unity's GDK support (MICROSOFT_GDK_SUPPORT).");
#endif
        }

        /// <summary>
        /// Runs the GDK callbacks that are ready now, on the main thread. The start-up calls it
        /// once a frame. Then it forgets the GDK calls that have called back.
        /// </summary>
        /// <remarks>
        /// It never waits. It does nothing while the queue does not run, and nothing when a
        /// GDK callback calls it. It also runs while a stop waits for the GDK calls of the game.
        /// </remarks>
        public void DispatchCompletions()
        {
            _thread.Verify();

            if (_dispatching || !QueueRuns)
            {
                return;
            }

            _dispatching = true;
            try
            {
                DispatchReadyCallbacks();
            }
            finally
            {
                _dispatching = false;
            }

            ForgetEndedCalls();

            // While the host runs, scripts may reload again once no call runs.
            // A stop lets them reload only after it has closed the queue and stopped the runtime.
            if (_state == HostState.Running && _calls.Count == 0)
            {
                LetScriptsReload();
            }
        }

        /// <summary>
        /// Records a GDK call that the game starts on the host's queue now. The callback of the call
        /// ends the record with <see cref="GdkCall.End"/>, last, after it has closed what the call
        /// owns. The runtime stops only when every record has ended.
        /// </summary>
        /// <exception cref="InvalidOperationException">The host does not run, so no GDK call may start.</exception>
        internal GdkCall BeginCall()
        {
            _thread.Verify();

            if (_state != HostState.Running)
            {
                throw new InvalidOperationException("Start a GDK call only while the Gaming Runtime host runs.");
            }

            var call = new GdkCall();
            _calls.Add(call);
            HoldScriptReload();
            return call;
        }

        /// <summary>
        /// Closes the GDK task queue and stops the Gaming Runtime, once nothing needs the runtime any
        /// more: every GDK call of the game has called back, and no runtime of the PlayFab adapter holds the
        /// process. Call it once, at the end, after everything that makes GDK calls has shut down,
        /// the PlayFab adapter too. A second call does nothing.
        /// </summary>
        /// <remarks>
        /// <para>
        /// While the runtime is still needed, the host starts no new call, and it keeps the queue
        /// and the runtime open. In the Editor, it keeps dispatching at each update of the Editor,
        /// and it stops the runtime once nothing needs it. In a player, the game quits at that
        /// point, so the runtime stays open until the process ends, and the start-up of a Windows
        /// player ends the process at once.
        /// </para>
        /// <para>
        /// The PlayFab adapter asks the game to stop the runtime only while no runtime of the PlayFab adapter holds
        /// the process. The start-up calls this method only after the PlayFab adapter's shutdown has ended
        /// with success, so that runtime has let go by then. The host still asks the PlayFab adapter, so the
        /// rule holds also when that order breaks.
        /// </para>
        /// <para>
        /// The host owns the runtime until it has stopped it. A host that never stops the runtime
        /// owns it until the process ends, so no later host in the process starts it.
        /// </para>
        /// </remarks>
        /// <exception cref="InvalidOperationException">A GDK callback called it.</exception>
        public void Stop()
        {
            _thread.Verify();

            if (_dispatching)
            {
                // Closing the queue waits until its last callback has returned, and the callback that
                // called this method cannot return before the close ends.
                throw new InvalidOperationException("Stop the Gaming Runtime outside a GDK callback.");
            }

            if (_state != HostState.Running)
            {
                // A host that never started counts as stopped. A stop that waits or has ended does not start again.
                if (_state == HostState.NotStarted)
                {
                    _state = HostState.Stopped;
                    ReportStop(RuntimeStopOutcome.NotRunning);
                }

                return;
            }

            if (IsNeeded)
            {
                _state = HostState.Stopping;
                WaitUntilNotNeeded();
                return;
            }

            StopNow();
        }

        /// <summary>
        /// Closes the queue, stops the runtime and frees the slot. Then it forgets the records,
        /// which have all ended, and lets scripts reload, after the native cleanup.
        /// Call it only outside a dispatch, and only when nothing needs the runtime.
        /// </summary>
        private void StopNow()
        {
            // The state changes first, so that no dispatch reaches the queue while it closes.
            _state = HostState.Stopped;
            StopRuntime();
            GamingRuntimeSlot.Free(this);

            // A callback can end its record inside its call, before any dispatch has forgotten it,
            // so the stop forgets the records itself. Its lock of script reloads ends here, on every way to a stop.
            ForgetEndedCalls();
            LetScriptsReload();
#if UNITY_EDITOR
            Debug.Log(Stopped);
#endif
            ReportStop(RuntimeStopOutcome.Stopped);
        }

        private void ReportStop(RuntimeStopOutcome outcome)
            => StopReported?.Invoke(new RuntimeStop(outcome, RunningCalls, _playFabAdapter.HoldsRuntime));

        /// <summary>Removes the records of the GDK calls that have called back.</summary>
        private void ForgetEndedCalls() => _calls.RemoveAll(call => call.HasEnded);

#if UNITY_EDITOR
        /// <summary>Why the runtime must stay open now, for the Editor's log.</summary>
        private string WhyNeeded()
        {
            var calls = HasRunningCalls
                ? $"GDK calls of the game have not called back (calls that still run: {RunningCalls})"
                : null;
            var playFabAdapter = _playFabAdapter.HoldsRuntime ? PlayFabAdapterHoldsProcess : null;
            return calls is not null && playFabAdapter is not null
                ? calls + ", and " + playFabAdapter
                : calls ?? playFabAdapter ?? "nothing";
        }
#endif

        /// <summary>Keeps the queue and the runtime open until nothing needs the runtime any more.</summary>
        private void WaitUntilNotNeeded()
        {
#if UNITY_EDITOR
            Debug.Log(string.Format(WaitsToStop, WhyNeeded()));
            ReportStop(RuntimeStopOutcome.Waits);
            UnityEditor.EditorApplication.update += StopIfNotNeeded;
            UnityEditor.EditorApplication.playModeStateChanged += StopOrHoldPlayModeBack;
#else
            // The game quits now, so the runtime and the queue stay open until the process ends.
            // The start-up of a Windows player reads this report, and it ends the process at once after its own end.
            ReportStop(RuntimeStopOutcome.KeptOpen);
#endif
        }

#if UNITY_EDITOR
        /// <summary>
        /// Runs the ready callbacks, and stops the runtime once nothing needs it any more. The Editor's update
        /// calls it while the stop waits, and so do the last checks before a script reload and before Play Mode.
        /// </summary>
        private void StopIfNotNeeded()
        {
            DispatchCompletions();

            if (IsNeeded)
            {
                return;
            }

            StopWaiting();
            Debug.Log(NothingNeedsRuntime);
            StopNow();
        }

        /// <summary>
        /// Runs right before a script reload while the host holds its lock. The lock holds a reload back,
        /// so this comes only when the Editor forces one, and the reload removes the code of the callbacks.
        /// The host first runs the ready callbacks, and a stop that waits ends when
        /// nothing needs the runtime then. In every case, the host gives its lock back.
        /// </summary>
        private void ReleaseLockBeforeForcedReload()
        {
            if (_state == HostState.Stopping)
            {
                StopIfNotNeeded();
            }
            else
            {
                DispatchCompletions();
            }

            if (HasRunningCalls)
            {
                // A stop now would close the queue under the calls that still run.
                // So the runtime stays open, the host starts no new call and stops nothing later,
                // and the mark of the slot keeps later sessions of this Editor from starting the runtime.
                _state = HostState.Stopping;
                StopWaiting();
                Debug.LogError(ReloadWhileCallsRun + RunningCalls + ".");
                ReportStop(RuntimeStopOutcome.KeptOpen);
            }

            // The reload comes anyway, so the lock protects nothing more.
            LetScriptsReload();
        }

        /// <summary>
        /// The last check before Play Mode starts. A host that nothing needs any more stops now,
        /// so that the new session can start the runtime. While the runtime is still needed,
        /// Play Mode does not start, because entering it can reload the scripts that the callbacks run.
        /// </summary>
        private void StopOrHoldPlayModeBack(UnityEditor.PlayModeStateChange change)
        {
            if (change != UnityEditor.PlayModeStateChange.ExitingEditMode)
            {
                return;
            }

            StopIfNotNeeded();

            if (_state != HostState.Stopping)
            {
                return;
            }

            UnityEditor.EditorApplication.isPlaying = false;
            Debug.LogWarning(PlayModeHeldBack);
        }

        private void StopWaiting()
        {
            UnityEditor.EditorApplication.update -= StopIfNotNeeded;
            UnityEditor.EditorApplication.playModeStateChanged -= StopOrHoldPlayModeBack;
        }
#endif

        /// <summary>
        /// In the Editor, holds script reloads back while a GDK call of the game runs,
        /// so the code of its callback stays loaded. The host holds the lock at most once, and it gives it back once.
        /// </summary>
        private void HoldScriptReload()
        {
#if UNITY_EDITOR
            if (_holdsScriptReload)
            {
                return;
            }

            // The handler of a forced reload goes with the lock,
            // so the lock ends with one unlock also when a reload comes anyway.
            UnityEditor.EditorApplication.LockReloadAssemblies();
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += ReleaseLockBeforeForcedReload;
            _holdsScriptReload = true;
#endif
        }

        private void LetScriptsReload()
        {
#if UNITY_EDITOR
            if (!_holdsScriptReload)
            {
                return;
            }

            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= ReleaseLockBeforeForcedReload;
            UnityEditor.EditorApplication.UnlockReloadAssemblies();
            _holdsScriptReload = false;
#endif
        }

        private static void DispatchReadyCallbacks()
        {
#if MICROSOFT_GDK_SUPPORT
            for (int count = 0; count < MaxCallbacksPerDispatch; count++)
            {
                if (!Gdk.SDK.XTaskQueueDispatch(0))
                {
                    break;
                }
            }
#endif
        }

        private static void StopRuntime()
        {
#if MICROSOFT_GDK_SUPPORT
            // The close runs the callbacks that are still ready, and it returns when the queue has ended.
            Gdk.SDK.CloseDefaultXTaskQueue();

            // In the Editor, Unity's stop first lets the finalizers close the GDK handles that no code uses
            // any more, because a stop with open runtime objects makes every later start fail.
            Gdk.SDK.XGameRuntimeUninitialize();
#endif
        }

#if MICROSOFT_GDK_SUPPORT
        /// <summary>
        /// Starts the Gaming Runtime. <paramref name="code"/> is the HRESULT of a failed start, or 0.
        /// </summary>
        private static PlatformResult StartRuntime(out int code)
        {
            code = 0;
#if UNITY_EDITOR
            if (GameConfig.FindFile() is null)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Failed,
                    "Play Mode has no active game configuration: the active GDK settings name no Microsoft Game Config "
                    + "for the active build target. "
                        + "Select one in Project Settings > Microsoft GDK, then enter Play Mode again.");
            }
#endif

            int result;
            try
            {
                // Unity's GDK package starts the runtime, not the PlayFab SDK. In the Editor, the package starts
                // it with the game configuration that the GDK tools give to Play Mode, and two different
                // starts in one Editor process can fail until the Editor restarts. In a player, the runtime
                // reads MicrosoftGame.config from the game's folder.
                result = Gdk.SDK.XGameRuntimeInitialize();
            }
            catch (DllNotFoundException)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    "The Gaming Runtime library is not on this computer.");
            }
            catch (EntryPointNotFoundException)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    "The Gaming Runtime library on this computer has no XGameRuntimeInitialize.");
            }
#if UNITY_EDITOR
            // In the Editor, Unity's start first makes a full path of the stored Play Mode path with Path.GetFullPath,
            // which documents the next two exceptions. Both come before the runtime starts, so nothing needs a stop.
            catch (ArgumentException notAPath)
            {
                // The stored path is not a legal path, for example because it has a character that no path can have.
                return PlatformResult.Fail(PlatformStatus.Failed, DescribeThrow("XGameRuntimeInitialize", notAPath));
            }
            catch (System.IO.PathTooLongException tooLong)
            {
                // The project folder is so deep that the full path is longer than the system allows.
                return PlatformResult.Fail(PlatformStatus.Failed, DescribeThrow("XGameRuntimeInitialize", tooLong));
            }
#endif

            if (Gdk.HR.FAILED(result))
            {
                code = result;
            }

            if (result == Gdk.HR.E_GAMERUNTIME_DLL_NOT_FOUND)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    GdkCallText.Describe("XGameRuntimeInitialize", result));
            }

            return Gdk.HR.FAILED(result)
                ? PlatformResult.Fail(PlatformStatus.Failed, GdkCallText.Describe("XGameRuntimeInitialize", result))
                : PlatformResult.Ok();
        }

#if UNITY_EDITOR
        private static string DescribeThrow(string call, Exception exception)
            => $"{call} threw {exception.GetType().Name}: {exception.Message}";
#endif
#endif
    }
}
