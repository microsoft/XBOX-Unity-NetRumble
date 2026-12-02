// An opaque reference to the lobby of a match that a ticket found. It holds no arrangement and no ID.
#nullable enable

using System;
using System.Globalization;

namespace NetRumble.Platform.Networking
{
    /// <summary>
    /// An opaque reference to the lobby of a match that a match ticket found.
    /// <see cref="ILobbies.JoinArranged"/> takes it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The ticket adapter puts one in the view of each matched ticket (<c>TicketView.ArrangedLobby</c>).
    /// The lobby adapter turns it back into that ticket's match. The reference holds no arrangement,
    /// no match ID and no ticket ID. So the rules cannot join a lobby in any other way, and no secret
    /// of the service can reach a log.
    /// </para>
    /// <para>
    /// A reference works only while the caller holds its ticket. A join that starts after the
    /// ticket's release ends with Failed. The adapter never uses a number twice while the game runs.
    /// The default value is <see cref="None"/>.
    /// </para>
    /// </remarks>
    public readonly struct ArrangedLobbyReference : IEquatable<ArrangedLobbyReference>
    {
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not positive.</exception>
        public ArrangedLobbyReference(long value)
        {
            if (value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "An arranged lobby reference is positive.");
            }

            Value = value;
        }

        /// <summary>No lobby.</summary>
        public static ArrangedLobbyReference None => default;

        /// <summary>
        /// The adapter's number: positive, or 0 for <see cref="None"/>. Only the adapters read it.
        /// </summary>
        public long Value { get; }

        /// <summary>True for <see cref="None"/>.</summary>
        public bool IsNone => Value == 0;

        public static bool operator ==(ArrangedLobbyReference left, ArrangedLobbyReference right) => left.Equals(right);

        public static bool operator !=(ArrangedLobbyReference left, ArrangedLobbyReference right)
            => !left.Equals(right);

        public bool Equals(ArrangedLobbyReference other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is ArrangedLobbyReference other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        /// <summary>The reference for a log line. A local number names no player and nothing in the service.</summary>
        public override string ToString()
            => IsNone ? "no arranged lobby" : "arranged lobby " + Value.ToString(CultureInfo.InvariantCulture);
    }
}
