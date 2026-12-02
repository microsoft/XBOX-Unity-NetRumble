// The shutdown of the runtime: its subsystems first, then the native work, then the PlayFab services.

using System;
using System.Threading;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    public sealed partial class KitRuntime
    {
        /// <summary>
        /// Shuts the runtime down, and waits until it has closed everything that it owns or the time limit passes.
        /// </summary>
        /// <returns>
        /// Success when everything closed. Then <see cref="State"/> is <see cref="KitRuntimeState.ShutDown"/>,
        /// and the game may stop the Xbox Gaming Runtime. <see cref="KitErrorCode.TimedOut"/> with a
        /// retry hint when native work still runs after the time limit. Then <see cref="State"/> stays
        /// <see cref="KitRuntimeState.ShuttingDown"/>, and the runtime keeps waiting by itself, once a frame.
        /// Do not stop the Gaming Runtime before <see cref="State"/> is <see cref="KitRuntimeState.ShutDown"/>.
        /// <see cref="KitErrorCode.TimedOut"/> without a retry hint when a subsystem did not shut down in time,
        /// so the runtime forced it to stop. A failure from the SDK, such as <see cref="KitErrorCode.SdkError"/>,
        /// when PlayFab services did not close. After these two failures, <see cref="State"/> is
        /// <see cref="KitRuntimeState.ShutDown"/>, but the runtime could not confirm that everything closed. After the
        /// shutdown has ended, each call returns its outcome again. <see cref="KitErrorCode.InvalidState"/> when a
        /// subsystem, a listener or a GDK callback calls it during the pump or the shutdown. Call it after the pump.
        /// </returns>
        /// <remarks>
        /// <para>
        /// The runtime removes its pump from the player loop. Then it shuts the subsystems down one at a time,
        /// in reverse order. Each subsystem gets <see cref="ShutdownTimeLimitSeconds"/> seconds. Operations that still
        /// run end with <see cref="KitErrorCode.ShutDown"/>. The runtime closes PlayFab services when every subsystem
        /// reports <see cref="IKitSubsystem.IsShutDown"/> and every task of the PlayFab SDK has ended, also after it
        /// forced a subsystem to stop. The end of that close makes each handle of the SDK invalid, so a subsystem
        /// closes its handles before it. The runtime waits until no native work is left, up to the time limit.
        /// </para>
        /// <para>
        /// Native work is a subsystem that does not report <see cref="IKitSubsystem.IsShutDown"/> yet,
        /// also after the runtime forced it to stop, a task of the PlayFab SDK that has not ended, or PlayFab
        /// services that have not closed. While native work runs, a native callback can still reach the scripts,
        /// and the public SDK API cannot cancel it. So until the work has ended, the runtime keeps its ownership:
        /// a new runtime cannot start, the runtime does not report a shutdown, and it holds back script reloads
        /// and quits. After the time limit, the runtime checks the work again once a frame, also in Edit Mode,
        /// and it ends the shutdown when the work ends. A later call of Shutdown waits again, up to the time limit.
        /// </para>
        /// <para>
        /// Each check first calls the game's GDK completion dispatcher, on the main thread,
        /// so a subsystem that waits for a GDK callback can end, also after Play Mode has stopped
        /// (<see cref="IGdkCompletionDispatcher"/>). The runtime never calls it while it runs.
        /// </para>
        /// <para>
        /// In the Editor, the runtime holds Unity's script reload lock from <see cref="Create"/> until its
        /// shutdown has ended. When the player or the Editor wants to quit, the runtime shuts down first.
        /// While its native work runs, it holds the quit back, for at most <see cref="QuitWaitLimitSeconds"/> seconds.
        /// A player then quits by itself. In the Editor, quit again.
        /// </para>
        /// <para>
        /// The end of a task of the PlayFab SDK does not prove that the SDK's callback has returned: the SDK ends
        /// the task before it frees its callback. The package documentation lists this limitation of the SDK.
        /// </para>
        /// <para>
        /// The call blocks the main thread, because it also runs when Unity stops the scripts: when the player quits,
        /// when Play Mode stops, before a script reload and when the Editor quits.
        /// </para>
        /// </remarks>
        public KitResult Shutdown()
        {
            if (_shutdownRunning || _pumping)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            KitRuntimeState state = _state.Current;
            if (state == KitRuntimeState.ShutDown)
            {
                return _shutdownOutcome;
            }

            _shutdownRunning = true;
            ShutdownMarker.Begin();
            try
            {
                if (state == KitRuntimeState.Running)
                {
                    _log.Write(LogLevel.Info, ShuttingDownMessage);
                    _state.MoveTo(KitRuntimeState.ShuttingDown);
                    _multiplayerRestart.Close(_clock.Now);
                    if (_pumpMode == KitPumpMode.PlayerLoop)
                    {
                        PlayerLoopStep.Remove(_frameStep);
                    }
                }

                // Each step goes on where an earlier call stopped,
                // so a later call finishes a shutdown that did not end.
                ShutDownSubsystems();
                CloseServicesWhenUnused();
                WaitForNativeWork();
                return HasNativeWork() ? KeepWaiting() : EndShutdown();
            }
            finally
            {
                ShutdownMarker.End();
                _shutdownRunning = false;
            }
        }

        // The shutdown when Unity stops the scripts or the player. Unity does not wait longer than this call.
        // When native work still runs after it, HostHooks says what that means for this event.
        internal void ShutdownForHost(LogLevel level, string stillRunningMessage)
        {
            _ = Shutdown();
            if (_state.Current == KitRuntimeState.ShuttingDown)
            {
                UnityLogSink.WriteNow(level, stillRunningMessage);
            }
        }

        // When the host wants to quit, the runtime shuts down first. While its native work runs,
        // it holds the quit back, up to QuitWaitLimitSeconds from the first quit that it held back.
        // Then MayQuit says whether the quit may go on. A quit that it holds back,
        // it gives back to the host when the work ends or the time passes: see EndShutdown and ContinueShutdown.
        internal void PrepareForQuit()
        {
            _quitHeld = false;
            if (_state.Current == KitRuntimeState.Running)
            {
                RequestShutdown();
            }

            if (_state.Current == KitRuntimeState.ShutDown)
            {
                return;
            }

            MonotonicTime now = _clock.Now;
            if (!_quitWaitStarted)
            {
                _quitWaitStarted = true;
                _quitDeadline = now + TimeSpan.FromSeconds(QuitWaitLimitSeconds);
                UnityLogSink.WriteNow(LogLevel.Warning, QuitHeldMessage);
            }

            _quitHeld = now < _quitDeadline;
        }

        // True when the quit that PrepareForQuit saw may go on:
        // the shutdown has ended, or QuitWaitLimitSeconds has passed.
        internal bool MayQuit => !_quitHeld;

        // Moves a shutdown that waits for native work forward by one check, without blocking.
        // ShutdownDrain runs it once a frame until the shutdown ends.
        internal void ContinueShutdown()
        {
            if (_state.Current != KitRuntimeState.ShuttingDown || _shutdownRunning || _pumping)
            {
                return;
            }

            _shutdownRunning = true;
            ShutdownMarker.Begin();
            try
            {
                PollNativeWork();
                if (!HasNativeWork())
                {
                    _ = EndShutdown();
                    return;
                }

                if (_quitHeld && _clock.Now >= _quitDeadline)
                {
                    _quitHeld = false;
                    HostHooks.QuitDespiteNativeWork();
                }

                if (_writesConsoleLog)
                {
                    WriteLogToConsole();
                }
            }
            finally
            {
                ShutdownMarker.End();
                _shutdownRunning = false;
            }
        }

        // The shutdown that the component asks for when it is disabled, and that a quit asks for.
        // A listener or a subsystem can disable the component or quit during the pump.
        // Then the request waits until the pump has unwound, and the same frame step runs it, so it is never lost.
        internal void RequestShutdown()
        {
            if (_pumping)
            {
                _shutdownRequested = true;
                return;
            }

            _ = Shutdown();
        }

        // A dispatcher is missing when it is null, or when it is an asset that Unity has destroyed:
        // such an asset compares equal to null only through Unity's operator.
        private static bool IsMissing(IGdkCompletionDispatcher gdkCompletions) =>
            gdkCompletions == null || (gdkCompletions is UnityEngine.Object asset && asset == null);

        // Frees the slot of the process for a new runtime. A runtime that still waits for its native work
        // waits once more here. A runtime that runs keeps the slot.
        private static KitResult FreeTheSlot()
        {
            KitRuntime live = RuntimeSlot.Live;
            if (live != null && live._state.Current == KitRuntimeState.ShuttingDown)
            {
                _ = live.Shutdown();
            }

            live = RuntimeSlot.Live;
            if (live == null)
            {
                return KitResult.Success;
            }

            if (live._state.Current == KitRuntimeState.ShuttingDown)
            {
                UnityLogSink.WriteNow(LogLevel.Error, StillShuttingDownMessage);
                return KitResult.Failure(KitErrorCode.AlreadyExists, 0, retryMayHelp: true);
            }

            UnityLogSink.WriteNow(LogLevel.Error, AlreadyRunningMessage);
            return KitResult.Failure(KitErrorCode.AlreadyExists);
        }

        // Shuts the subsystems down in reverse order. It blocks until the shutdown has taken each one:
        // each one has shut down, or its time limit has passed and the pump forced it to stop.
        // After the first full run, it returns at once. Each check first runs the GDK
        // completions that are ready, because a subsystem may wait for a GDK callback.
        private void ShutDownSubsystems()
        {
            _subsystems.StartShutdown();
            while (!_subsystems.HasTakenAll)
            {
                _gdkCompletions.Run();
                MonotonicTime now = _clock.Now;
                CollectSdkTaskResults();
                _subsystems.StepShutdown(now);
                if (_writesConsoleLog)
                {
                    WriteLogToConsole();
                }

                if (!_subsystems.HasTakenAll)
                {
                    Thread.Sleep(ShutdownPollMilliseconds);
                }
            }
        }

        // Waits until no native work is left, or the time limit passes.
        private void WaitForNativeWork()
        {
            MonotonicTime deadline = _clock.Now + TimeSpan.FromSeconds(ShutdownTimeLimitSeconds);
            while (true)
            {
                PollNativeWork();
                if (!HasNativeWork() || _clock.Now >= deadline)
                {
                    return;
                }

                Thread.Sleep(ShutdownPollMilliseconds);
            }
        }

        // Reads the end of native work once. First it runs the GDK completions that are ready,
        // on this thread, so a GDK callback has returned before the runtime reads IsShutDown.
        // Then it reads the SDK tasks that have ended and IsShutDown of each forced subsystem,
        // begins the close of PlayFab services when nothing uses them any more, and reads the end of that close.
        private void PollNativeWork()
        {
            _gdkCompletions.Run();
            CollectSdkTaskResults();
            _subsystems.StepShutdown(_clock.Now);
            CloseServicesWhenUnused();
            _services.UpdateClose();
        }

        // PlayFab services close only when every subsystem reports IsShutDown and every SDK task has ended.
        // Until then, a subsystem can still close handles of the SDK,
        // also after the runtime forced it to stop. The end of the close makes each of those
        // handles invalid (the SDK's PlayFabAPI/APIs/PlayFabServices/PFServices.cs, lines 24-30).
        private void CloseServicesWhenUnused()
        {
            if (_subsystems.IsShutDown && !_sdkTasks.HasWaitingTasks)
            {
                _services.BeginClose();
            }
        }

        // Native work: a subsystem that does not report IsShutDown yet,
        // an SDK task that has not ended, or PlayFab services that have not closed.
        private bool HasNativeWork() => !_subsystems.IsShutDown || _sdkTasks.HasWaitingTasks || !_services.IsClosed;

        // Native work still runs after the time limit. The runtime keeps its ownership, and ShutdownDrain checks
        // the work once a frame. A failure always goes to the console. So do the numbers of the exceptions that
        // the guards counted so far, because a quit or a script reload can end the wait before the shutdown ends.
        private KitResult KeepWaiting()
        {
            _log.Write(LogLevel.Error, NativeWorkRunsMessage);
            KitResult draining = ShutdownDrain.Start();
            if (draining.Failed)
            {
                _log.Write(LogLevel.Error, DrainNotAddedMessage, in draining);
            }

            _gdkCompletions.ReportRepeatedFailures();
            _sdkTasks.ReportRepeatedCleanupFailures();
            WriteLogToConsole();
            return KitResult.Failure(KitErrorCode.TimedOut);
        }

        // Ends the shutdown when no native work is left, keeps its outcome and gives up the ownership of the runtime.
        // A failure always goes to the console, and so does an exception of the game's GDK completion dispatcher.
        // A quit that the runtime held back goes on now.
        private KitResult EndShutdown()
        {
            _state.MoveTo(KitRuntimeState.ShutDown);
            _shutdownOutcome = OutcomeOfShutdown();
            HostHooks.Unsubscribe();
            ShutdownDrain.Stop();
            RuntimeSlot.Release(this);
            _gdkCompletions.ReportRepeatedFailures();
            if (_shutdownOutcome.Succeeded)
            {
                _log.Write(LogLevel.Info, ShutDownMessage);
                if (_writesConsoleLog || _gdkCompletions.HasThrown)
                {
                    WriteLogToConsole();
                }
            }
            else
            {
                _log.Write(LogLevel.Error, ShutDownWithFailureMessage, in _shutdownOutcome);
                WriteLogToConsole();
            }

            if (_quitHeld)
            {
                _quitHeld = false;
                HostHooks.QuitAfterNativeWork();
            }

            return _shutdownOutcome;
        }

        private KitResult OutcomeOfShutdown()
        {
            KitResult servicesClosed = _services.CloseResult;
            if (servicesClosed.Failed)
            {
                return servicesClosed;
            }

            return _subsystems.ForcedCount == 0
                ? KitResult.Success
                : KitResult.Failure(KitErrorCode.TimedOut, 0, retryMayHelp: false);
        }
    }
}
