// The start of the PlayFab services, and the work of each frame: the subsystems, the SDK tasks and the log.

namespace NetRumble.Adapters.PlayFab.Runtime
{
    public sealed partial class KitRuntime
    {
        // A failed start closes what it started, on the same path as Shutdown.
        private KitResult Start()
        {
            KitResult running = GamingRuntimeCheck.CheckRunning();
            if (running.Failed)
            {
                _log.Write(LogLevel.Error, GamingRuntimeStoppedMessage, in running);
                return EndFailedStart(running);
            }

            KitResult servicesStarted = _services.Start(_configuration.TitleId);
            if (servicesStarted.Failed)
            {
                return EndFailedStart(servicesStarted);
            }

            if (_pumpMode == KitPumpMode.PlayerLoop)
            {
                KitResult inserted = PlayerLoopStep.Insert(_frameStep);
                if (inserted.Failed)
                {
                    _log.Write(LogLevel.Error, PumpNotAddedMessage, in inserted);
                    return EndFailedStart(inserted);
                }
            }

            _log.Write(LogLevel.Info, StartedMessage);
            return KitResult.Success;
        }

        private KitResult EndFailedStart(KitResult failure)
        {
            _ = Shutdown();
            return failure;
        }

        // The step that Unity's player loop runs once a frame, and the work of Pump.
        // The remarks of Pump say why it has no [HotPath].
        private void RunFrame()
        {
            if (_state.Current != KitRuntimeState.Running || _pumping)
            {
                return;
            }

            MonotonicTime start = _clock.Now;
            WriteResumeLog(start);
            CollectSdkTaskResults();
            PumpSubsystems();
            bool shutdownRequested = _shutdownRequested;
            if (!shutdownRequested && _writesConsoleLog)
            {
                WriteLogToConsole();
            }

            _lastPumpDuration = _clock.Now - start;
            if (shutdownRequested)
            {
                _shutdownRequested = false;
                _ = Shutdown();
            }
        }

        // Pumps the subsystems, and then moves a restart of the
        // multiplayer services forward, so it sees the stops of this pump.
        [HotPath]
        private void PumpSubsystems()
        {
            PumpMarker.Begin();
            _pumping = true;
            try
            {
                _subsystems.PumpRunning(_clock.Now);
                _multiplayerRestart.Step(_clock.Now);
            }
            finally
            {
                _pumping = false;
                PumpMarker.End();
            }
        }

        // The first frame after a suspend is the resume:
        // the pump of this frame gives the ends of the sessions that the suspend dropped.
        private void WriteResumeLog(MonotonicTime now)
        {
            if (!_resumePending)
            {
                return;
            }

            _resumePending = false;
            _log.Write(LogLevel.Info, ResumedMessage, (long)(now - _suspendedAt).TotalMilliseconds);
        }

        private void CollectSdkTaskResults()
        {
            SdkTaskResultsMarker.Begin();
            try
            {
                _sdkTasks.CollectAll();
            }
            finally
            {
                SdkTaskResultsMarker.End();
            }
        }

        private void WriteLogToConsole()
        {
            ConsoleLogMarker.Begin();
            try
            {
                _logSink.WriteToConsole();
            }
            finally
            {
                ConsoleLogMarker.End();
            }
        }
    }
}
