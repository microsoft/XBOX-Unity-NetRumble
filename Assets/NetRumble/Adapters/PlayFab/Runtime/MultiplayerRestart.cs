// The restart of only the multiplayer services: PlayFab Party and the PlayFab Multiplayer library.
// It stops each service through the subsystem that owns it, keeps the services stopped until each
// stop has returned, and gives one result. At its time limit, it stops each late service at once,
// as the shutdown does. After the end, the next call that needs a service starts it again.

using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    // The runtime owns one restart. It starts the restart in the game's call outside its pump,
    // moves it forward once a frame after the subsystems' pump, and closes it when its shutdown begins.
    // One restart runs at a time, and its operation ends once: with the result of the stops, with TimedOut
    // as a guard at the limit, with ShutDown, or with the game's cancel. A cancel ends only the operation.
    // The stops go on, and the services stay stopped until each stop has returned. A service that throws
    // counts as a stop that failed, with the HRESULT of the exception, so each restart still ends.
    internal sealed class MultiplayerRestart
    {
        // The game releases each handle when it has read the result, and one restart runs at a time.
        private const int OperationCapacity = 4;

        // E_FAIL: an exception without a failure HRESULT.
        private const int CallFailed = unchecked((int)0x80004005);

        private const string StartedMessage =
            "The game restarts the multiplayer services: PlayFab Party and the PlayFab Multiplayer library.";
        private const string EndedMessage = "The restart of the multiplayer services ended. Elapsed milliseconds:";
        private const string FailedMessage = "The restart of the multiplayer services ended with a failure.";
        private const string LateMessage =
            "A multiplayer service did not stop within the time limit of the restart, so the PlayFab adapter stops it "
                + "at once, as the shutdown does.";
        private const string ThrewMessage =
            "A multiplayer service threw an exception in the restart. Its stop counts as failed.";

        private readonly SubsystemPump _subsystems;
        private readonly KitLog _log;
        private readonly OperationTable _operations;
        private readonly IMultiplayerService[] _services;
        private int _serviceCount;
        private bool _running;
        private OperationHandle _operation;
        private MonotonicTime _startedAt;
        private MonotonicTime _deadline;

        // The failure of the first service that threw. It stands for the stop of that service, which cannot report one.
        private KitResult _thrown;

        // maxServices: the largest number of subsystems of the runtime, so the array holds every service.
        internal MultiplayerRestart(SubsystemPump subsystems, int maxServices, KitLog log)
        {
            _subsystems = subsystems;
            _log = log;
            _operations = new OperationTable(OperationCapacity);
            _services = new IMultiplayerService[maxServices];
        }

        // Starts a restart with its time limit. InvalidState with a retry hint while a restart runs,
        // and inside the events of a service. PoolFull when the game has not released
        // OperationCapacity handles. A restart whose services stop at once ends in this call.
        [HotPath]
        internal KitResult Start(MonotonicTime now, TimeSpan timeLimit, out OperationHandle operation)
        {
            operation = default;
            if (_running)
            {
                return KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true);
            }

            _thrown = KitResult.Success;
            _serviceCount = _subsystems.FindMultiplayerServices(_services);
            KitResult allowed = CheckServices();
            if (allowed.Succeeded)
            {
                allowed = _operations.Start(now + timeLimit, out operation);
            }

            if (allowed.Failed)
            {
                ForgetServices();
                return allowed;
            }

            _running = true;
            _operation = operation;
            _startedAt = now;
            _deadline = now + timeLimit;
            _log.Write(LogLevel.Info, StartedMessage);
            BeginServices();
            Step(now);
            return KitResult.Success;
        }

        // Ends the restart when each service has stopped.
        // When the time limit has passed, it first stops each late service at once.
        [HotPath]
        internal void Step(MonotonicTime now)
        {
            if (!_running)
            {
                return;
            }

            if (TryGetServicesResult(out KitResult result))
            {
                Finish(now, result);
                return;
            }

            if (now < _deadline)
            {
                return;
            }

            _log.Write(LogLevel.Warning, LateMessage);
            StopServicesNow();
            if (!TryGetServicesResult(out result))
            {
                // Each service stops at once at the limit, so this is a guard:
                // a service that still has not stopped counts as late.
                result = _thrown.Failed ? _thrown : KitResult.Failure(KitErrorCode.TimedOut);
            }

            Finish(now, result);
        }

        // The shutdown of the runtime ends a running restart with ShutDown, and every later start fails with ShutDown.
        internal void Close(MonotonicTime now)
        {
            if (_running)
            {
                Finish(now, KitResult.Failure(KitErrorCode.ShutDown));
            }

            _operations.Close();
        }

        // Each service checks that it may stop now. The first refusal wins, so no service stops when one refuses.
        [HotPath]
        private KitResult CheckServices()
        {
            for (int index = 0; index < _serviceCount; index++)
            {
                KitResult allowed;
                try
                {
                    allowed = _services[index].CheckRestart();
                }
                catch (Exception exception)
                {
                    allowed = Threw(exception);
                }

                if (allowed.Failed)
                {
                    return allowed;
                }
            }

            return KitResult.Success;
        }

        [HotPath]
        private void BeginServices()
        {
            for (int index = 0; index < _serviceCount; index++)
            {
                try
                {
                    _services[index].BeginRestart();
                }
                catch (Exception exception)
                {
                    _ = Threw(exception);
                }
            }
        }

        [HotPath]
        private void StopServicesNow()
        {
            for (int index = 0; index < _serviceCount; index++)
            {
                try
                {
                    _services[index].StopNow();
                }
                catch (Exception exception)
                {
                    _ = Threw(exception);
                }
            }
        }

        // True when each service has stopped. result: Success, or the first failure of a stop.
        // A service that throws counts as stopped, with its failure, so that the restart ends.
        [HotPath]
        private bool TryGetServicesResult(out KitResult result)
        {
            result = _thrown;
            for (int index = 0; index < _serviceCount; index++)
            {
                bool stopped;
                KitResult stop;
                try
                {
                    stopped = _services[index].TryGetRestartResult(out stop);
                }
                catch (Exception exception)
                {
                    stop = Threw(exception);
                    stopped = true;
                }

                if (!stopped)
                {
                    return false;
                }

                if (result.Succeeded && stop.Failed)
                {
                    result = stop;
                }
            }

            return true;
        }

        [HotPath]
        private void EndServices()
        {
            for (int index = 0; index < _serviceCount; index++)
            {
                try
                {
                    _services[index].EndRestart();
                }
                catch (Exception exception)
                {
                    _ = Threw(exception);
                }
            }
        }

        [HotPath]
        private void ForgetServices()
        {
            for (int index = 0; index < _serviceCount; index++)
            {
                _services[index] = null;
            }

            _serviceCount = 0;
        }

        // Gives the operation its one result, and lets each service start again on demand.
        // The operation may have ended already, by the game's cancel: then it keeps that result.
        [HotPath]
        private void Finish(MonotonicTime now, KitResult result)
        {
            _running = false;
            EndServices();
            ForgetServices();
            _ = _operations.Complete(_operation, result);
            _operation = default;
            _log.Write(LogLevel.Info, EndedMessage, (now - _startedAt).Ticks / TimeSpan.TicksPerMillisecond);
            if (result.Failed)
            {
                _log.Write(LogLevel.Warning, FailedMessage, in result);
            }
        }

        // The failure of a service that threw. The log gets the first exception of each restart, with its HRESULT.
        [HotPath]
        private KitResult Threw(Exception exception)
        {
            KitResult failure =
                KitResult.Failure(KitErrorCode.SdkError, exception.HResult < 0 ? exception.HResult : CallFailed, false);
            if (_thrown.Succeeded)
            {
                _thrown = failure;
                _log.WriteException(LogLevel.Error, ThrewMessage, exception);
            }

            return failure;
        }
    }
}
