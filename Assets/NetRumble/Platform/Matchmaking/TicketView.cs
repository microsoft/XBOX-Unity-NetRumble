// What this device knows now about one match ticket: its search, the service's clean-up after a stop, and a late match.
// Ported from Godot NetRumble matchmaking_service.gd and matchmaking_flow.gd.
#nullable enable

using System;
using NetRumble.Platform.Networking;

namespace NetRumble.Platform.Matchmaking
{
    /// <summary>Where the search of a match ticket is.</summary>
    /// <remarks>
    /// <see cref="Matched"/> and <see cref="Stopped"/> are the two final results of a search. A final
    /// result never changes. Zero is not a state, so an unset view never reads as one.
    /// </remarks>
    public enum TicketState : byte
    {
        /// <summary>The service is making the ticket. Its ID is not known yet.</summary>
        Creating = 1,

        /// <summary>This player is joining a ticket that another member of the group made.</summary>
        Joining = 2,

        /// <summary>The ticket waits for the other members of the group to join it.</summary>
        WaitingForPlayers = 3,

        /// <summary>The whole group is in the ticket, and the service looks for a match.</summary>
        WaitingForMatch = 4,

        /// <summary>
        /// The search found a match that this player can join. The view holds the match ID and a
        /// reference to the lobby of the match. A final result.
        /// </summary>
        Matched = 5,

        /// <summary>
        /// The search ended without a match to join, and <see cref="TicketView.StopReason"/> tells
        /// why. A final result.
        /// </summary>
        Stopped = 6,
    }

    /// <summary>Why the search of a match ticket stopped.</summary>
    public enum TicketStopReason : byte
    {
        /// <summary>The search has not stopped.</summary>
        None = 0,

        /// <summary>The caller cancelled or released the ticket.</summary>
        Cancelled = 1,

        /// <summary>
        /// The search used all of its own time without a match. Only this end is a time-out of the search.
        /// </summary>
        TimedOut = 2,

        /// <summary>The queue refused a ticket that already holds a full match.</summary>
        FullTicketRefused = 3,

        /// <summary>A restart of the multiplayer services ended the ticket.</summary>
        ServicesRestarted = 4,

        /// <summary>
        /// Any other end without a match, such as a failure in the service or a service call that timed out.
        /// </summary>
        Failed = 5,

        /// <summary>
        /// A suspend of the game ended the search. The service holds nothing more for the ticket, and
        /// nobody joins anything. A view that showed <see cref="TicketState.Matched"/> before the
        /// suspend stays so, because a final result never changes, and its lobby reference then joins
        /// nothing.
        /// </summary>
        Suspended = 6,
    }

    /// <summary>The clean-up of a ticket in the matchmaking service after its search stopped.</summary>
    public enum TicketCleanup : byte
    {
        /// <summary>The search still runs, so nothing needs a clean-up yet.</summary>
        None = 0,

        /// <summary>
        /// The adapter asked the matchmaking service to cancel the ticket, and it waits for the answer.
        /// </summary>
        Running = 1,

        /// <summary>
        /// The matchmaking service has not answered within the adapter's time limit. A late answer can
        /// still come. Only that answer, or a confirmed restart of the multiplayer services, ends the
        /// clean-up.
        /// </summary>
        Overdue = 2,

        /// <summary>The matchmaking service holds nothing more for the ticket.</summary>
        Done = 3,
    }

    /// <summary>
    /// What this device knows now about one match ticket: the search, the service's clean-up after a
    /// stop, and a late match.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The view keeps three facts apart. <see cref="State"/> is the search, and its final result,
    /// <see cref="TicketState.Matched"/> or <see cref="TicketState.Stopped"/>, never changes.
    /// <see cref="Cleanup"/> is the service's own clean-up after a stop. <see cref="LateMatch"/> tells
    /// that the service matched the ticket after its search had stopped. These two facts can still
    /// change after the stop, until the ticket is settled.
    /// </para>
    /// <para>
    /// A stop is binding, so a late match is a fact and not a match. Nobody can join it, and the view
    /// names nothing of it: no match ID and no lobby. The group only learns that a match came too
    /// late, so that it can close with the right message.
    /// </para>
    /// <para>
    /// The ticket adapter makes a new view each time the ticket changes, and then raises
    /// <see cref="IMatchTickets.TicketChanged"/>. Each factory method checks that its state has the
    /// values that it needs, so a view is always whole. The IDs come from the service. Never write
    /// them to a log: <see cref="ToString"/> shows only the state and the facts.
    /// </para>
    /// </remarks>
    public readonly struct TicketView
    {
        private readonly string? _ticketId;
        private readonly string? _matchId;

        // A search that still runs.
        private TicketView(TicketState searchState, string? ticketId)
            : this()
        {
            State = searchState;
            _ticketId = ticketId;
        }

        // A search that found a match to join. The service holds nothing more for the ticket.
        private TicketView(string matchId, ArrangedLobbyReference arrangedLobby)
            : this()
        {
            State = TicketState.Matched;
            _matchId = matchId;
            ArrangedLobby = arrangedLobby;
            Cleanup = TicketCleanup.Done;
        }

        // A search that stopped, with no late match.
        private TicketView(TicketStopReason stopReason, TicketCleanup cleanup)
            : this()
        {
            State = TicketState.Stopped;
            StopReason = stopReason;
            Cleanup = cleanup;
        }

        // A search that stopped, and that the service matched after the stop. A late match comes only
        // with a finished clean-up.
        private TicketView(TicketStopReason stopReason)
            : this(stopReason, TicketCleanup.Done)
        {
            LateMatch = true;
        }

        /// <summary>Where the search is.</summary>
        public TicketState State { get; }

        /// <summary>
        /// The ticket's ID in the matchmaking service. The group's other members join the ticket with
        /// it. Empty while the service makes the ticket, and after the search ended.
        /// </summary>
        public string TicketId => _ticketId ?? string.Empty;

        /// <summary>
        /// The ID of the match that the player can join. Empty unless the state is <see cref="TicketState.Matched"/>.
        /// </summary>
        public string MatchId => _matchId ?? string.Empty;

        /// <summary>
        /// The lobby of the match, for <see cref="ILobbies.JoinArranged"/>.
        /// <see cref="ArrangedLobbyReference.None"/> unless the state is <see cref="TicketState.Matched"/>.
        /// It joins nothing after the ticket's release.
        /// </summary>
        public ArrangedLobbyReference ArrangedLobby { get; }

        /// <summary>
        /// Why the search stopped. <see cref="TicketStopReason.None"/>
        /// unless the state is <see cref="TicketState.Stopped"/>.
        /// </summary>
        public TicketStopReason StopReason { get; }

        /// <summary>
        /// The service's clean-up: <see cref="TicketCleanup.None"/> while the search runs,
        /// <see cref="TicketCleanup.Done"/> after a match, and any later value after a stop.
        /// </summary>
        public TicketCleanup Cleanup { get; }

        /// <summary>
        /// True when the matchmaking service matched the ticket after its search had stopped. Only a
        /// stopped ticket whose clean-up is done has it. Nobody can join that match.
        /// </summary>
        public bool LateMatch { get; }

        /// <summary>
        /// True when the search has its final result:
        /// <see cref="TicketState.Matched"/> or <see cref="TicketState.Stopped"/>.
        /// </summary>
        public bool HasResult => State == TicketState.Matched || State == TicketState.Stopped;

        /// <summary>A ticket that the service is making.</summary>
        public static TicketView Creating() => new TicketView(TicketState.Creating, null);

        /// <summary>A ticket that this player is joining.</summary>
        /// <exception cref="ArgumentException">The ticket ID is empty.</exception>
        public static TicketView Joining(string ticketId)
            => new TicketView(TicketState.Joining, RequireText(ticketId, nameof(ticketId)));

        /// <summary>A ticket that waits for the other members of the group.</summary>
        /// <exception cref="ArgumentException">The ticket ID is empty.</exception>
        public static TicketView WaitingForPlayers(string ticketId)
            => new TicketView(TicketState.WaitingForPlayers, RequireText(ticketId, nameof(ticketId)));

        /// <summary>A ticket whose whole group is in, while the service looks for a match.</summary>
        /// <exception cref="ArgumentException">The ticket ID is empty.</exception>
        public static TicketView WaitingForMatch(string ticketId)
            => new TicketView(TicketState.WaitingForMatch, RequireText(ticketId, nameof(ticketId)));

        /// <summary>A ticket whose search found a match that this player can join.</summary>
        /// <exception cref="ArgumentException">The match ID is empty,
        /// or the reference is <see cref="ArrangedLobbyReference.None"/>.</exception>
        public static TicketView Matched(string matchId, ArrangedLobbyReference arrangedLobby)
        {
            if (arrangedLobby.IsNone)
            {
                throw new ArgumentException("A match to join names its lobby.", nameof(arrangedLobby));
            }

            return new TicketView(RequireText(matchId, nameof(matchId)), arrangedLobby);
        }

        /// <summary>A ticket whose search stopped, with no late match.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The reason or the clean-up does not fit a stop.</exception>
        public static TicketView Stopped(TicketStopReason reason, TicketCleanup cleanup)
        {
            if (cleanup < TicketCleanup.Running || cleanup > TicketCleanup.Done)
            {
                throw new ArgumentOutOfRangeException(nameof(cleanup), "A stopped ticket has a clean-up.");
            }

            return new TicketView(RequireStopReason(reason), cleanup);
        }

        /// <summary>
        /// A ticket whose search stopped, and that the service matched after the stop. Its clean-up is
        /// done, and the view names nothing of the match.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">The reason does not fit a stop.</exception>
        public static TicketView StoppedWithLateMatch(TicketStopReason reason)
            => new TicketView(RequireStopReason(reason));

        /// <summary>The view for a log line: the state and the facts, without an ID.</summary>
        public override string ToString()
        {
            if (State != TicketState.Stopped)
            {
                return State.ToString();
            }

            var text = "Stopped (" + StopReason + ", clean-up " + Cleanup;
            return LateMatch ? text + ", late match)" : text + ")";
        }

        private static string RequireText(string text, string parameterName)
        {
            if (string.IsNullOrEmpty(text))
            {
                throw new ArgumentException("The matchmaking service gives this value for this state.", parameterName);
            }

            return text;
        }

        private static TicketStopReason RequireStopReason(TicketStopReason reason)
        {
            if (reason < TicketStopReason.Cancelled || reason > TicketStopReason.Suspended)
            {
                throw new ArgumentOutOfRangeException(nameof(reason), "A stopped ticket names why it stopped.");
            }

            return reason;
        }
    }
}
