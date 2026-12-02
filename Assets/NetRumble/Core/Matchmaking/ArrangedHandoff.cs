// The move of one player into the match its group's search found: lobby join, group wait, network swap, done mark.
// Ported from Godot NetRumble matchmaking_flow.gd and party_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core.Net;
using NetRumble.Core.Tuning;
using NetRumble.Platform;
using NetRumble.Platform.Matchmaking;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    /// <summary>What the match's lobby says about this player's own group, before the networks swap.</summary>
    /// <remarks>Zero is not a verdict, so an unset value never reads as one.</remarks>
    internal enum PremadeVerdict : byte
    {
        /// <summary>A player or a mark has not arrived yet. The budget of the move bounds the wait.</summary>
        Waiting = 1,

        /// <summary>
        /// Each player of this group and the lobby's owner are in the lobby, connected, with this
        /// match's marks, and each player of this group is ready for the swap.
        /// </summary>
        Ready,

        /// <summary>The match's lobby cannot be read any more.</summary>
        LobbyGone,

        /// <summary>Another player owns the match's lobby now.</summary>
        OwnerChanged,

        /// <summary>The lobby's owner was connected, and it is gone or disconnected now.</summary>
        OwnerLost,

        /// <summary>
        /// A player of the lobby has another protocol version or another match, or the lobby has the wrong size.
        /// </summary>
        Incompatible,

        /// <summary>A player of this group was connected, and it is gone or disconnected now.</summary>
        MemberLost,

        /// <summary>The owner's control says that the match started without this player.</summary>
        Late,
    }

    /// <summary>
    /// The move of one player into the match that its group's search found: the join of the
    /// match's lobby, the wait for its own group, the swap of networks and the mark that the player
    /// is done with its old group.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each player of the group moves on its own. It joins the match's lobby through its matched
    /// ticket, posts its marks and the mark that it is ready for the swap, and then waits only for
    /// its own group: each player of it in the lobby, connected, with this match's marks and ready
    /// for the swap, and the lobby's owner there too. It never waits for a count or for another
    /// group. Only then does it leave the old group's network, so no owner closes that network under
    /// a player who is not ready for its loss.
    /// </para>
    /// <para>
    /// The owner of the match's lobby makes the match's network and publishes it, with the round's
    /// control, in a lobby that stays open, so players of the match who are still on their way can
    /// come in. Each other player joins that network and waits for the host to admit it. Then each
    /// player marks that it is done with its old group. It keeps its old group lobby, unread, until
    /// the Quick Match ends and the shared cleanup leaves it: the move leaves no lobby, because a
    /// lobby's leave can stall every lobby notification of the player on an XBOX console.
    /// </para>
    /// <para>
    /// The move keeps the facts and answers questions about them. It changes no phase and calls no
    /// service: the state machine of the Quick Match does both. Never write the match ID to a log.
    /// </para>
    /// </remarks>
    internal sealed class ArrangedHandoff
    {
        private readonly PlayerKey[] _premade;

        // The players of this group, and the lobby's owner, that the move saw connected in the match's lobby.
        // A player who was seen and then is gone was lost; one who was never seen is still on its way.
        private readonly HashSet<PlayerKey> _seenConnected = new HashSet<PlayerKey>();

        private ArrangedHandoff(
            string matchId,
            ArrangedLobbyReference reference,
            TicketHandle ticket,
            PlayerKey[] premade)
        {
            MatchId = matchId;
            Reference = reference;
            Ticket = ticket;
            _premade = premade;
        }

        /// <summary>The ID of the match. Never write it to a log.</summary>
        public string MatchId { get; }

        /// <summary>The match's lobby, as the matched ticket names it. The join uses it.</summary>
        public ArrangedLobbyReference Reference { get; }

        /// <summary>The matched ticket. Its reference joins only while the ticket is held.</summary>
        public TicketHandle Ticket { get; }

        /// <summary>The players of this player's own group, this player among them.</summary>
        public IReadOnlyList<PlayerKey> Premade => _premade;

        /// <summary>The match's lobby, once a join gave it; else <see cref="LobbyHandle.None"/>.</summary>
        public LobbyHandle Lobby { get; private set; }

        /// <summary>The end of the move's budget, taken once at the confirmed join.</summary>
        public Deadline HandoffEnds { get; private set; }

        /// <summary>
        /// The first owner that the match's lobby showed, or <see cref="PlayerKey.None"/> before that.
        /// </summary>
        public PlayerKey Owner { get; private set; }

        /// <summary>True when this player is that owner: it makes and publishes the match's network.</summary>
        public bool IsArrangedOwner { get; private set; }

        /// <summary>The move of this player, from the matched ticket's view and the players of its own group.</summary>
        /// <exception cref="ArgumentException">
        /// The match ID is empty, the reference is <see cref="ArrangedLobbyReference.None"/>, the
        /// ticket is <see cref="TicketHandle.None"/>, or the group is empty or names nobody.
        /// </exception>
        /// <exception cref="ArgumentNullException"><paramref name="premade"/> is null.</exception>
        public static ArrangedHandoff Begin(
            string matchId,
            ArrangedLobbyReference reference,
            TicketHandle ticket,
            IReadOnlyList<PlayerKey> premade)
        {
            if (reference.IsNone)
            {
                throw new ArgumentException("A move into a match names the match's lobby.", nameof(reference));
            }

            if (ticket.IsNone)
            {
                throw new ArgumentException("A move into a match holds its matched ticket.", nameof(ticket));
            }

            if (premade is null)
            {
                throw new ArgumentNullException(nameof(premade));
            }

            var players = new PlayerKey[premade.Count];
            for (var index = 0; index < players.Length; index++)
            {
                if (premade[index].IsNone)
                {
                    throw new ArgumentException("Each player of the group is a player.", nameof(premade));
                }

                players[index] = premade[index];
            }

            if (players.Length == 0)
            {
                throw new ArgumentException("A group has a player.", nameof(premade));
            }

            return new ArrangedHandoff(LobbyControls.RequireMatchId(matchId), reference, ticket, players);
        }

        /// <summary>
        /// The join gave the match's lobby. The move holds it from here, also when the step ends now.
        /// </summary>
        public void NoteLobby(LobbyHandle lobby) => Lobby = lobby;

        /// <summary>
        /// The join is confirmed, and the move's budget starts: it ends at <paramref name="handoffEnds"/>.
        /// </summary>
        public void BeginHandoff(Deadline handoffEnds) => HandoffEnds = handoffEnds;

        /// <summary>
        /// Takes in one view of the match's lobby: the first owner that it shows is kept, and each
        /// player of this group, and the owner, that it shows connected counts as seen.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="lobby"/> is null.</exception>
        public void Observe(LobbyView lobby)
        {
            if (lobby is null)
            {
                throw new ArgumentNullException(nameof(lobby));
            }

            if (Owner.IsNone && !lobby.Owner.IsNone)
            {
                Owner = lobby.Owner;
                IsArrangedOwner = lobby.Owner == lobby.LocalPlayer;
            }

            foreach (var member in lobby.Members)
            {
                if (member.IsConnected && (member.Player == Owner || IsPremade(member.Player)))
                {
                    _seenConnected.Add(member.Player);
                }
            }
        }

        /// <summary>
        /// What the match's lobby says about this player's own group now, and why the move still waits.
        /// Take the view in with <see cref="Observe"/> first. A null lobby is a lobby that cannot be read.
        /// </summary>
        /// <param name="lobby">The view of the match's lobby, or null.</param>
        /// <param name="tuning">The sizes of Quick Match.</param>
        /// <param name="wait">For <see cref="PremadeVerdict.Waiting"/>,
        /// the first thing that is not there yet; else <see cref="MoveWait.None"/>.</param>
        /// <exception cref="ArgumentNullException"><paramref name="tuning"/> is null.</exception>
        public PremadeVerdict Judge(LobbyView? lobby, MatchmakingTuning tuning, out MoveWait wait)
        {
            wait = MoveWait.None;
            if (tuning is null)
            {
                throw new ArgumentNullException(nameof(tuning));
            }

            if (lobby is null)
            {
                return PremadeVerdict.LobbyGone;
            }

            if (!lobby.Owner.IsNone && !Owner.IsNone && lobby.Owner != Owner)
            {
                return PremadeVerdict.OwnerChanged;
            }

            if (lobby.Setup.MaxMembers != tuning.Capacity)
            {
                return PremadeVerdict.Incompatible;
            }

            if (StartsWithoutLocalPlayer(lobby, tuning))
            {
                return PremadeVerdict.Late;
            }

            if (lobby.Members.Length > tuning.Capacity || HasIncompatibleMember(lobby))
            {
                return PremadeVerdict.Incompatible;
            }

            var waitsFor = lobby.Owner.IsNone || Owner.IsNone ? MoveWait.OwnerUnknown : MoveWait.None;
            if (!Owner.IsNone)
            {
                switch (Presence(lobby, Owner, needsHandoffMark: false))
                {
                    case MemberPresence.Lost:
                        return PremadeVerdict.OwnerLost;
                    case MemberPresence.OnItsWay when waitsFor == MoveWait.None:
                        waitsFor = MoveWait.OwnerOnItsWay;
                        break;
                }
            }

            foreach (var player in _premade)
            {
                switch (Presence(lobby, player, needsHandoffMark: true))
                {
                    case MemberPresence.Lost:
                        return PremadeVerdict.MemberLost;
                    case MemberPresence.OnItsWay when waitsFor == MoveWait.None:
                        waitsFor = MoveWait.GroupOnItsWay;
                        break;
                }
            }

            wait = waitsFor;
            return waitsFor != MoveWait.None ? PremadeVerdict.Waiting : PremadeVerdict.Ready;
        }

        /// <summary>
        /// The one checked update of this player's own marks, right after its join: the protocol
        /// version, the match ID, the Quick Match origin, and the mark that it is ready for the swap.
        /// </summary>
        public LobbyChange HandoffMarks()
        {
            var marks = new List<LobbyEntry>(LobbyControls.ArrangedMemberProperties(MatchId))
            {
                LobbyControls.HandoffReadyMark(MatchId),
            };
            return new LobbyChange(null, Array.Empty<LobbyProperty>(), Array.Empty<LobbyEntry>(), marks);
        }

        /// <summary>
        /// What the owner of the match's lobby publishes with the network's descriptor, in one
        /// checked update: the kind of a matched lobby, and the round's control while the players
        /// arrive, with its phase.
        /// </summary>
        public LobbyChange Publication() => new LobbyChange(
            null,
            new[] { LobbySearch.KindProperty(MatchmakingLobbyKind.Arranged) },
            ArrangedControl.Bootstrap(MatchId).Entries(),
            Array.Empty<LobbyEntry>());

        /// <summary>
        /// The one checked update of this player's mark that it is done with its old group:
        /// it left the old group's network, and it keeps its old group lobby, unread,
        /// until the Quick Match ends. Post it once this player's place in the match is sure.
        /// </summary>
        public LobbyChange RetirementMark()
            => new LobbyChange(
                null,
                Array.Empty<LobbyProperty>(),
                Array.Empty<LobbyEntry>(),
                new[] { LobbyControls.StagingRetiredMark(MatchId) });

        /// <summary>How a verdict that is neither waiting nor ready ends the Quick Match.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The verdict is
        /// <see cref="PremadeVerdict.Waiting"/> or <see cref="PremadeVerdict.Ready"/>.</exception>
        public static QuickMatchEnd EndOf(PremadeVerdict verdict) => verdict switch
        {
            PremadeVerdict.LobbyGone => QuickMatchEnd.ArrangedChanged,
            PremadeVerdict.OwnerChanged => QuickMatchEnd.MatchHostChanged,
            PremadeVerdict.OwnerLost => QuickMatchEnd.MatchHostLeftBeforeStart,
            PremadeVerdict.Incompatible => QuickMatchEnd.MatchIncompatible,
            PremadeVerdict.MemberLost => QuickMatchEnd.MatchMemberLost,
            PremadeVerdict.Late => QuickMatchEnd.MatchAlreadyStarted,
            _ => throw new ArgumentOutOfRangeException(
                nameof(verdict),
                verdict,
                "Only a final verdict ends the Quick Match."),
        };

        /// <summary>
        /// True when a player of this player's own group that the move saw connected in the match's
        /// lobby is gone or disconnected now. Until the first match starts, that ends the Quick Match.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="lobby"/> is null.</exception>
        public bool IsGroupMemberLost(LobbyView lobby)
        {
            if (lobby is null)
            {
                throw new ArgumentNullException(nameof(lobby));
            }

            foreach (var player in _premade)
            {
                if (_seenConnected.Contains(player)
                    && (!lobby.TryFindMember(player, out var member) || !member.IsConnected))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The move for a log line: no match ID and no key.</summary>
        public override string ToString() => "arranged handoff (" + (IsArrangedOwner ? "owner" : "guest") + ")";

        private bool IsPremade(PlayerKey player)
        {
            foreach (var key in _premade)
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
                if (ArrangedMemberMarks.Read(member, MatchId).IsIncompatible)
                {
                    return true;
                }
            }

            return false;
        }

        // The owner's control of this match says that its first match starts without this player,
        // or that the match is past its first round: this player arrived after the cutoff.
        private bool StartsWithoutLocalPlayer(LobbyView lobby, MatchmakingTuning tuning)
        {
            if (!ArrangedControl.TryRead(lobby.Setup, tuning, out var control)
                || !string.Equals(control.MatchId, MatchId, StringComparison.Ordinal))
            {
                return false;
            }

            if (control.Round > 0)
            {
                return true;
            }

            if (control.Phase != SessionPhase.Starting)
            {
                return false;
            }

            foreach (var chosen in control.StartMembers)
            {
                if (chosen == lobby.LocalPlayer)
                {
                    return false;
                }
            }

            return true;
        }

        // Where one player stands in the match's lobby: lost when it was seen connected and is not now;
        // on its way while it was never seen, or while a mark that it must post is missing; else there.
        private MemberPresence Presence(LobbyView lobby, PlayerKey player, bool needsHandoffMark)
        {
            if (!lobby.TryFindMember(player, out var member) || !member.IsConnected)
            {
                return _seenConnected.Contains(player) ? MemberPresence.Lost : MemberPresence.OnItsWay;
            }

            var marks = ArrangedMemberMarks.Read(member, MatchId);
            return !marks.HasMarks || (needsHandoffMark && !marks.IsHandoffReady)
                ? MemberPresence.OnItsWay
                : MemberPresence.There;
        }

        private enum MemberPresence : byte
        {
            There = 1,
            OnItsWay,
            Lost,
        }
    }
}
