// The moment at which a step of an online flow stops waiting, as a reading of the monotonic clock.
// Ported from Godot NetRumble online_flow_clock.gd and matchmaking_flow.gd.
#nullable enable

using System;

namespace NetRumble.Platform
{
    /// <summary>
    /// The moment at which a step stops waiting, as a reading of the <see cref="IMonotonicClock"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A step takes its budget once, when it begins, with <see cref="After"/>. The calls inside the
    /// step spend what is left of the same deadline. An answer or a message never renews it.
    /// </para>
    /// <para>
    /// A deadline has passed when the clock reaches it. Equality counts, so a check made exactly
    /// at the deadline never grants one more wait. The default value has passed already, so a
    /// deadline that nobody set never waits.
    /// </para>
    /// <para>
    /// A deadline is a reading of this device's clock, and the clock of another device starts at
    /// another moment. So send <see cref="Remaining"/> to another device, never the deadline.
    /// </para>
    /// </remarks>
    public readonly struct Deadline
    {
        // The largest number of milliseconds that a TimeSpan holds.
        private const long MaxTimeSpanMilliseconds = long.MaxValue / TimeSpan.TicksPerMillisecond;

        private readonly long _atMilliseconds;

        private Deadline(long atMilliseconds) => _atMilliseconds = atMilliseconds;

        /// <summary>
        /// The deadline <paramref name="budget"/> after the clock's current reading. The budget is
        /// rounded to the nearest millisecond.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="clock"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="budget"/> is negative.</exception>
        public static Deadline After(IMonotonicClock clock, TimeSpan budget)
        {
            if (clock is null)
            {
                throw new ArgumentNullException(nameof(clock));
            }

            if (budget < TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(budget), "A budget is never negative.");
            }

            var wholeMilliseconds = budget.Ticks / TimeSpan.TicksPerMillisecond;
            var restTicks = budget.Ticks % TimeSpan.TicksPerMillisecond;
            var budgetMilliseconds = restTicks * 2 >= TimeSpan.TicksPerMillisecond
                ? wholeMilliseconds + 1
                : wholeMilliseconds;

            return new Deadline(clock.NowMilliseconds + budgetMilliseconds);
        }

        /// <summary>True once the clock has reached the deadline.</summary>
        public bool HasPassed(IMonotonicClock clock) => clock.NowMilliseconds >= _atMilliseconds;

        /// <summary>The time that is left before the deadline. It is never negative.</summary>
        public TimeSpan Remaining(IMonotonicClock clock)
        {
            var leftMilliseconds = Math.Min(
                Math.Max(0L, _atMilliseconds - clock.NowMilliseconds),
                MaxTimeSpanMilliseconds);

            return new TimeSpan(leftMilliseconds * TimeSpan.TicksPerMillisecond);
        }
    }
}
