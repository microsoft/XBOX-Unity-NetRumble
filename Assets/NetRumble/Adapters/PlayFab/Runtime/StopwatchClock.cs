using System;
using System.Diagnostics;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    // The clock of the deadlines in Unity: the high-resolution performance counter of the system.
    // It never goes back, it does not follow Time.timeScale, and it reads no Unity state, so any thread can read it.
    internal sealed class StopwatchClock : IMonotonicClock
    {
        private readonly long _startTimestamp;

        internal StopwatchClock()
        {
            _startTimestamp = Stopwatch.GetTimestamp();
        }

        public MonotonicTime Now
        {
            [HotPath]
            get => MonotonicTime.FromElapsed(new TimeSpan(ToTimeSpanTicks(Stopwatch.GetTimestamp() - _startTimestamp)));
        }

        // Splits the value into whole seconds and the rest, so that the multiplication cannot overflow.
        private static long ToTimeSpanTicks(long stopwatchTicks)
        {
            long frequency = Stopwatch.Frequency;
            long seconds = stopwatchTicks / frequency;
            long rest = stopwatchTicks % frequency;
            return (seconds * TimeSpan.TicksPerSecond) + (rest * TimeSpan.TicksPerSecond / frequency);
        }
    }
}
