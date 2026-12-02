// The play session of a Quick Match: its matches' lobby and network, where the lobby came from, its owner, the group.
// Ported from Godot NetRumble matchmaking_flow.gd and net_manager.gd.
#nullable enable

using System;
using NetRumble.Core.Net;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    /// <summary>
    /// The play session of a Quick Match, as this player takes part in it: the lobby and the network
    /// that its matches use, where the lobby came from, its owner, and this player's own group.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A play session begins when this player holds the match's network: in a matched lobby once the
    /// network is made or joined, in a private match at the commit, and for a player invited into a
    /// later round once its host admitted it. It lasts until the Quick Match ends. Its first match
    /// starts with the players that its host chose (<see cref="FirstStart"/>), and each later round
    /// follows the rules of a hosted match (<see cref="RematchRounds"/>).
    /// </para>
    /// <para>
    /// The session keeps the owner that it first knew. The lobby keeps automatic owner migration,
    /// so the service can move its owner; another owner ends the Quick Match in every phase of the
    /// session, as in Godot, but while a match runs: then the match goes on over Party, and the
    /// owner counts again when the players are back in the lobby. The host of the session is the
    /// owner of its lobby, and it hosts the network.
    /// </para>
    /// <para>
    /// The session keeps the facts and answers questions about them. It changes no phase and calls
    /// no service. The keys, the match ID and the session ID name players and matches: never write
    /// them to a log.
    /// </para>
    /// </remarks>
    internal sealed class PlaySession
    {
        private PlaySession()
        {
        }

        /// <summary>The lobby of the session: a matched lobby, or a private match's own lobby.</summary>
        public LobbyHandle Lobby { get; private init; }

        /// <summary>The match network of the session.</summary>
        public PartyMatchNetwork Network { get; private init; } = null!;

        /// <summary>Where the lobby came from.</summary>
        public PlayOrigin Origin { get; private init; }

        /// <summary>
        /// The ID of a matched lobby's match, or an empty string for a private match. Never write it to a log.
        /// </summary>
        public string MatchId { get; private init; } = string.Empty;

        /// <summary>The session ID of a private match, or the default for a matched lobby.</summary>
        public GroupSessionId SessionId { get; private init; }

        /// <summary>The owner of the lobby that the session first knew.</summary>
        public PlayerKey Owner { get; private init; }

        /// <summary>True when this player hosts the session: it owns the lobby and hosts the network.</summary>
        public bool IsHost => Network.IsHost;

        /// <summary>
        /// This player's own group, this player among them: the group that its search froze, or the
        /// four of a private match. Empty for a player invited into a later round.
        /// </summary>
        public ReadOnlySpan<PlayerKey> Group => GroupKeys;

        private PlayerKey[] GroupKeys { get; init; } = Array.Empty<PlayerKey>();

        /// <summary>
        /// The session of the matched lobby that <paramref name="handoff"/> moved into, with its match network.
        /// </summary>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public static PlaySession Matched(ArrangedHandoff handoff, PartyMatchNetwork network)
        {
            if (handoff is null)
            {
                throw new ArgumentNullException(nameof(handoff));
            }

            var group = new PlayerKey[handoff.Premade.Count];
            for (var index = 0; index < group.Length; index++)
            {
                group[index] = handoff.Premade[index];
            }

            return new PlaySession
            {
                Lobby = handoff.Lobby,
                Network = network ?? throw new ArgumentNullException(nameof(network)),
                Origin = PlayOrigin.Matchmade,
                MatchId = handoff.MatchId,
                Owner = handoff.Owner,
                GroupKeys = group,
            };
        }

        /// <summary>
        /// The session of a private match: the group's own lobby and network, the session ID of the
        /// commit, the group's owner, who hosts the network, and the four players.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="network"/> is null.</exception>
        public static PlaySession Private(
            LobbyHandle lobby,
            PartyMatchNetwork network,
            GroupSessionId sessionId,
            PlayerKey owner,
            ReadOnlySpan<PlayerKey> group)
            => new PlaySession
            {
                Lobby = lobby,
                Network = network ?? throw new ArgumentNullException(nameof(network)),
                Origin = PlayOrigin.Private,
                SessionId = sessionId,
                Owner = owner,
                GroupKeys = group.ToArray(),
            };

        /// <summary>
        /// The session of a later round that an invitation led into, as the rule for invitations confirmed it.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="network"/> is null.</exception>
        /// <exception cref="ArgumentException">The destination is not a later round.</exception>
        public static PlaySession Replacement(
            LobbyHandle lobby,
            PartyMatchNetwork network,
            InviteDestination destination)
        {
            if (!destination.IsAccepted
                || (destination.Kind != InviteDestinationKind.ArrangedRematch
                    && destination.Kind != InviteDestinationKind.PrivateRematch))
            {
                throw new ArgumentException(
                    "An invited player comes into a later round of a matched lobby or of a private match.",
                    nameof(destination));
            }

            return new PlaySession
            {
                Lobby = lobby,
                Network = network ?? throw new ArgumentNullException(nameof(network)),
                Origin = destination.Kind == InviteDestinationKind.ArrangedRematch
                    ? PlayOrigin.Matchmade
                    : PlayOrigin.Private,
                MatchId = destination.MatchId,
                SessionId = destination.SessionId,
                Owner = destination.Owner,
            };
        }

        /// <summary>
        /// True when the lobby shows an owner other than the session's.
        /// A lobby that shows no owner yet changed nothing.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="lobby"/> is null.</exception>
        public bool IsOwnerChanged(LobbyView lobby)
        {
            if (lobby is null)
            {
                throw new ArgumentNullException(nameof(lobby));
            }

            return !lobby.Owner.IsNone && lobby.Owner != Owner;
        }

        /// <summary>
        /// True when the host of the network is the session's owner,
        /// by the key that the network authenticated. Allocates nothing.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="networks"/> is null.</exception>
        public bool IsHostProven(IPartyNetworks networks)
        {
            if (networks is null)
            {
                throw new ArgumentNullException(nameof(networks));
            }

            return networks.TryGetPeerKey(Lobby, MatchPeers.HostPeerId, out var host) && host == Owner;
        }

        /// <summary>
        /// True when the member's own marks fit the session: this build's protocol version, and for a
        /// matched lobby this match's ID too. Allocates nothing.
        /// </summary>
        public bool IsMemberProven(LobbyMember member)
        {
            if (Origin == PlayOrigin.Matchmade)
            {
                var marks = ArrangedMemberMarks.Read(member, MatchId);
                return marks.HasMarks && !marks.IsIncompatible;
            }

            return member.TryGetProperty(LobbyControls.ProtocolKey, out var protocol)
                && NetProtocol.IsCompatible(protocol);
        }

        /// <summary>True when <paramref name="player"/> is one of this player's own group.</summary>
        public bool InGroup(PlayerKey player)
        {
            foreach (var member in GroupKeys)
            {
                if (member == player)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The session for a log line: no ID and no key.</summary>
        public override string ToString() => "play session (" + Origin + (IsHost ? ", host" : ", guest") + ")";
    }
}
