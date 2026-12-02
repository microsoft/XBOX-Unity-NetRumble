using NetRumble.Adapters.PlayFab.Runtime;
using PF = global::PlayFab;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Matchmaking
{
    // The one matchmaking ticket of PlayerMatchmaking: its state machine, the SDK's ticket object while
    // PlayFab holds the ticket, the operation of its search, and the PlayFab adapter's copy of its match.
    // PlayerMatchmaking makes it at start-up and uses it again for each ticket. Use it on the main thread only.
    internal sealed class MatchTicket
    {
        private readonly StateMachine<MatchTicketState> _state;
        private readonly EntityId[] _members;

        // maxMatchMembers: the largest number of members whose entity IDs the PlayFab adapter keeps for a match.
        // It allocates here, at start-up, so that it makes no garbage later.
        internal MatchTicket(int maxMatchMembers)
        {
            _state = new StateMachine<MatchTicketState>(
                MatchTicketState.None,
                new StateTransition<MatchTicketState>(MatchTicketState.None, MatchTicketState.Submitting),
                new StateTransition<MatchTicketState>(MatchTicketState.Submitting, MatchTicketState.WaitingForPlayers),
                new StateTransition<MatchTicketState>(MatchTicketState.Submitting, MatchTicketState.WaitingForMatch),
                new StateTransition<MatchTicketState>(MatchTicketState.Submitting, MatchTicketState.Matched),
                new StateTransition<MatchTicketState>(MatchTicketState.Submitting, MatchTicketState.CleaningUp),
                new StateTransition<MatchTicketState>(MatchTicketState.Submitting, MatchTicketState.Ended),
                new StateTransition<MatchTicketState>(MatchTicketState.Submitting, MatchTicketState.MatchedAfterStop),
                new StateTransition<MatchTicketState>(
                    MatchTicketState.WaitingForPlayers,
                    MatchTicketState.WaitingForMatch),
                new StateTransition<MatchTicketState>(MatchTicketState.WaitingForPlayers, MatchTicketState.Matched),
                new StateTransition<MatchTicketState>(MatchTicketState.WaitingForPlayers, MatchTicketState.CleaningUp),
                new StateTransition<MatchTicketState>(MatchTicketState.WaitingForPlayers, MatchTicketState.Ended),
                new StateTransition<MatchTicketState>(
                    MatchTicketState.WaitingForPlayers,
                    MatchTicketState.MatchedAfterStop),
                new StateTransition<MatchTicketState>(
                    MatchTicketState.WaitingForMatch,
                    MatchTicketState.WaitingForPlayers),
                new StateTransition<MatchTicketState>(MatchTicketState.WaitingForMatch, MatchTicketState.Matched),
                new StateTransition<MatchTicketState>(MatchTicketState.WaitingForMatch, MatchTicketState.CleaningUp),
                new StateTransition<MatchTicketState>(MatchTicketState.WaitingForMatch, MatchTicketState.Ended),
                new StateTransition<MatchTicketState>(
                    MatchTicketState.WaitingForMatch,
                    MatchTicketState.MatchedAfterStop),
                new StateTransition<MatchTicketState>(MatchTicketState.CleaningUp, MatchTicketState.CleanupOverdue),
                new StateTransition<MatchTicketState>(MatchTicketState.CleaningUp, MatchTicketState.Ended),
                new StateTransition<MatchTicketState>(MatchTicketState.CleaningUp, MatchTicketState.MatchedAfterStop),
                new StateTransition<MatchTicketState>(MatchTicketState.CleanupOverdue, MatchTicketState.Ended),
                new StateTransition<MatchTicketState>(
                    MatchTicketState.CleanupOverdue,
                    MatchTicketState.MatchedAfterStop),
                new StateTransition<MatchTicketState>(MatchTicketState.Submitting, MatchTicketState.Suspended),
                new StateTransition<MatchTicketState>(MatchTicketState.WaitingForPlayers, MatchTicketState.Suspended),
                new StateTransition<MatchTicketState>(MatchTicketState.WaitingForMatch, MatchTicketState.Suspended),
                new StateTransition<MatchTicketState>(MatchTicketState.Matched, MatchTicketState.Suspended),
                new StateTransition<MatchTicketState>(MatchTicketState.Matched, MatchTicketState.None),
                new StateTransition<MatchTicketState>(MatchTicketState.Ended, MatchTicketState.None),
                new StateTransition<MatchTicketState>(MatchTicketState.MatchedAfterStop, MatchTicketState.None),
                new StateTransition<MatchTicketState>(MatchTicketState.Suspended, MatchTicketState.None));
            _members = new EntityId[maxMatchMembers];
        }

        internal SlotId Id { get; private set; }

        internal MatchTicketState State
        {
            [HotPath]
            get => _state.Current;
        }

        // The SDK's ticket object while PlayFab holds the ticket, or null.
        // The SDK destroys the native ticket right after its completion event, and the stop of the PlayFab
        // Multiplayer library reclaims it. After either, the PlayFab adapter never touches the object again.
        internal PFMultiplayer.MatchmakingTicket SdkTicket { get; private set; }

        // The entity of the local player in this ticket. PlayerSignIn owns it.
        internal PF.PFPlayerEntity Entity { get; private set; }

        // The operation of the search, until it ends.
        internal OperationHandle Search { get; private set; }

        // The instant when a stop that PlayFab has not answered becomes overdue.
        internal MonotonicTime CleanupDeadline { get; private set; }

        // The SDK's text of the ticket ID, once PlayFab has the ticket, or null.
        internal string TicketId { get; private set; }

        // The SDK's text of the match ID and of the arrangement string, while the ticket is Matched, or null.
        internal string MatchId { get; private set; }

        internal string ArrangementString { get; private set; }

        // The number of members that PlayFab gave for the match.
        internal int MatchMemberCount { get; private set; }

        // The number of members whose entity IDs the PlayFab adapter kept for the match.
        internal int KeptMemberCount { get; private set; }

        internal EntityId[] Members => _members;

        // True while the search runs in the game's view: its operation has not ended yet.
        internal bool IsSearching
        {
            [HotPath]
            get
            {
                MatchTicketState state = State;
                return state == MatchTicketState.Submitting
                    || state == MatchTicketState.WaitingForPlayers
                    || state == MatchTicketState.WaitingForMatch;
            }
        }

        // True when the search has ended for good, so a new ticket may replace the ticket.
        // Of these states, only Matched can still change: a suspend makes it Suspended.
        internal bool IsFinal
        {
            [HotPath]
            get
            {
                MatchTicketState state = State;
                return state == MatchTicketState.Matched
                    || state == MatchTicketState.Ended
                    || state == MatchTicketState.MatchedAfterStop
                    || state == MatchTicketState.Suspended;
            }
        }

        // True while PlayFab holds the ticket.
        internal bool HoldsSdkTicket
        {
            [HotPath]
            get => SdkTicket != null;
        }

        // The SDK took the create or the join: PlayFab now holds the ticket, and its search runs.
        [HotPath]
        internal KitResult Begin(
            SlotId id,
            PF.PFPlayerEntity entity,
            OperationHandle search,
            PFMultiplayer.MatchmakingTicket sdkTicket)
        {
            KitResult moved = _state.MoveTo(MatchTicketState.Submitting);
            if (moved.Failed)
            {
                return moved;
            }

            Id = id;
            Entity = entity;
            Search = search;
            SdkTicket = sdkTicket;
            return KitResult.Success;
        }

        [HotPath]
        internal KitResult MoveTo(MatchTicketState state) => _state.MoveTo(state);

        [HotPath]
        internal void KeepTicketId(string ticketId) => TicketId = ticketId;

        // The search stopped before PlayFab ended the ticket: the operation has ended,
        // and the PlayFab adapter waits for PlayFab's answer until the deadline.
        [HotPath]
        internal KitResult BeginCleanup(MonotonicTime deadline)
        {
            Search = default;
            CleanupDeadline = deadline;
            return _state.MoveTo(MatchTicketState.CleaningUp);
        }

        // PlayFab matched the ticket while its search ran: the PlayFab adapter keeps the match.
        // The SDK destroys its ticket object after this event.
        [HotPath]
        internal KitResult KeepMatch(in SdkMatch match)
        {
            Search = default;
            SdkTicket = null;
            MatchId = match.MatchId;
            ArrangementString = match.ArrangementString;
            MatchMemberCount = match.MemberCount;
            KeptMemberCount = match.KeptMemberCount;
            return _state.MoveTo(MatchTicketState.Matched);
        }

        // The ticket ended: PlayFab holds nothing more for it, and the PlayFab adapter keeps no
        // match that the player can join. final: Ended, MatchedAfterStop when PlayFab
        // matched the ticket after its search had stopped, or Suspended at a suspend.
        [HotPath]
        internal KitResult End(MatchTicketState final)
        {
            Search = default;
            SdkTicket = null;
            ForgetMatch();
            return _state.MoveTo(final);
        }

        // Frees the ticket's place for a new ticket. The caller frees the slot ID.
        [HotPath]
        internal KitResult Release()
        {
            KitResult moved = State == MatchTicketState.None ? KitResult.Success : _state.MoveTo(MatchTicketState.None);
            Id = default;
            Entity = null;
            Search = default;
            SdkTicket = null;
            CleanupDeadline = default;
            TicketId = null;
            ForgetMatch();
            return moved;
        }

        [HotPath]
        private void ForgetMatch()
        {
            for (int index = 0; index < _members.Length; index++)
            {
                _members[index] = default;
            }

            MatchId = null;
            ArrangementString = null;
            MatchMemberCount = 0;
            KeptMemberCount = 0;
        }
    }
}
