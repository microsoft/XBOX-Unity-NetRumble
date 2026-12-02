// The first match of a Quick Match play session: who its host admits and chooses, the commit checks, how others follow.
// Ported from Godot NetRumble net_manager.gd and matchmaking_flow.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using NetRumble.Core.Net;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    /// <summary>Whether the host of a matched lobby can choose the first match's players now.</summary>
    /// <remarks>Zero is not a readiness, so an unset value never reads as one.</remarks>
    internal enum StartReadiness : byte
    {
        /// <summary>
        /// Something is not there yet: too few players,
        /// or a player still on its way, unproven or not done with its old group.
        /// </summary>
        Waiting = 1,

        /// <summary>
        /// The players present can start: two to four, each one connected,
        /// admitted, proven and done with its old group.
        /// </summary>
        Ready,

        /// <summary>Another player owns the lobby now.</summary>
        OwnerChanged,

        /// <summary>
        /// The lobby has the wrong size, more members than a full group, or a member of another version or match.
        /// </summary>
        Incompatible,
    }

    /// <summary>
    /// What a player who is not the host reads from the host's published choice of the first match's players.
    /// </summary>
    /// <remarks>Zero is not a verdict, so an unset value never reads as one.</remarks>
    internal enum ChoiceVerdict : byte
    {
        /// <summary>
        /// No choice of this session's first match can be read yet, or this player cannot follow it yet.
        /// </summary>
        Pending = 1,

        /// <summary>The choice names this player and its whole group, and this player can follow it.</summary>
        Included,

        /// <summary>The first match starts without this player: it arrived after the choice.</summary>
        Excluded,

        /// <summary>The first match starts with this player but without its whole group.</summary>
        GroupExcluded,
    }

    /// <summary>
    /// The first match of a play session, as this player takes part in it: the host's admission of
    /// the players who arrive, its choice of the players to start with and the checks of its commit,
    /// and each other player's reading of that choice.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The host of a matched lobby</b> admits, while the players arrive, each one that is a
    /// connected member of the lobby with this match's marks, up to a full match. A player whose
    /// marks the lobby does not show yet waits. It chooses the players the moment the members present
    /// are two to four, each one connected, admitted, proven and done with its old group, its own
    /// group all among them. There is no wait for a fourth player. From the choice on, the players
    /// are fixed: the commit locks the lobby, reads everything again, publishes the choice and
    /// starts, on one budget taken at the choice. A chosen player lost before the match runs ends
    /// the Quick Match; the choice is never made smaller.
    /// </para>
    /// <para>
    /// <b>The host of a private match</b> starts with exactly the four who readied, on the peers
    /// that they held when the group froze, on the same budget, taken at the commit.
    /// </para>
    /// <para>
    /// <b>Each other player</b> follows the first start once the choice that its host published
    /// names it and its whole group, its own admission is complete, and its host is proven the
    /// lobby's owner. A choice that leaves it or its group out ends its Quick Match. When the host's
    /// start reaches it before it can follow, its wait ends at the earlier of its own bound and the
    /// commit's budget after that moment.
    /// </para>
    /// <para>
    /// The first start keeps the facts and answers questions about them. It changes no phase and
    /// calls no service: the state machine of the Quick Match does both.
    /// </para>
    /// </remarks>
    internal sealed class FirstStart
    {
        private readonly PlaySession _session;
        private readonly FlowContext _context;

        // The host of a matched lobby: each peer that it admitted before the choice, with its key,
        // so that a departure can be named after the network no longer knows the peer.
        private readonly Dictionary<int, PlayerKey> _admitted = new Dictionary<int, PlayerKey>();

        private PlayerKey[] _chosenPlayers = Array.Empty<PlayerKey>();

        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public FirstStart(PlaySession session, FlowContext context)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            _context = context ?? throw new ArgumentNullException(nameof(context));
        }

        /// <summary>The gate of the first match, once the host chose its players; else null.</summary>
        public FirstMatchCohort? Cohort { get; private set; }

        /// <summary>
        /// True once the players are chosen: by this host, or, for another player, read from the host's choice.
        /// </summary>
        public bool IsChosen => _chosenPlayers.Length > 0;

        /// <summary>How many players the first match starts with, once they are chosen; else 0.</summary>
        public int ChosenCount => _chosenPlayers.Length;

        /// <summary>
        /// The end of the commit's budget: for the host, from its choice or its commit; for another
        /// player, from the moment that its host's start reached it, or else from the moment that it
        /// followed the choice.
        /// </summary>
        public Deadline CommitEnds { get; private set; }

        /// <summary>A player who is not the host: true once its host's start reached it.</summary>
        public bool IsTold { get; private set; }

        /// <summary>The keys of the chosen players, in a new array.</summary>
        public PlayerKey[] ChosenPlayers() => (PlayerKey[])_chosenPlayers.Clone();

        // --- The host of a matched lobby ---------------------------------------

        /// <summary>
        /// The host's verdict on a newcomer to its network while the players arrive. A newcomer whose
        /// key or marks are not known yet waits; one with another version or another match is refused;
        /// a second connection of a player already here is refused. Each other one is admitted, and
        /// its key is kept.
        /// </summary>
        /// <param name="peerId">The newcomer's peer.</param>
        /// <param name="wait">For a newcomer that waits, what is not known yet;
        /// else <see cref="MoveWait.None"/>.</param>
        public Admission JudgeArrival(int peerId, out MoveWait wait)
        {
            wait = MoveWait.None;
            if (IsChosen)
            {
                return Admission.Refuse(JoinRefusalReason.MatchAlreadyStarted);
            }

            var services = _context.Services;
            if (!services.Networks.TryGetPeerKey(_session.Lobby, peerId, out var key))
            {
                wait = MoveWait.PeerUnknown;
                return Admission.Wait;
            }

            if (!services.Lobbies.TryRead(_session.Lobby, out var lobby))
            {
                wait = MoveWait.LobbyUnread;
                return Admission.Wait;
            }

            if (!lobby.TryFindMember(key, out var member))
            {
                wait = MoveWait.NotMember;
                return Admission.Wait;
            }

            if (!member.IsConnected)
            {
                wait = MoveWait.MemberNotConnected;
                return Admission.Wait;
            }

            var marks = ArrangedMemberMarks.Read(member, _session.MatchId);
            if (marks.IsIncompatible)
            {
                return Admission.Refuse(JoinRefusalReason.ProtocolMismatch);
            }

            if (!marks.HasMarks)
            {
                wait = MoveWait.MemberUnmarked;
                return Admission.Wait;
            }

            if (IsHeldByAnotherPeer(lobby, peerId, key))
            {
                return Admission.Refuse(JoinRefusalReason.MatchInProgress);
            }

            _admitted[peerId] = key;
            return Admission.Admit;
        }

        /// <summary>
        /// True when <paramref name="peerId"/> was admitted before the choice as a player of the host's own group.
        /// </summary>
        public bool IsOwnGroupPeer(int peerId) => _admitted.TryGetValue(peerId, out var key) && _session.InGroup(key);

        /// <summary>A peer admitted before the choice left. It is no longer present.</summary>
        public void ForgetPeer(int peerId) => _admitted.Remove(peerId);

        /// <summary>
        /// The start rule: whether the members present in the lobby can start the first match now, and
        /// with whom. A member still on its way, unproven or not done with its old group is waited for,
        /// never left out to make the count pass.
        /// </summary>
        /// <param name="lobby">The view of the matched lobby.</param>
        /// <param name="chosen">For <see cref="StartReadiness.Ready"/>, the players present; else empty.</param>
        /// <param name="wait">For <see cref="StartReadiness.Waiting"/>,
        /// the first thing that is not there yet; else <see cref="MoveWait.None"/>.</param>
        /// <exception cref="ArgumentNullException"><paramref name="lobby"/> is null.</exception>
        public StartReadiness Present(LobbyView lobby, out AdmittedPlayer[] chosen, out MoveWait wait)
        {
            if (lobby is null)
            {
                throw new ArgumentNullException(nameof(lobby));
            }

            chosen = Array.Empty<AdmittedPlayer>();
            wait = MoveWait.None;
            var tuning = _context.Tuning;
            if (lobby.Owner.IsNone)
            {
                wait = MoveWait.OwnerUnknown;
                return StartReadiness.Waiting;
            }

            if (lobby.Owner != _session.Owner || !lobby.LocalPlayerIsOwner)
            {
                return StartReadiness.OwnerChanged;
            }

            var members = lobby.Members;
            if (lobby.Setup.MaxMembers != tuning.Capacity
                || members.Length > tuning.Capacity
                || HasIncompatibleMember(lobby))
            {
                return StartReadiness.Incompatible;
            }

            if (members.Length < tuning.MinMatchSize || _session.Network.Players.Count != members.Length)
            {
                wait = members.Length < tuning.MinMatchSize ? MoveWait.TooFewPlayers : MoveWait.PeersDiffer;
                return StartReadiness.Waiting;
            }

            var picked = new AdmittedPlayer[members.Length];
            for (var index = 0; index < members.Length; index++)
            {
                var member = members[index];
                var marks = ArrangedMemberMarks.Read(member, _session.MatchId);
                if (!member.IsConnected
                    || !marks.HasMarks
                    || !marks.IsStagingRetired
                    || !TryFindPeer(lobby, member.Player, out var peerId))
                {
                    wait = !member.IsConnected ? MoveWait.MemberNotConnected
                        : !marks.HasMarks ? MoveWait.MemberUnmarked
                        : !marks.IsStagingRetired ? MoveWait.MemberNotRetired
                        : MoveWait.MemberWithoutPeer;
                    return StartReadiness.Waiting;
                }

                picked[index] = new AdmittedPlayer(peerId, member.Player);
            }

            foreach (var player in _session.Group)
            {
                if (!lobby.TryFindMember(player, out _))
                {
                    wait = MoveWait.GroupNotPresent;
                    return StartReadiness.Waiting;
                }
            }

            chosen = picked;
            return StartReadiness.Ready;
        }

        /// <summary>
        /// The host fixes the players that the first match starts with. The commit's budget starts now,
        /// and the gate of the first match holds the players from here.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="chosen"/> is null.</exception>
        /// <exception cref="InvalidOperationException">The players are chosen already.</exception>
        public void Choose(AdmittedPlayer[] chosen)
        {
            if (chosen is null)
            {
                throw new ArgumentNullException(nameof(chosen));
            }

            if (IsChosen)
            {
                throw new InvalidOperationException("The first match's players are chosen once.");
            }

            CommitEnds = Deadline.After(_context.Clock, _context.Tuning.Commit);
            Cohort = new FirstMatchCohort(_session, _context, chosen, CommitEnds);
            _chosenPlayers = Cohort.Players();
            _admitted.Clear();
        }

        /// <summary>
        /// The one checked update that publishes the choice in the matched lobby:
        /// the first match starts with the chosen players.
        /// </summary>
        /// <exception cref="InvalidOperationException">The players are not chosen.</exception>
        public LobbyChange ChoiceChange()
        {
            if (!IsChosen)
            {
                throw new InvalidOperationException("Only a choice is published.");
            }

            return new LobbyChange(
                null,
                Array.Empty<LobbyProperty>(),
                ArrangedControl.Starting(_session.MatchId, 1, _chosenPlayers, _context.Tuning).Entries(),
                Array.Empty<LobbyEntry>());
        }

        /// <summary>
        /// What stands between the chosen players and the first match's start, read again after each
        /// step of the commit, or null: the lobby is gone or another player owns it; a chosen player is
        /// not here any more; or, in a matched lobby, a chosen player has not marked that it is done
        /// with its old group.
        /// </summary>
        public QuickMatchEnd? CommitProblem(LobbyView? lobby)
        {
            if (lobby is null)
            {
                return QuickMatchEnd.MatchMemberLost;
            }

            if (lobby.Owner != _session.Owner || !lobby.LocalPlayerIsOwner)
            {
                return QuickMatchEnd.MatchHostChanged;
            }

            if (Cohort is not { } cohort || !cohort.IsIntact())
            {
                return QuickMatchEnd.MatchMemberLost;
            }

            if (_session.Origin != PlayOrigin.Matchmade)
            {
                return null;
            }

            foreach (var player in _chosenPlayers)
            {
                if (!lobby.TryFindMember(player, out var member)
                    || !ArrangedMemberMarks.Read(member, _session.MatchId).IsStagingRetired)
                {
                    return QuickMatchEnd.GroupNotRetired;
                }
            }

            return null;
        }

        /// <summary>
        /// A loss that a change of the lobby proves while the commit runs, or null: a chosen player
        /// who is no longer a connected member of the lobby.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="lobby"/> is null.</exception>
        public QuickMatchEnd? KnownLoss(LobbyView lobby)
        {
            if (lobby is null)
            {
                throw new ArgumentNullException(nameof(lobby));
            }

            foreach (var player in _chosenPlayers)
            {
                if (!lobby.TryFindMember(player, out var member) || !member.IsConnected)
                {
                    return QuickMatchEnd.MatchMemberLost;
                }
            }

            return null;
        }

        // --- The host of a private match ---------------------------------------

        /// <summary>
        /// The owner commits its private start: the first match starts with exactly the four, on the
        /// peers that they held when the group froze. The commit's budget starts now.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="four"/> is null.</exception>
        /// <exception cref="InvalidOperationException">The players are chosen already.</exception>
        public void CommitPrivate(AdmittedGroup four)
        {
            if (four is null)
            {
                throw new ArgumentNullException(nameof(four));
            }

            Choose(four.Members.ToArray());
        }

        // --- A player who is not the host --------------------------------------

        /// <summary>
        /// The host's start reached this player, for the first time: the commit's budget counts from
        /// now. A later start changes nothing. True the first time.
        /// </summary>
        public bool NoteTold()
        {
            if (IsTold)
            {
                return false;
            }

            IsTold = true;
            CommitEnds = Deadline.After(_context.Clock, _context.Tuning.Commit);
            return true;
        }

        /// <summary>
        /// Reads the host's published choice: the first match of this session, which must name this
        /// player and its whole group. This player follows it only once its own admission is complete
        /// and its host is proven the lobby's owner. A match already past its first round started
        /// without this player.
        /// </summary>
        /// <param name="lobby">The view of the session's lobby.</param>
        /// <param name="chosen">For <see cref="ChoiceVerdict.Included"/>, the chosen players; else empty.</param>
        /// <param name="wait">For <see cref="ChoiceVerdict.Pending"/>,
        /// what is not there yet; else <see cref="MoveWait.None"/>.</param>
        /// <exception cref="ArgumentNullException"><paramref name="lobby"/> is null.</exception>
        public ChoiceVerdict ReadChoice(LobbyView lobby, out PlayerKey[] chosen, out MoveWait wait)
        {
            if (lobby is null)
            {
                throw new ArgumentNullException(nameof(lobby));
            }

            chosen = Array.Empty<PlayerKey>();
            wait = MoveWait.None;
            var tuning = _context.Tuning;
            ReadOnlySpan<PlayerKey> named;
            if (_session.Origin == PlayOrigin.Matchmade)
            {
                if (!ArrangedControl.TryRead(lobby.Setup, tuning, out var arranged)
                    || !string.Equals(arranged.MatchId, _session.MatchId, StringComparison.Ordinal))
                {
                    wait = MoveWait.NoChoice;
                    return ChoiceVerdict.Pending;
                }

                if (arranged.Round > 0)
                {
                    return ChoiceVerdict.Excluded;
                }

                if (arranged.Phase != SessionPhase.Starting || arranged.StartGeneration < 1)
                {
                    wait = MoveWait.NoChoice;
                    return ChoiceVerdict.Pending;
                }

                named = arranged.StartMembers;
            }
            else
            {
                if (!PrivateControl.TryRead(lobby.Setup, tuning, out var control)
                    || control.SessionId != _session.SessionId)
                {
                    wait = MoveWait.NoChoice;
                    return ChoiceVerdict.Pending;
                }

                if (control.Round > 0)
                {
                    return ChoiceVerdict.Excluded;
                }

                named = control.StartMembers;
            }

            if (!Names(named, lobby.LocalPlayer))
            {
                return ChoiceVerdict.Excluded;
            }

            foreach (var player in _session.Group)
            {
                if (!Names(named, player))
                {
                    return ChoiceVerdict.GroupExcluded;
                }
            }

            if (!_session.Network.IsAdmitted
                || lobby.Owner != _session.Owner
                || !_session.IsHostProven(_context.Services.Networks))
            {
                wait = !_session.Network.IsAdmitted ? MoveWait.NotAdmitted
                    : lobby.Owner != _session.Owner ? MoveWait.OwnerDiffers
                    : MoveWait.HostUnproven;
                return ChoiceVerdict.Pending;
            }

            chosen = named.ToArray();
            return ChoiceVerdict.Included;
        }

        /// <summary>
        /// This player follows the host's choice. When the host's start has not reached it yet, the
        /// commit's budget counts from now.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="chosen"/> is null.</exception>
        public void Follow(PlayerKey[] chosen)
        {
            _chosenPlayers = (PlayerKey[])(chosen ?? throw new ArgumentNullException(nameof(chosen))).Clone();
            if (!IsTold)
            {
                CommitEnds = Deadline.After(_context.Clock, _context.Tuning.Commit);
            }
        }

        /// <summary>The first start for a log line: no ID and no key.</summary>
        public override string ToString()
            => "first start (" + _chosenPlayers.Length.ToString(CultureInfo.InvariantCulture) + " chosen)";

        private static bool Names(ReadOnlySpan<PlayerKey> named, PlayerKey player)
        {
            if (player.IsNone)
            {
                return false;
            }

            foreach (var key in named)
            {
                if (key == player)
                {
                    return true;
                }
            }

            return false;
        }

        private bool HasIncompatibleMember(LobbyView lobby)
        {
            foreach (var member in lobby.Members)
            {
                if (ArrangedMemberMarks.Read(member, _session.MatchId).IsIncompatible)
                {
                    return true;
                }
            }

            return false;
        }

        // Another peer of the network, or another admission before the choice, holds the same player.
        private bool IsHeldByAnotherPeer(LobbyView lobby, int peerId, PlayerKey key)
        {
            foreach (var admitted in _admitted)
            {
                if (admitted.Key != peerId && admitted.Value == key)
                {
                    return true;
                }
            }

            return TryFindPeer(lobby, key, out var holder) && holder != peerId;
        }

        // The peer of the host's network whose authenticated key is the player's.
        // The host's own key is the lobby's local player.
        private bool TryFindPeer(LobbyView lobby, PlayerKey player, out int peerId)
        {
            var network = _session.Network;
            foreach (var row in network.Players)
            {
                var key = row.PeerId == network.LocalPeerId
                    ? lobby.LocalPlayer
                    : _context.Services.Networks.TryGetPeerKey(_session.Lobby, row.PeerId, out var peerKey)
                        ? peerKey
                        : PlayerKey.None;
                if (!key.IsNone && key == player)
                {
                    peerId = row.PeerId;
                    return true;
                }
            }

            peerId = 0;
            return false;
        }
    }
}
