// The setup of a lobby: its size, its access, its search properties and its lobby properties.
// Ported from Godot NetRumble party_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace NetRumble.Platform.Networking
{
    /// <summary>Who can find a lobby.</summary>
    /// <remarks>Zero is not an access, so an unset value never reads as one.</remarks>
    public enum LobbyAccess : byte
    {
        /// <summary>A lobby search can find the lobby.</summary>
        Public = 1,

        /// <summary>
        /// No lobby search finds the lobby. Players come in only by an invitation or by an
        /// arrangement of the matchmaking service.
        /// </summary>
        Private = 2,
    }

    /// <summary>The setup of a lobby: its size, its access, its search properties and its lobby properties.</summary>
    /// <remarks>
    /// <para>
    /// <see cref="ILobbies.Create"/> takes the setup of a new lobby. A <see cref="LobbyView"/> holds
    /// the setup that a lobby has now.
    /// </para>
    /// <para>
    /// The lobby adapter gives every lobby that it makes two more settings, which Quick Match
    /// needs. The first is automatic owner migration: when the owner leaves or drops, the service
    /// makes another member the owner. The second: every member can invite players, not only the
    /// owner.
    /// </para>
    /// <para>
    /// Each key appears once in each list. The setup keeps its own copy of each list, and it never
    /// changes.
    /// </para>
    /// </remarks>
    public sealed class LobbySetup
    {
        /// <summary>The smallest size of a lobby. A match needs two players.</summary>
        public const int MinMembers = 2;

        private readonly LobbyProperty[] _searchProperties;
        private readonly LobbyEntry[] _properties;

        /// <param name="maxMembers">How many players the lobby holds, from <see cref="MinMembers"/> up.</param>
        /// <param name="access">Who can find the lobby.</param>
        /// <param name="searchProperties">The properties that a lobby search can filter on.</param>
        /// <param name="properties">The lobby properties, which only the lobby's members can read.</param>
        /// <exception cref="ArgumentNullException">A list is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The size or the access is not valid.</exception>
        /// <exception cref="ArgumentException">A property has no key, or a key appears twice in a list.</exception>
        public LobbySetup(
            int maxMembers,
            LobbyAccess access,
            IReadOnlyList<LobbyProperty> searchProperties,
            IReadOnlyList<LobbyEntry> properties)
        {
            if (maxMembers < MinMembers)
            {
                throw new ArgumentOutOfRangeException(nameof(maxMembers), "A lobby holds at least two players.");
            }

            if (access != LobbyAccess.Public && access != LobbyAccess.Private)
            {
                throw new ArgumentOutOfRangeException(nameof(access), "A lobby is public or private.");
            }

            MaxMembers = maxMembers;
            Access = access;
            _searchProperties = LobbyLists.CopySearchProperties(searchProperties, nameof(searchProperties));
            _properties = LobbyLists.CopyEntries(properties, nameof(properties));
        }

        /// <summary>How many players the lobby holds.</summary>
        public int MaxMembers { get; }

        /// <summary>Who can find the lobby.</summary>
        public LobbyAccess Access { get; }

        /// <summary>The properties that a lobby search can filter on.</summary>
        public ReadOnlySpan<LobbyProperty> SearchProperties => _searchProperties;

        /// <summary>The lobby properties. Never write their texts to a log.</summary>
        public ReadOnlySpan<LobbyEntry> Properties => _properties;

        /// <summary>Gets the value of one search property. Returns false when the lobby does not have it.</summary>
        public bool TryGetSearchProperty(string key, [MaybeNullWhen(false)] out string value)
            => LobbyLists.TryFind(_searchProperties, key, out value);

        /// <summary>Gets the text of one lobby property. Returns false when the lobby does not have it.</summary>
        public bool TryGetProperty(string key, [MaybeNullWhen(false)] out string value)
            => LobbyLists.TryFind(_properties, key, out value);
    }
}
