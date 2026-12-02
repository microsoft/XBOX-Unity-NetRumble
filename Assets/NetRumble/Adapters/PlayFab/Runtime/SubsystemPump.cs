using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    // Runs the subsystems of the runtime by the rules of IKitSubsystem. The start order is the order of Add. Each
    // frame, PumpRunning pumps each subsystem once, in start order. The shutdown takes the subsystems one at a time,
    // in reverse start order. Each one gets BeginShutdown once. Then the pump pumps it and the subsystems before it,
    // until it is shut down or its time limit passes. When the time limit passes, it gets ForceShutdown once,
    // and the shutdown goes on with the next subsystem. The pump never pumps a forced subsystem again, but it reads
    // its IsShutDown until it is true: until then, a native callback can still reach the code of that subsystem,
    // so the runtime keeps its ownership. When the platform suspends the game, SuspendRunning gives the suspend
    // step to each subsystem that has one, in reverse start order. For a restart of the multiplayer services,
    // FindMultiplayerServices gives the subsystems that own one, in the same order. A subsystem that throws does
    // not stop the others: the pump logs the HRESULT of the exception and goes on. Use it on the main thread only.
    internal sealed class SubsystemPump
    {
        private const string ThrewMessage = "A PlayFab adapter subsystem threw an exception. The others went on.";
        private const string ForcedMessage =
            "A PlayFab adapter subsystem did not shut down in time, so the PlayFab adapter forced it to stop, "
                + "and it waits until the subsystem reports IsShutDown. Its index in the start order:";

        private readonly IKitSubsystem[] _subsystems;
        private readonly IKitSubsystem[] _forced;
        private readonly TimeSpan _shutdownTimeLimit;
        private readonly KitLog _log;
        private int _count;
        private bool _shuttingDown;
        private int _shutdownIndex;
        private bool _shutdownBegun;
        private MonotonicTime _shutdownDeadline;
        private int _forcedCount;
        private int _forcedWaiting;

        internal SubsystemPump(int capacity, TimeSpan shutdownTimeLimit, KitLog log)
        {
            _subsystems = new IKitSubsystem[capacity];
            _forced = new IKitSubsystem[capacity];
            _shutdownTimeLimit = shutdownTimeLimit;
            _log = log;
        }

        // True when the shutdown has taken every subsystem:
        // each one reported IsShutDown, or the pump forced it to stop.
        internal bool HasTakenAll => _shuttingDown && _shutdownIndex < 0;

        // True when the shutdown has taken every subsystem and each one reports IsShutDown,
        // so no native callback can reach the code of a subsystem any more (IKitSubsystem.IsShutDown).
        internal bool IsShutDown => HasTakenAll && _forcedWaiting == 0;

        // The number of subsystems that needed ForceShutdown.
        internal int ForcedCount => _forcedCount;

        internal KitResult Add(IKitSubsystem subsystem)
        {
            if (subsystem == null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (_shuttingDown)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            for (int index = 0; index < _count; index++)
            {
                if (ReferenceEquals(_subsystems[index], subsystem))
                {
                    return KitResult.Failure(KitErrorCode.AlreadyExists);
                }
            }

            if (_count == _subsystems.Length)
            {
                return KitResult.Failure(KitErrorCode.PoolFull);
            }

            _subsystems[_count] = subsystem;
            _count++;
            return KitResult.Success;
        }

        // Pumps each subsystem once, in start order. A subsystem that the
        // game adds during the call gets its first pump in the next frame.
        [HotPath]
        internal void PumpRunning(MonotonicTime now)
        {
            if (_shuttingDown)
            {
                return;
            }

            int count = _count;
            for (int index = 0; index < count; index++)
            {
                PumpOne(_subsystems[index], now);
            }
        }

        internal void StartShutdown()
        {
            if (_shuttingDown)
            {
                return;
            }

            _shuttingDown = true;
            _shutdownIndex = _count - 1;
            _shutdownBegun = false;
        }

        // Gives each running subsystem that has suspend work its suspend step,
        // in reverse start order, as the shutdown does. So a subsystem drops its sessions
        // before the subsystems that it uses. A subsystem that throws does not stop the others.
        [HotPath]
        internal void SuspendRunning()
        {
            if (_shuttingDown)
            {
                return;
            }

            for (int index = _count - 1; index >= 0; index--)
            {
                if (_subsystems[index] is ISuspendableSubsystem suspendable)
                {
                    SuspendOne(suspendable);
                }
            }
        }

        // Fills the array with each running subsystem that owns a multiplayer service,
        // in reverse start order, as the suspend does, and returns their number.
        // The restart of the multiplayer services uses them. The array has room for every subsystem.
        [HotPath]
        internal int FindMultiplayerServices(IMultiplayerService[] services)
        {
            if (_shuttingDown)
            {
                return 0;
            }

            int found = 0;
            for (int index = _count - 1; index >= 0; index--)
            {
                if (_subsystems[index] is IMultiplayerService service)
                {
                    services[found] = service;
                    found++;
                }
            }

            return found;
        }

        // Moves the shutdown forward by one step. First it reads IsShutDown of each forced subsystem that has not
        // reported it yet. Then it moves the subsystem that shuts down forward. Call it again until IsShutDown is true.
        internal void StepShutdown(MonotonicTime now)
        {
            if (!_shuttingDown)
            {
                return;
            }

            CheckForcedSubsystems();
            StepSequence(now);
        }

        private void StepSequence(MonotonicTime now)
        {
            while (_shutdownIndex >= 0)
            {
                IKitSubsystem current = _subsystems[_shutdownIndex];
                if (!_shutdownBegun)
                {
                    _shutdownBegun = true;
                    _shutdownDeadline = now + _shutdownTimeLimit;
                    BeginShutdownOf(current);
                }

                if (IsShutDownSafely(current))
                {
                    Retire();
                    continue;
                }

                if (now >= _shutdownDeadline)
                {
                    _log.Write(LogLevel.Warning, ForcedMessage, _shutdownIndex);
                    ForceShutdownOf(current);
                    _forced[_forcedCount] = current;
                    _forcedCount++;
                    _forcedWaiting++;
                    Retire();
                    continue;
                }

                // The subsystem that shuts down still needs the subsystems that started before it.
                for (int index = 0; index <= _shutdownIndex; index++)
                {
                    PumpOne(_subsystems[index], now);
                }

                return;
            }
        }

        // A forced subsystem stays here until it reports IsShutDown. The pump calls no other member of it.
        private void CheckForcedSubsystems()
        {
            if (_forcedWaiting == 0)
            {
                return;
            }

            for (int index = 0; index < _forcedCount; index++)
            {
                IKitSubsystem forced = _forced[index];
                if (forced != null && IsShutDownSafely(forced))
                {
                    _forced[index] = null;
                    _forcedWaiting--;
                }
            }
        }

        private void PumpOne(IKitSubsystem subsystem, MonotonicTime now)
        {
            try
            {
                subsystem.Pump(now);
            }
            catch (Exception exception)
            {
                _log.WriteException(LogLevel.Error, ThrewMessage, exception);
            }
        }

        [HotPath]
        private void SuspendOne(ISuspendableSubsystem subsystem)
        {
            try
            {
                subsystem.Suspend();
            }
            catch (Exception exception)
            {
                _log.WriteException(LogLevel.Error, ThrewMessage, exception);
            }
        }

        private void BeginShutdownOf(IKitSubsystem subsystem)
        {
            try
            {
                subsystem.BeginShutdown();
            }
            catch (Exception exception)
            {
                _log.WriteException(LogLevel.Error, ThrewMessage, exception);
            }
        }

        private void ForceShutdownOf(IKitSubsystem subsystem)
        {
            try
            {
                subsystem.ForceShutdown();
            }
            catch (Exception exception)
            {
                _log.WriteException(LogLevel.Error, ThrewMessage, exception);
            }
        }

        private bool IsShutDownSafely(IKitSubsystem subsystem)
        {
            try
            {
                return subsystem.IsShutDown;
            }
            catch (Exception exception)
            {
                _log.WriteException(LogLevel.Error, ThrewMessage, exception);
                return false;
            }
        }

        // The shutdown has taken the subsystem: it reported IsShutDown, or it was forced and now waits in _forced.
        // The slot in the start order is free, so the pump never pumps it again.
        private void Retire()
        {
            _subsystems[_shutdownIndex] = null;
            _shutdownIndex--;
            _shutdownBegun = false;
        }
    }
}
