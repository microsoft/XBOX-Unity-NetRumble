// This device's own number for a lobby that it holds. It is not the lobby's ID in the service.
#nullable enable

using System;
using System.Globalization;

namespace NetRumble.Platform.Networking
{
    /// <summary>
    /// This device's own number for a lobby that it holds. It is not the lobby's ID in the
    /// lobby service, and it means nothing on another device.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The lobby adapter gives a new number to each lobby that a create or a join brings in, and it
    /// never uses a number twice while the game runs. So a late answer about a lobby that is gone
    /// never reaches a newer lobby.
    /// </para>
    /// <para>
    /// The Party network of a lobby uses the same number (<see cref="IPartyNetworks"/>). The
    /// default value is <see cref="None"/>.
    /// </para>
    /// </remarks>
    public readonly struct LobbyHandle : IEquatable<LobbyHandle>
    {
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not positive.</exception>
        public LobbyHandle(long value)
        {
            if (value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "A lobby handle is positive.");
            }

            Value = value;
        }

        /// <summary>No lobby.</summary>
        public static LobbyHandle None => default;

        /// <summary>The number: positive, or 0 for <see cref="None"/>.</summary>
        public long Value { get; }

        /// <summary>True for <see cref="None"/>.</summary>
        public bool IsNone => Value == 0;

        public static bool operator ==(LobbyHandle left, LobbyHandle right) => left.Equals(right);

        public static bool operator !=(LobbyHandle left, LobbyHandle right) => !left.Equals(right);

        public bool Equals(LobbyHandle other) => Value == other.Value;

        public override bool Equals(object? obj) => obj is LobbyHandle other && Equals(other);

        public override int GetHashCode() => Value.GetHashCode();

        /// <summary>The handle for a log line. A local number names no player and no lobby in the service.</summary>
        public override string ToString()
            => IsNone ? "no lobby" : "lobby " + Value.ToString(CultureInfo.InvariantCulture);
    }
}
