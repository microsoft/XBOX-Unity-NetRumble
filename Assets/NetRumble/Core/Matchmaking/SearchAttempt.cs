// One search of a Quick Match group: the frozen group, the freeze acknowledgements, the ticket and its budget, its end.
// Ported from Godot NetRumble matchmaking_flow.gd and matchmaking_service.gd.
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
    /// <summary>What the end of a ticket's search means for the group.</summary>
    /// <remarks>Zero is not a kind, so an unset value never reads as one.</remarks>
    internal enum SearchEndKind : byte
    {
        /// <summary>The search found a match, and the group moves to it.</summary>
        Matched = 1,

        /// <summary>The search stopped. The group gathers again, and it shows the reason.</summary>
        Stopped = 2,

        /// <summary>The Quick Match ends, with its own end.</summary>
        EndsQuickMatch = 3,
    }

    /// <summary>
    /// What the end of a ticket's search means for the group:
    /// a match, a stop with its reason, or the end of the Quick Match.
    /// </summary>
    internal readonly struct SearchEnd
    {
        private SearchEnd(SearchEndKind kind, GroupFlowReason reason, QuickMatchEnd end)
        {
            Kind = kind;
            Reason = reason;
            End = end;
        }

        /// <summary>A match that the group moves to.</summary>
        public static SearchEnd Matched => new SearchEnd(SearchEndKind.Matched, GroupFlowReason.None, default);

        /// <summary>What the end means.</summary>
        public SearchEndKind Kind { get; }

        /// <summary>
        /// Why the search stopped, for <see cref="SearchEndKind.Stopped"/>; else <see cref="GroupFlowReason.None"/>.
        /// </summary>
        public GroupFlowReason Reason { get; }

        /// <summary>How the Quick Match ends, for <see cref="SearchEndKind.EndsQuickMatch"/>.</summary>
        public QuickMatchEnd End { get; }

        /// <summary>A stop, with its reason. The group gathers again.</summary>
        public static SearchEnd Stopped(GroupFlowReason reason)
            => new SearchEnd(SearchEndKind.Stopped, reason, default);

        /// <summary>The end of the Quick Match.</summary>
        public static SearchEnd EndsQuickMatch(QuickMatchEnd end)
            => new SearchEnd(SearchEndKind.EndsQuickMatch, GroupFlowReason.None, end);
    }

    /// <summary>
    /// One search attempt of a Quick Match group, as this player takes part in it: the attempt's
    /// number, the group that the owner froze, the acknowledgements of the freeze, and the ticket with
    /// its budget.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The owner</b> freezes the admitted group: it closes the group to newcomers, tells the
    /// members, posts the freeze in the group lobby, locks the lobby and waits for each member's
    /// acknowledgement, all on one budget. Then it makes one ticket for the frozen group and publishes
    /// the ticket's ID in the group lobby. The search has one budget from the ticket's creation, for
    /// every member of the group.
    /// </para>
    /// <para>
    /// <b>A guest</b> acknowledges the owner's freeze. It joins the owner's ticket with the time that
    /// is left of the search, which only the owner can tell it. A guest that cannot join asks the
    /// owner, once, to stop the search.
    /// </para>
    /// <para>
    /// <b>The stop</b> is binding. Once the attempt stops, nothing of it joins anything: the owner
    /// stopped it, its ticket's search ended, or a guest's own part of it ended. The first known
    /// reason of the stop stays, as the reason that the group shows.
    /// </para>
    /// <para>
    /// <b>A private start</b> of a full group freezes the group in the same way, but it has no
    /// ticket. Its attempt is kept here too: the frozen group, the acknowledgements of the
    /// preparation, the private start's one budget as <see cref="FreezeEnds"/>, the stop and the
    /// result. What only a private start has is in <see cref="PrivateStart"/>.
    /// </para>
    /// <para>
    /// The attempt keeps the facts of the search and answers questions about them. It changes no
    /// phase and calls no service: the state machine of the Quick Match does both.
    /// </para>
    /// </remarks>
    internal sealed class SearchAttempt
    {
        private readonly HashSet<int> _freezeAcks = new HashSet<int>();
        private readonly AdmittedGroup? _group;
        private readonly int _ownerPeerId;

        private SearchAttempt(int number, AdmittedGroup? group, int ownerPeerId, Deadline freezeEnds, Deadline waitEnds)
        {
            if (number < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(number), number, "An attempt number is 1 or more.");
            }

            Number = number;
            _group = group;
            _ownerPeerId = ownerPeerId;
            FreezeEnds = freezeEnds;
            WaitEnds = waitEnds;
        }

        /// <summary>The attempt number, 1 or more.</summary>
        public int Number { get; }

        /// <summary>The owner's: when the freeze must be done.</summary>
        public Deadline FreezeEnds { get; }

        /// <summary>
        /// A guest's: when it stops waiting for the owner's search, while it still has no ticket and
        /// does not know the time that is left of the search.
        /// </summary>
        public Deadline WaitEnds { get; }

        /// <summary>The ticket of this attempt, or <see cref="TicketHandle.None"/> before it exists.</summary>
        public TicketHandle Ticket { get; private set; }

        /// <summary>When the search ends, once the ticket exists.</summary>
        public Deadline SearchEnds { get; private set; }

        /// <summary>True once this player made or joined the ticket of the attempt.</summary>
        public bool HasTicket => !Ticket.IsNone;

        /// <summary>A guest's: true once it asked the owner to stop the search.</summary>
        public bool StopAsked { get; private set; }

        /// <summary>
        /// True once the attempt stops: the owner stopped it, its ticket's search ended, or a guest's own
        /// part of it ended. From then on, nothing of the attempt joins anything.
        /// </summary>
        public bool IsStopping { get; private set; }

        /// <summary>Why the attempt stopped, once that is known; else <see cref="GroupFlowReason.None"/>.</summary>
        public GroupFlowReason StopReason { get; private set; }

        /// <summary>The owner's frozen group, in the order of the players' keys.</summary>
        /// <exception cref="InvalidOperationException">A guest has no frozen group of its own.</exception>
        public IReadOnlyList<PlayerKey> GroupPlayers => OwnersGroup.Players;

        /// <summary>
        /// A guest's: the frozen group, as the owner's envelope named it when the guest joined the
        /// attempt's ticket. Empty before that join.
        /// </summary>
        public IReadOnlyList<PlayerKey> FollowedGroup { get; private set; } = Array.Empty<PlayerKey>();

        /// <summary>
        /// The frozen group of this player's attempt: the owner's own, or the one that a guest followed.
        /// </summary>
        public IReadOnlyList<PlayerKey> Premade => _group is null ? FollowedGroup : _group.Players;

        private AdmittedGroup OwnersGroup
            => _group ?? throw new InvalidOperationException("Only the owner holds the frozen group.");

        /// <summary>
        /// The owner's attempt: it freezes <paramref name="group"/> within <paramref name="freezeEnds"/>.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="group"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The attempt number is below 1.</exception>
        public static SearchAttempt Freeze(int number, AdmittedGroup group, int ownerPeerId, Deadline freezeEnds)
            => new SearchAttempt(
                number,
                group ?? throw new ArgumentNullException(nameof(group)),
                ownerPeerId,
                freezeEnds,
                default);

        /// <summary>A guest's attempt: it follows the owner's freeze of attempt <paramref name="number"/>.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The attempt number is below 1.</exception>
        public static SearchAttempt Follow(int number, Deadline waitEnds)
            => new SearchAttempt(number, null, 0, default, waitEnds);

        /// <summary>
        /// True when the service took the ticket: it waits for the group's other players, or for a
        /// match. A ticket's handle alone never means that.
        /// </summary>
        public static bool IsTaken(TicketView view)
            => view.State == TicketState.WaitingForPlayers || view.State == TicketState.WaitingForMatch;

        /// <summary>
        /// What the end of a ticket's search means for the group. Only a search that ran out of its
        /// time found no match. A cancel, a refused ticket and a failure each have a reason of their
        /// own, and a restart of the services and a suspend of the game end the Quick Match itself.
        /// </summary>
        /// <exception cref="ArgumentException">The ticket's search has not ended.</exception>
        public static SearchEnd EndOf(TicketView view)
        {
            if (view.State == TicketState.Matched)
            {
                return SearchEnd.Matched;
            }

            if (view.State != TicketState.Stopped)
            {
                throw new ArgumentException("Only a ticket whose search ended has an end.", nameof(view));
            }

            // A stop is binding, so a match that came after it closes the group. Nobody joins it.
            return view.LateMatch ? SearchEnd.EndsQuickMatch(QuickMatchEnd.MatchAbandoned) : EndOf(view.StopReason);
        }

        /// <summary>The frozen group's players other than the owner, for the owner's ticket.</summary>
        public IReadOnlyList<PlayerKey> OtherMembers()
        {
            var others = new List<PlayerKey>(OwnersGroup.Count);
            foreach (var member in OwnersGroup.Members)
            {
                if (member.PeerId != _ownerPeerId)
                {
                    others.Add(member.Player);
                }
            }

            return others;
        }

        /// <summary>True when <paramref name="peerId"/> is a player of the owner's frozen group.</summary>
        public bool IsFrozenPeer(int peerId) => _group is not null && _group.ContainsPeer(peerId);

        /// <summary>
        /// True when the frozen group is still exactly the admitted group, and each of its players is still ready.
        /// </summary>
        /// <exception cref="InvalidOperationException">A guest has no frozen group of its own.</exception>
        public bool IsIntact(ReadOnlySpan<GroupSeat> roster, LobbyView groupLobby, MatchmakingTuning tuning)
            => GroupConsent.IsIntact(OwnersGroup, roster, groupLobby, tuning);

        /// <summary>True when each player of the frozen group but the owner acknowledged the freeze.</summary>
        public bool IsFreezeAcknowledged()
            => OwnersGroup.AreOthersIn(_ownerPeerId, _freezeAcks);

        /// <summary>A player of the frozen group acknowledged the freeze. A peer outside it changes nothing.</summary>
        public void NoteFreezeAck(int peerId)
        {
            if (IsFrozenPeer(peerId))
            {
                _freezeAcks.Add(peerId);
            }
        }

        /// <summary>
        /// This player made or joined the attempt's ticket, which searches until <paramref name="searchEnds"/>.
        /// </summary>
        /// <exception cref="ArgumentException">The ticket is <see cref="TicketHandle.None"/>.</exception>
        /// <exception cref="InvalidOperationException">The attempt has its ticket already.</exception>
        public void BeginTicket(TicketHandle ticket, Deadline searchEnds)
        {
            if (ticket.IsNone)
            {
                throw new ArgumentException("A search has a ticket.", nameof(ticket));
            }

            if (HasTicket)
            {
                throw new InvalidOperationException("An attempt has one ticket.");
            }

            Ticket = ticket;
            SearchEnds = searchEnds;
        }

        /// <summary>
        /// A guest's: the owner's envelope named <paramref name="group"/> as the frozen group of the
        /// ticket that the guest joins. The first group stays.
        /// </summary>
        public void NoteFollowedGroup(ReadOnlySpan<PlayerKey> group)
        {
            if (FollowedGroup.Count == 0)
            {
                FollowedGroup = group.ToArray();
            }
        }

        /// <summary>A guest asked the owner to stop the search. It asks once for each attempt.</summary>
        public void NoteStopAsked() => StopAsked = true;

        /// <summary>
        /// The attempt stops. <paramref name="reason"/> is <see cref="GroupFlowReason.None"/> while it is
        /// not known yet, as for a guest that follows the owner's cancel. The first known reason stays.
        /// </summary>
        public void BeginStop(GroupFlowReason reason)
        {
            IsStopping = true;
            if (StopReason == GroupFlowReason.None)
            {
                StopReason = reason;
            }
        }

        /// <summary>
        /// The result of an attempt whose group gathers again:
        /// restored with the reason of its stop, or ended when the reason is not known.
        /// </summary>
        public AttemptResult RestoredResult()
            => StopReasons.IsStopReason(StopReason)
                ? AttemptResult.Restored(Number, StopReason)
                : AttemptResult.Ended(Number);

        /// <summary>
        /// The result of an attempt that ended without a restore that this player saw: the Quick Match
        /// ended during it, or a guest missed its gathering. It has the reason of its stop once that is known.
        /// </summary>
        public AttemptResult EndedResult()
            => StopReasons.IsStopReason(StopReason)
                ? AttemptResult.Ended(Number, StopReason)
                : AttemptResult.Ended(Number);

#pragma warning disable CS8524 // A value outside the enumeration is not a reason. A missing arm still shows as CS8509.
        private static SearchEnd EndOf(TicketStopReason reason) => reason switch
        {
            TicketStopReason.None => throw new ArgumentOutOfRangeException(
                nameof(reason),
                reason,
                "A stopped ticket names why it stopped."),
            TicketStopReason.Cancelled => SearchEnd.Stopped(GroupFlowReason.SearchCancelled),
            TicketStopReason.TimedOut => SearchEnd.Stopped(GroupFlowReason.NoMatch),
            TicketStopReason.FullTicketRefused => SearchEnd.Stopped(GroupFlowReason.SearchFailed),
            TicketStopReason.ServicesRestarted => SearchEnd.EndsQuickMatch(QuickMatchEnd.MultiplayerRecovered),
            TicketStopReason.Failed => SearchEnd.Stopped(GroupFlowReason.SearchFailed),
            TicketStopReason.Suspended => SearchEnd.EndsQuickMatch(QuickMatchEnd.Retired),
        };
#pragma warning restore CS8524
    }
}
