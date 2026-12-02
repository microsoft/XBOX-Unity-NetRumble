// The pure rules of a Quick Match group's consent: who is admitted, who agreed and which way the group goes.
// Ported from Godot NetRumble matchmaking_flow.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using NetRumble.Core.Tuning;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    /// <summary>One player of the group's roster, as the group's owner sees it.</summary>
    public readonly struct GroupSeat
    {
        /// <param name="peerId">The player's peer ID in the group's network.</param>
        /// <param name="player">
        /// The player's key: the group lobby's local player for this device, and the authenticated
        /// key of the network for a peer. <see cref="PlayerKey.None"/> while the network has not
        /// proven the key.
        /// </param>
        /// <param name="isBot">True for a practice bot. A group never holds one.</param>
        /// <param name="isReady">True when the player pressed Ready.</param>
        /// <param name="acknowledgedAttempt">The last attempt number that
        /// the player acknowledged, or -1 when it acknowledged none.</param>
        public GroupSeat(int peerId, PlayerKey player, bool isBot, bool isReady, int acknowledgedAttempt)
        {
            PeerId = peerId;
            Player = player;
            IsBot = isBot;
            IsReady = isReady;
            AcknowledgedAttempt = acknowledgedAttempt;
        }

        /// <summary>The player's peer ID in the group's network.</summary>
        public int PeerId { get; }

        /// <summary>The player's key, or <see cref="PlayerKey.None"/> while the network has not proven it.</summary>
        public PlayerKey Player { get; }

        /// <summary>True for a practice bot.</summary>
        public bool IsBot { get; }

        /// <summary>True when the player pressed Ready.</summary>
        public bool IsReady { get; }

        /// <summary>The last attempt number that the player acknowledged, or -1 when it acknowledged none.</summary>
        public int AcknowledgedAttempt { get; }
    }

    /// <summary>One player of an admitted group: the peer and its key.</summary>
    public readonly struct AdmittedPlayer
    {
        public AdmittedPlayer(int peerId, PlayerKey player)
        {
            PeerId = peerId;
            Player = player;
        }

        /// <summary>The player's peer ID in the group's network.</summary>
        public int PeerId { get; }

        /// <summary>The player's key. Never write it to a log.</summary>
        public PlayerKey Player { get; }
    }

    /// <summary>Which way a ready group goes.</summary>
    /// <remarks>Zero is not a route, so an unset value never reads as one.</remarks>
    public enum GroupRoute : byte
    {
        /// <summary>A group that is not full freezes, and it searches with one ticket.</summary>
        Search = 1,

        /// <summary>
        /// A full group starts a private match in its own lobby, with no ticket, because the queue
        /// refuses a ticket that is already at its largest size.
        /// </summary>
        PrivateStart = 2,

        /// <summary>
        /// A full group whose earlier ticket still owes cleanup waits. Its owner looks again when
        /// that cleanup changes.
        /// </summary>
        WaitForTicketCleanup = 3,
    }

    /// <summary>
    /// The admitted group: each player of the roster with its key, when the roster is exactly the
    /// connected members of the group lobby.
    /// </summary>
    /// <remarks>
    /// The group never changes. It keeps the players in the order of <see cref="PlayerKey.CompareTo"/>,
    /// so two devices list the same group in the same order. The keys name players. Never write them
    /// to a log: <see cref="ToString"/> shows only the size.
    /// </remarks>
    public sealed class AdmittedGroup
    {
        private readonly AdmittedPlayer[] _members;
        private readonly ReadOnlyCollection<PlayerKey> _players;

        internal AdmittedGroup(AdmittedPlayer[] members)
        {
            _members = members;
            var players = new PlayerKey[members.Length];
            for (var index = 0; index < players.Length; index++)
            {
                players[index] = members[index].Player;
            }

            _players = Array.AsReadOnly(players);
        }

        /// <summary>How many players the group holds.</summary>
        public int Count => _members.Length;

        /// <summary>The players with their peers, in the order of their keys.</summary>
        public ReadOnlySpan<AdmittedPlayer> Members => _members;

        /// <summary>The keys of the players, in their order.</summary>
        public IReadOnlyList<PlayerKey> Players => _players;

        /// <summary>True when <paramref name="peerId"/> is a player of the group.</summary>
        public bool ContainsPeer(int peerId)
        {
            foreach (var member in _members)
            {
                if (member.PeerId == peerId)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// True when each player of the group but <paramref name="ownerPeerId"/> is one of <paramref name="peers"/>.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="peers"/> is null.</exception>
        internal bool AreOthersIn(int ownerPeerId, ICollection<int> peers)
        {
            if (peers is null)
            {
                throw new ArgumentNullException(nameof(peers));
            }

            foreach (var member in _members)
            {
                if (member.PeerId != ownerPeerId && !peers.Contains(member.PeerId))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>True when <paramref name="other"/> holds the same peers with the same keys.</summary>
        public bool SameAs(AdmittedGroup other)
        {
            if (other is null)
            {
                throw new ArgumentNullException(nameof(other));
            }

            if (other._members.Length != _members.Length)
            {
                return false;
            }

            for (var index = 0; index < _members.Length; index++)
            {
                if (_members[index].PeerId != other._members[index].PeerId
                    || _members[index].Player != other._members[index].Player)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>The group for a log line: its size only.</summary>
        public override string ToString() => "group of " + _members.Length;
    }

    /// <summary>
    /// Who is in the group now: each player's key, or its peer while the network has not proven the
    /// key. A change of it is a change of players, not of a connection.
    /// </summary>
    public sealed class GroupComposition
    {
        private readonly AdmittedPlayer[] _marks;

        internal GroupComposition(AdmittedPlayer[] marks) => _marks = marks;

        /// <summary>True when <paramref name="other"/> names the same players.</summary>
        public bool SameAs(GroupComposition other)
        {
            if (other is null)
            {
                throw new ArgumentNullException(nameof(other));
            }

            if (other._marks.Length != _marks.Length)
            {
                return false;
            }

            for (var index = 0; index < _marks.Length; index++)
            {
                if (CompareMarks(_marks[index], other._marks[index]) != 0)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>The composition for a log line: its size only.</summary>
        public override string ToString() => "composition of " + _marks.Length;

        // A mark is the key, or the peer when the key is not proven yet. Marks without a key come first.
        internal static int CompareMarks(AdmittedPlayer left, AdmittedPlayer right)
        {
            if (left.Player.IsNone || right.Player.IsNone)
            {
                return left.Player.IsNone && right.Player.IsNone
                    ? left.PeerId.CompareTo(right.PeerId)
                    : left.Player.IsNone ? -1 : 1;
            }

            return left.Player.CompareTo(right.Player);
        }
    }

    /// <summary>
    /// The pure rules of a Quick Match group's consent: who is admitted, who agreed to the group as it
    /// is now, and which way the group goes.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The group's owner decides with these rules each time the roster or the group lobby changes.
    /// A group goes only when the exact admitted group is ready, and each member gave its Ready to
    /// the group as it is now. A change of players starts a new attempt number, so a Ready given to
    /// four players never counts for three. Then the group's size picks the route, once.
    /// </para>
    /// <para>
    /// The rules read values and return a decision. They change nothing.
    /// </para>
    /// </remarks>
    public static class GroupConsent
    {
        /// <summary>
        /// Gets the admitted group when the roster is exactly the connected members of the group
        /// lobby. False when the roster holds a bot or a player with no proven key, when a key appears
        /// twice, when the group is empty or larger than the group's size, or when the roster and the
        /// connected members differ. So a lobby member that never joined the network is never left
        /// out of a ticket without a word.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="groupLobby"/>
        /// or <paramref name="tuning"/> is null.</exception>
        public static bool TryAdmit(
            ReadOnlySpan<GroupSeat> roster,
            LobbyView groupLobby,
            MatchmakingTuning tuning,
            [NotNullWhen(true)] out AdmittedGroup? group)
        {
            group = null;
            if (groupLobby is null)
            {
                throw new ArgumentNullException(nameof(groupLobby));
            }

            if (tuning is null)
            {
                throw new ArgumentNullException(nameof(tuning));
            }

            if (roster.IsEmpty || roster.Length > tuning.Capacity || roster.Length != ConnectedCount(groupLobby))
            {
                return false;
            }

            var members = new AdmittedPlayer[roster.Length];
            for (var index = 0; index < roster.Length; index++)
            {
                var seat = roster[index];
                if (seat.IsBot || seat.Player.IsNone || !IsConnectedMember(groupLobby, seat.Player))
                {
                    return false;
                }

                members[index] = new AdmittedPlayer(seat.PeerId, seat.Player);
            }

            Array.Sort(members, (left, right) => left.Player.CompareTo(right.Player));
            for (var index = 1; index < members.Length; index++)
            {
                if (members[index - 1].Player == members[index].Player)
                {
                    return false;
                }
            }

            group = new AdmittedGroup(members);
            return true;
        }

        /// <summary>True when the roster has players, holds no bot, and each player pressed Ready.</summary>
        public static bool AllReady(ReadOnlySpan<GroupSeat> roster)
        {
            if (roster.IsEmpty)
            {
                return false;
            }

            foreach (var seat in roster)
            {
                if (seat.IsBot || !seat.IsReady)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// True when each player gave its Ready to the group as it is now: the owner's own Ready
        /// always counts, and a member's counts once it acknowledged <paramref name="attempt"/>.
        /// </summary>
        public static bool AllConsented(ReadOnlySpan<GroupSeat> roster, int ownerPeerId, int attempt)
        {
            foreach (var seat in roster)
            {
                if (seat.PeerId != ownerPeerId && seat.AcknowledgedAttempt != attempt)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Who is in the group now, for <see cref="GroupComposition.SameAs"/>. Bots do not count. A
        /// lobby connection that comes and goes is no change; a join, a departure or a swap is one.
        /// </summary>
        public static GroupComposition Compose(ReadOnlySpan<GroupSeat> roster)
        {
            var marks = new List<AdmittedPlayer>(roster.Length);
            foreach (var seat in roster)
            {
                if (!seat.IsBot)
                {
                    marks.Add(new AdmittedPlayer(seat.PeerId, seat.Player));
                }
            }

            var sorted = marks.ToArray();
            Array.Sort(sorted, GroupComposition.CompareMarks);
            return new GroupComposition(sorted);
        }

        /// <summary>
        /// The route of an admitted group that is ready and consented: a search when the group is not
        /// full, else a private start, or a wait while an earlier ticket still owes cleanup.
        /// </summary>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public static GroupRoute Route(AdmittedGroup group, MatchmakingTuning tuning, bool ticketCleanupOwed)
        {
            if (group is null)
            {
                throw new ArgumentNullException(nameof(group));
            }

            if (tuning is null)
            {
                throw new ArgumentNullException(nameof(tuning));
            }

            if (group.Count < tuning.Capacity)
            {
                return GroupRoute.Search;
            }

            return ticketCleanupOwed ? GroupRoute.WaitForTicketCleanup : GroupRoute.PrivateStart;
        }

        /// <summary>
        /// True when the frozen group is still exactly the admitted group, and each of its players is
        /// still ready. A search or a private start stops when this turns false.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="frozen"/>,
        /// <paramref name="groupLobby"/> or <paramref name="tuning"/> is null.</exception>
        public static bool IsIntact(
            AdmittedGroup frozen,
            ReadOnlySpan<GroupSeat> roster,
            LobbyView groupLobby,
            MatchmakingTuning tuning)
        {
            if (frozen is null)
            {
                throw new ArgumentNullException(nameof(frozen));
            }

            return TryAdmit(roster, groupLobby, tuning, out var current)
                && current.SameAs(frozen)
                && AllReady(roster);
        }

        private static int ConnectedCount(LobbyView lobby)
        {
            var count = 0;
            foreach (var member in lobby.Members)
            {
                if (member.IsConnected)
                {
                    count++;
                }
            }

            return count;
        }

        private static bool IsConnectedMember(LobbyView lobby, PlayerKey player)
            => lobby.TryFindMember(player, out var member) && member.IsConnected;
    }
}
