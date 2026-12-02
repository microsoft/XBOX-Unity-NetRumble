using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// An instant on a monotonic clock: the time since a fixed start, on a clock that never goes back.
    /// </summary>
    /// <remarks>
    /// Use it for deadlines. It is not a date or a time of day.
    /// Compare two instants only when they come from the same clock.
    /// The arithmetic saturates: a result stops at the smallest or the largest value, and it never wraps.
    /// </remarks>
    public readonly struct MonotonicTime : IEquatable<MonotonicTime>, IComparable<MonotonicTime>
    {
        private readonly long _ticks;

        private MonotonicTime(long ticks)
        {
            _ticks = ticks;
        }

        /// <summary>
        /// Gets the time since the start of the clock.
        /// </summary>
        public TimeSpan Elapsed
        {
            [HotPath]
            get => new TimeSpan(_ticks);
        }

        /// <summary>
        /// Makes an instant from the time since the start of the clock.
        /// </summary>
        /// <param name="elapsed">The time since the start of the clock.</param>
        /// <returns>The instant.</returns>
        [HotPath]
        public static MonotonicTime FromElapsed(TimeSpan elapsed) => new MonotonicTime(elapsed.Ticks);

        /// <summary>
        /// Adds a duration to an instant, for example to make a deadline.
        /// </summary>
        /// <param name="time">The instant.</param>
        /// <param name="duration">The duration to add.</param>
        /// <returns>The later instant. It stops at the largest or the smallest value instead of wrapping.</returns>
        [HotPath]
        public static MonotonicTime operator +(MonotonicTime time, TimeSpan duration) =>
            new MonotonicTime(SaturatingAdd(time._ticks, duration.Ticks));

        /// <summary>
        /// Gets the duration between two instants.
        /// </summary>
        /// <param name="later">The later instant.</param>
        /// <param name="earlier">The earlier instant.</param>
        /// <returns>
        /// The duration. It is negative when <paramref name="later"/> is earlier.
        /// It stops at the largest or the smallest value instead of wrapping.
        /// </returns>
        [HotPath]
        public static TimeSpan operator -(MonotonicTime later, MonotonicTime earlier) =>
            new TimeSpan(SaturatingSubtract(later._ticks, earlier._ticks));

        /// <summary>
        /// Tells whether two instants are equal.
        /// </summary>
        /// <param name="left">The first instant.</param>
        /// <param name="right">The second instant.</param>
        /// <returns>True when the instants are equal.</returns>
        [HotPath]
        public static bool operator ==(MonotonicTime left, MonotonicTime right) => left._ticks == right._ticks;

        /// <summary>
        /// Tells whether two instants differ.
        /// </summary>
        /// <param name="left">The first instant.</param>
        /// <param name="right">The second instant.</param>
        /// <returns>True when the instants differ.</returns>
        [HotPath]
        public static bool operator !=(MonotonicTime left, MonotonicTime right) => left._ticks != right._ticks;

        /// <summary>
        /// Tells whether one instant is earlier than another.
        /// </summary>
        /// <param name="left">The first instant.</param>
        /// <param name="right">The second instant.</param>
        /// <returns>True when <paramref name="left"/> is earlier.</returns>
        [HotPath]
        public static bool operator <(MonotonicTime left, MonotonicTime right) => left._ticks < right._ticks;

        /// <summary>
        /// Tells whether one instant is later than another.
        /// </summary>
        /// <param name="left">The first instant.</param>
        /// <param name="right">The second instant.</param>
        /// <returns>True when <paramref name="left"/> is later.</returns>
        [HotPath]
        public static bool operator >(MonotonicTime left, MonotonicTime right) => left._ticks > right._ticks;

        /// <summary>
        /// Tells whether one instant is earlier than another or equal to it.
        /// </summary>
        /// <param name="left">The first instant.</param>
        /// <param name="right">The second instant.</param>
        /// <returns>True when <paramref name="left"/> is earlier or equal.</returns>
        [HotPath]
        public static bool operator <=(MonotonicTime left, MonotonicTime right) => left._ticks <= right._ticks;

        /// <summary>
        /// Tells whether one instant is later than another or equal to it.
        /// </summary>
        /// <param name="left">The first instant.</param>
        /// <param name="right">The second instant.</param>
        /// <returns>True when <paramref name="left"/> is later or equal.</returns>
        [HotPath]
        public static bool operator >=(MonotonicTime left, MonotonicTime right) => left._ticks >= right._ticks;

        /// <summary>
        /// Compares this instant with another instant.
        /// </summary>
        /// <param name="other">The other instant.</param>
        /// <returns>
        /// A negative number when this instant is earlier, 0 when they are equal,
        /// and a positive number when this instant is later.
        /// </returns>
        [HotPath]
        public int CompareTo(MonotonicTime other) => _ticks < other._ticks ? -1 : (_ticks > other._ticks ? 1 : 0);

        /// <summary>
        /// Tells whether this instant equals another instant.
        /// </summary>
        /// <param name="other">The other instant.</param>
        /// <returns>True when the instants are equal.</returns>
        [HotPath]
        public bool Equals(MonotonicTime other) => _ticks == other._ticks;

        /// <summary>
        /// Tells whether this instant equals an object.
        /// </summary>
        /// <param name="obj">The object.</param>
        /// <returns>True when the object is an equal instant.</returns>
        [HotPath]
        public override bool Equals(object obj) => obj is MonotonicTime other && _ticks == other._ticks;

        /// <summary>
        /// Gets a hash code for the instant.
        /// </summary>
        /// <returns>The hash code.</returns>
        [HotPath]
        public override int GetHashCode() => unchecked((int)_ticks ^ (int)(_ticks >> 32));

        private static long SaturatingAdd(long left, long right)
        {
            long sum = unchecked(left + right);

            // The sum overflowed when both values have the same sign and the sum has the other sign.
            if (((left ^ sum) & (right ^ sum)) < 0)
            {
                return left < 0 ? long.MinValue : long.MaxValue;
            }

            return sum;
        }

        private static long SaturatingSubtract(long left, long right)
        {
            long difference = unchecked(left - right);

            // The difference overflowed when the values have different
            // signs and the difference does not have the sign of left.
            if (((left ^ right) & (left ^ difference)) < 0)
            {
                return left < 0 ? long.MinValue : long.MaxValue;
            }

            return difference;
        }
    }
}
