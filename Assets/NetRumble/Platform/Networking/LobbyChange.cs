// One checked update of a lobby: its access, its properties, and the local member's own properties.
// Ported from Godot NetRumble party_service.gd.
#nullable enable

using System;
using System.Collections.Generic;

namespace NetRumble.Platform.Networking
{
    /// <summary>
    /// One checked update of a lobby: a new access, search properties, lobby properties, and the
    /// local member's own properties.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Only the owner may change the access, the search properties and the lobby properties. Each
    /// member may change its own member properties. A property that the change does not name keeps
    /// its text.
    /// </para>
    /// <para>
    /// The lock of a lobby has its own calls, <see cref="ILobbies.Lock"/> and
    /// <see cref="ILobbies.Unlock"/>.
    /// </para>
    /// <para>
    /// Each key appears once in each list. The change keeps its own copy of each list, and it never
    /// changes.
    /// </para>
    /// </remarks>
    public sealed class LobbyChange
    {
        private readonly LobbyProperty[] _searchProperties;
        private readonly LobbyEntry[] _properties;
        private readonly LobbyEntry[] _memberProperties;

        /// <param name="access">The new access, or null to keep the access.</param>
        /// <param name="searchProperties">Search properties to write. The owner only.</param>
        /// <param name="properties">Lobby properties to write. The owner only.</param>
        /// <param name="memberProperties">The local member's own properties to write.</param>
        /// <exception cref="ArgumentNullException">A list is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The access is not valid.</exception>
        /// <exception cref="ArgumentException">
        /// A property has no key, a key appears twice in a list, or the change changes nothing.
        /// </exception>
        public LobbyChange(
            LobbyAccess? access,
            IReadOnlyList<LobbyProperty> searchProperties,
            IReadOnlyList<LobbyEntry> properties,
            IReadOnlyList<LobbyEntry> memberProperties)
        {
            if (access.HasValue && access.Value != LobbyAccess.Public && access.Value != LobbyAccess.Private)
            {
                throw new ArgumentOutOfRangeException(nameof(access), "A lobby is public or private.");
            }

            Access = access;
            _searchProperties = LobbyLists.CopySearchProperties(searchProperties, nameof(searchProperties));
            _properties = LobbyLists.CopyEntries(properties, nameof(properties));
            _memberProperties = LobbyLists.CopyEntries(memberProperties, nameof(memberProperties));

            if (!access.HasValue
                && _searchProperties.Length == 0
                && _properties.Length == 0
                && _memberProperties.Length == 0)
            {
                throw new ArgumentException("A lobby change must change something.", nameof(access));
            }
        }

        /// <summary>The new access, or null to keep the access.</summary>
        public LobbyAccess? Access { get; }

        /// <summary>The search properties to write.</summary>
        public ReadOnlySpan<LobbyProperty> SearchProperties => _searchProperties;

        /// <summary>The lobby properties to write. Never write their texts to a log.</summary>
        public ReadOnlySpan<LobbyEntry> Properties => _properties;

        /// <summary>The local member's own properties to write. Never write their texts to a log.</summary>
        public ReadOnlySpan<LobbyEntry> MemberProperties => _memberProperties;
    }
}
