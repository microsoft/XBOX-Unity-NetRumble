// The number of one request to a multiplayer service. The answer to the request carries it back.
// Ported from Godot NetRumble matchmaking_flow.gd.
#nullable enable

using System;
using System.Globalization;

namespace NetRumble.Platform
{
    /// <summary>
    /// The number of one request to a multiplayer service. The answer to the request carries the
    /// same number.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A call of <see cref="Networking.ILobbies"/> or <see cref="Networking.IPartyNetworks"/> that
    /// starts work on a service returns a number at once. The service answers later, from its own
    /// update. A step of an online flow waits for one number, and it ignores an answer that
    /// carries another number.
    /// </para>
    /// <para>
    /// To ignore an answer is not to release what the request made. A step that stops waiting
    /// while its request is still open gives the request to the service with
    /// <see cref="IServiceRequests.Abandon"/>.
    /// </para>
    /// <para>
    /// One service never gives the same number twice while the game runs. The default value is
    /// <see cref="None"/>.
    /// </para>
    /// </remarks>
    public readonly struct RequestId : IEquatable<RequestId>
    {
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not positive.</exception>
        public RequestId(long value)
        {
            if (value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "A request number is positive.");
            }

            Value = value;
        }

        /// <summary>No request.</summary>
        public static RequestId None => default;

        /// <summary>The number: positive, or 0 for <see cref="None"/>.</summary>
        public long Value { get; }

        /// <summary>True for <see cref="None"/>.</summary>
        public bool IsNone => Value == 0;

        public static bool operator ==(RequestId left, RequestId right) => left.Equals(right);

        public static bool operator !=(RequestId left, RequestId right) => !left.Equals(right);

        public bool Equals(RequestId other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is RequestId other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        /// <summary>The number for a log line. It names no player and no service object.</summary>
        public override string ToString()
            => IsNone ? "no request" : "request " + Value.ToString(CultureInfo.InvariantCulture);
    }
}
