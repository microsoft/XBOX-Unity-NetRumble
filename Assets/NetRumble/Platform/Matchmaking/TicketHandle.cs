// This device's own number for a match ticket. It is not the ticket's ID in the matchmaking service.
#nullable enable

using System;
using System.Globalization;

namespace NetRumble.Platform.Matchmaking
{
    /// <summary>
    /// This device's own number for a match ticket. It is not the ticket's ID in the matchmaking
    /// service (<see cref="TicketView.TicketId"/>), and it means nothing on another device.
    /// </summary>
    /// <remarks>
    /// The ticket adapter gives a new number to each ticket that a create or a join starts, and it
    /// never uses a number twice while the game runs. So news about an old ticket never reaches a
    /// newer one. The default value is <see cref="None"/>.
    /// </remarks>
    public readonly struct TicketHandle : IEquatable<TicketHandle>
    {
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not positive.</exception>
        public TicketHandle(long value)
        {
            if (value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "A ticket handle is positive.");
            }

            Value = value;
        }

        /// <summary>No ticket.</summary>
        public static TicketHandle None => default;

        /// <summary>The number: positive, or 0 for <see cref="None"/>.</summary>
        public long Value { get; }

        /// <summary>True for <see cref="None"/>.</summary>
        public bool IsNone => Value == 0;

        public static bool operator ==(TicketHandle left, TicketHandle right) => left.Equals(right);

        public static bool operator !=(TicketHandle left, TicketHandle right) => !left.Equals(right);

        public bool Equals(TicketHandle other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is TicketHandle other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        /// <summary>The handle for a log line. A local number names no player and no ticket in the service.</summary>
        public override string ToString()
            => IsNone ? "no ticket" : "ticket " + Value.ToString(CultureInfo.InvariantCulture);
    }
}
