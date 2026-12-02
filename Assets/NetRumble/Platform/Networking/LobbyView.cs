// What this device knows now about one lobby that it holds: the owner, the members, the lock and the setup.
// Ported from Godot NetRumble party_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

namespace NetRumble.Platform.Networking
{
    /// <summary>
    /// Whether a lobby member hears the lobby's changes: its connection to the lobby service's notifications, as the
    /// service reports it.
    /// </summary>
    /// <remarks>Zero is not a state, so an unset value never reads as one.</remarks>
    public enum LobbyNotifications : byte
    {
        /// <summary>The lobby service does not say.</summary>
        Unknown = 1,

        /// <summary>The member's connection to the lobby's notifications is up.</summary>
        Connected,

        /// <summary>
        /// The member's connection to the lobby's notifications is down, or not up yet. The member stays in the
        /// lobby, but it hears no change of the lobby.
        /// </summary>
        NotConnected,
    }

    /// <summary>One member of a lobby: the player, its connection, and its member properties.</summary>
    public readonly struct LobbyMember
    {
        private readonly LobbyEntry[]? _properties;

        /// <summary>A member whose connection to the lobby's notifications the lobby service does not report.</summary>
        /// <exception cref="ArgumentException">
        /// The player is <see cref="PlayerKey.None"/>, a property has no key, or a key appears twice.
        /// </exception>
        /// <exception cref="ArgumentNullException"><paramref name="properties"/> is null.</exception>
        public LobbyMember(PlayerKey player, bool isConnected, IReadOnlyList<LobbyEntry> properties)
            : this(player, isConnected, properties, LobbyNotifications.Unknown)
        {
        }

        /// <exception cref="ArgumentException">
        /// The player is <see cref="PlayerKey.None"/>, a property has no key, or a key appears twice.
        /// </exception>
        /// <exception cref="ArgumentNullException"><paramref name="properties"/> is null.</exception>
        public LobbyMember(
            PlayerKey player,
            bool isConnected,
            IReadOnlyList<LobbyEntry> properties,
            LobbyNotifications notifications)
        {
            if (player.IsNone)
            {
                throw new ArgumentException("A lobby member is a player.", nameof(player));
            }

            Player = player;
            IsConnected = isConnected;
            Notifications = notifications;
            _properties = LobbyLists.CopyEntries(properties, nameof(properties));
        }

        /// <summary>The member's key.</summary>
        public PlayerKey Player { get; }

        /// <summary>
        /// True while the lobby service reports the member as connected. A member that is not
        /// connected is still in the lobby.
        /// </summary>
        public bool IsConnected { get; }

        /// <summary>
        /// The member's connection to the lobby's notifications, as the lobby service reports it.
        /// The rules of the game do not read it: only the diagnostics of development builds count it.
        /// </summary>
        public LobbyNotifications Notifications { get; }

        /// <summary>The member's own properties. Never write their texts to a log.</summary>
        public ReadOnlySpan<LobbyEntry> Properties => _properties;

        /// <summary>Gets the text of one member property. Returns false when the member does not have it.</summary>
        public bool TryGetProperty(string key, [MaybeNullWhen(false)] out string value)
            => LobbyLists.TryFind(_properties, key, out value);
    }

    /// <summary>What this device knows now about one lobby that it holds.</summary>
    /// <remarks>
    /// <para>
    /// The lobby adapter makes a new view each time the lobby changes, and then raises
    /// <see cref="ILobbies.LobbyChanged"/>. A view never changes, so the rules can keep one during a
    /// step. Reading a view allocates nothing, so the rules can read a lobby at each step.
    /// </para>
    /// <para>
    /// The view comes from the service, which other players also write. The adapter drops a
    /// property whose key is not a token, and a member whose key is not a valid
    /// <see cref="PlayerKey"/>. NetRumble's rules check each text when they read it.
    /// </para>
    /// <para>
    /// Never write a property's text or a member's ID to a log.
    /// </para>
    /// </remarks>
    public sealed class LobbyView
    {
        private readonly LobbyMember[] _members;

        /// <param name="localPlayer">This device's player.</param>
        /// <param name="owner">The owner, or <see cref="PlayerKey.None"/> while the lobby has none.</param>
        /// <param name="isLocked">True when the lobby takes no new members.</param>
        /// <param name="setup">The lobby's size, access, search properties and lobby properties now.</param>
        /// <param name="members">The members. Each player appears once.</param>
        /// <exception cref="ArgumentNullException">The setup or the members are null.</exception>
        /// <exception cref="ArgumentException">
        /// The local player is <see cref="PlayerKey.None"/>, a member is not set, or a player appears twice.
        /// </exception>
        public LobbyView(
            PlayerKey localPlayer,
            PlayerKey owner,
            bool isLocked,
            LobbySetup setup,
            IReadOnlyList<LobbyMember> members)
        {
            if (localPlayer.IsNone)
            {
                throw new ArgumentException("A lobby view names the local player.", nameof(localPlayer));
            }

            LocalPlayer = localPlayer;
            Owner = owner;
            IsLocked = isLocked;
            Setup = setup ?? throw new ArgumentNullException(nameof(setup));
            _members = CopyMembers(members);
        }

        /// <summary>This device's player.</summary>
        public PlayerKey LocalPlayer { get; }

        /// <summary>The owner, or <see cref="PlayerKey.None"/> while the lobby has none.</summary>
        public PlayerKey Owner { get; }

        /// <summary>True when this device's player owns the lobby.</summary>
        public bool LocalPlayerIsOwner => !Owner.IsNone && Owner == LocalPlayer;

        /// <summary>True when the lobby takes no new members.</summary>
        public bool IsLocked { get; }

        /// <summary>The lobby's size, access, search properties and lobby properties now.</summary>
        public LobbySetup Setup { get; }

        /// <summary>The members, in the order of the service.</summary>
        public ReadOnlySpan<LobbyMember> Members => _members;

        /// <summary>
        /// Finds the member who is <paramref name="player"/>. Returns false when that player is not a member.
        /// </summary>
        public bool TryFindMember(PlayerKey player, out LobbyMember member)
        {
            foreach (var candidate in _members)
            {
                if (candidate.Player == player)
                {
                    member = candidate;
                    return true;
                }
            }

            member = default;
            return false;
        }

        private static LobbyMember[] CopyMembers(IReadOnlyList<LobbyMember> members)
        {
            if (members is null)
            {
                throw new ArgumentNullException(nameof(members));
            }

            var copy = new LobbyMember[members.Count];
            for (var index = 0; index < copy.Length; index++)
            {
                var member = members[index];
                if (member.Player.IsNone)
                {
                    throw new ArgumentException("Each lobby member is a player.", nameof(members));
                }

                for (var earlier = 0; earlier < index; earlier++)
                {
                    if (copy[earlier].Player == member.Player)
                    {
                        throw new ArgumentException("Each player is a member once.", nameof(members));
                    }
                }

                copy[index] = member;
            }

            return copy;
        }
    }
}
