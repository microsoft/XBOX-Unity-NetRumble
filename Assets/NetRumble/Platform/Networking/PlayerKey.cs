// A player's key in the multiplayer services: an entity type and an entity ID.
// Ported from Godot NetRumble matchmaking_flow.gd.
#nullable enable

using System;

namespace NetRumble.Platform.Networking
{
    /// <summary>A player's key in the multiplayer services: an entity type and an entity ID.</summary>
    /// <remarks>
    /// <para>
    /// Lobbies, Party networks and match tickets name players with this key. The adapters take it
    /// from the services. For a Party peer, it comes from the peer's authenticated endpoint, never
    /// from a message.
    /// </para>
    /// <para>
    /// Both parts are tokens (<see cref="LobbyProperty.IsToken"/>), so a key fits in a lobby
    /// property without escaping. Keys sort by ID, then by type, in ordinal order, so every device
    /// puts a list of keys in the same order.
    /// </para>
    /// <para>
    /// The ID names a player. Never write it to a log, and never show it. <see cref="ToString"/>
    /// shows only the type.
    /// </para>
    /// </remarks>
    public readonly struct PlayerKey : IEquatable<PlayerKey>, IComparable<PlayerKey>
    {
        private readonly string? _type;
        private readonly string? _id;

        /// <exception cref="ArgumentException">The type or the ID is not a token.</exception>
        public PlayerKey(string type, string id)
        {
            if (!LobbyProperty.IsToken(type))
            {
                throw new ArgumentException("An entity type must be a token.", nameof(type));
            }

            if (!LobbyProperty.IsToken(id))
            {
                throw new ArgumentException("An entity ID must be a token.", nameof(id));
            }

            _type = type;
            _id = id;
        }

        /// <summary>No player.</summary>
        public static PlayerKey None => default;

        /// <summary>The entity type, such as <c>title_player_account</c>. Empty for <see cref="None"/>.</summary>
        public string Type => _type ?? string.Empty;

        /// <summary>The entity ID. Empty for <see cref="None"/>. Never write it to a log.</summary>
        public string Id => _id ?? string.Empty;

        /// <summary>True for <see cref="None"/>.</summary>
        public bool IsNone => _id is null;

        /// <summary>
        /// Makes a key from text that a service or another player wrote. Returns false when a part
        /// is not a token.
        /// </summary>
        public static bool TryCreate(string? type, string? id, out PlayerKey key)
        {
            if (LobbyProperty.IsToken(type) && LobbyProperty.IsToken(id))
            {
                key = new PlayerKey(type!, id!);
                return true;
            }

            key = default;
            return false;
        }

        public static bool operator ==(PlayerKey left, PlayerKey right) => left.Equals(right);

        public static bool operator !=(PlayerKey left, PlayerKey right) => !left.Equals(right);

        public bool Equals(PlayerKey other)
            => string.Equals(_id, other._id, StringComparison.Ordinal)
                && string.Equals(_type, other._type, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is PlayerKey other && Equals(other);

        public override int GetHashCode()
            => HashCode.Combine(StringComparer.Ordinal.GetHashCode(Id), StringComparer.Ordinal.GetHashCode(Type));

        /// <summary>Compares the IDs first, then the types, in ordinal order. <see cref="None"/> comes first.</summary>
        public int CompareTo(PlayerKey other)
        {
            var byId = string.CompareOrdinal(Id, other.Id);
            return byId != 0 ? byId : string.CompareOrdinal(Type, other.Type);
        }

        /// <summary>The key for a log line: the type only, because the ID names a player.</summary>
        public override string ToString() => IsNone ? "no player" : "player (" + Type + ")";
    }
}
