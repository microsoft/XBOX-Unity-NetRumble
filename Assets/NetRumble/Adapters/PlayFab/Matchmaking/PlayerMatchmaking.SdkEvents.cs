// The matchmaking events of the PlayFab Multiplayer library: ticket status, ticket end and library stop.

using NetRumble.Adapters.PlayFab.Multiplayer;
using NetRumble.Adapters.PlayFab.Runtime;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Matchmaking
{
    public sealed partial class PlayerMatchmaking
    {
        // The status of the ticket changed in PlayFab. The PlayFab adapter follows the waiting states, and it reads the
        // ticket ID once, when PlayFab has it. A stopped search keeps its state until PlayFab ends the ticket.
        [HotPath]
        private void OnTicketStatusChanged(PFMultiplayer.MatchmakingTicket sdkTicket)
        {
            if (!_ticket.IsSearching || !ReferenceEquals(_ticket.SdkTicket, sdkTicket) || !BelongsToSignedInPlayer()
                || MatchmakingCalls.ReadStatus(sdkTicket, out PFMultiplayer.MatchmakingTicketStatus status).Failed)
            {
                return;
            }

            MatchTicketState next = ToWaitingState(status);
            if (next == MatchTicketState.None)
            {
                return;
            }

            if (next != _ticket.State)
            {
                MoveTicket(next);
            }

            if (_ticket.TicketId == null)
            {
                KeepTicketId(sdkTicket);
            }
        }

        [HotPath]
        private void KeepTicketId(PFMultiplayer.MatchmakingTicket sdkTicket)
        {
            if (MatchmakingCalls.ReadTicketId(sdkTicket, out string ticketId).Failed || string.IsNullOrEmpty(ticketId))
            {
                return;
            }

            if (CheckId(ticketId).Failed)
            {
                _log.Write(LogLevel.Warning, BadTicketIdMessage);
                return;
            }

            _ticket.KeepTicketId(ticketId);
        }

        // PlayFab ended the ticket: matched, canceled or failed. The SDK destroys its ticket object right
        // after this event, so the PlayFab adapter reads the match here, and it never touches the ticket object again.
        [HotPath]
        private void OnTicketCompleted(PFMultiplayer.MatchmakingTicket sdkTicket, int result)
        {
            if (!_ticket.HoldsSdkTicket || !ReferenceEquals(_ticket.SdkTicket, sdkTicket))
            {
                return;
            }

            // A result for a player who signed out, or signed in again, never reaches the game:
            // the search ends as at a sign-out. The check of the pump stops the library first,
            // so this guards only against a sign-out that the pump has not seen.
            if (!BelongsToSignedInPlayer())
            {
                CompleteWithoutMatch(KitResult.Failure(KitErrorCode.Canceled));
                return;
            }

            KitResult read = MatchmakingCalls.ReadStatus(sdkTicket, out PFMultiplayer.MatchmakingTicketStatus status);
            if (read.Succeeded && status == PFMultiplayer.MatchmakingTicketStatus.Matched)
            {
                CompleteMatched(sdkTicket);
                return;
            }

            // A ticket that PlayFab canceled by itself, for example because
            // the player started a ticket elsewhere, ends as canceled.
            KitResult failure = read.Succeeded && status == PFMultiplayer.MatchmakingTicketStatus.Canceled
                ? KitResult.Failure(KitErrorCode.Canceled)
                : MatchmakingCalls.SdkFailure(result < 0 ? result : read.HResult);
            CompleteWithoutMatch(failure);
        }

        // The first end of the search wins. A match that comes after a stop
        // is not a match to join: the ticket ends with MatchedAfterStop.
        [HotPath]
        private void CompleteMatched(PFMultiplayer.MatchmakingTicket sdkTicket)
        {
            if (!_ticket.IsSearching)
            {
                EndAfterLateMatch();
                return;
            }

            KitResult read = MatchmakingCalls.ReadMatch(sdkTicket, _ticket.Members, out SdkMatch match);
            if (read.Succeeded && string.IsNullOrEmpty(match.ArrangementString))
            {
                read = MatchmakingCalls.SdkFailure(0);
            }

            if (_operations.Complete(_ticket.Search, read).Failed)
            {
                EndAfterLateMatch();
                return;
            }

            if (read.Failed)
            {
                _log.Write(LogLevel.Warning, UnreadableMatchMessage, in read);
                EndTicket(MatchTicketState.Ended);
                return;
            }

            if (CheckId(match.MatchId).Failed)
            {
                match = new SdkMatch(null, match.ArrangementString, match.MemberCount, match.KeptMemberCount);
            }

            if (_ticket.KeepMatch(in match).Failed)
            {
                _log.Write(LogLevel.Error, StateChangeRefusedMessage, (long)MatchTicketState.Matched);
            }
        }

        [HotPath]
        private void EndAfterLateMatch()
        {
            EndTicket(MatchTicketState.MatchedAfterStop);
            _log.Write(LogLevel.Info, LateMatchMessage);
        }

        // PlayFab ended the ticket without a match. failure: the final result of a search that still runs.
        [HotPath]
        private void CompleteWithoutMatch(KitResult failure)
        {
            if (_ticket.IsSearching
                && _operations.Complete(_ticket.Search, failure).Succeeded
                && failure.Code != KitErrorCode.Canceled)
            {
                _log.Write(LogLevel.Warning, TicketFailedMessage, in failure);
            }

            EndTicket(MatchTicketState.Ended);
        }

        // The PlayFab Multiplayer library stopped: a sign-out, a failure of the SDK,
        // a restart, a suspend or the shutdown. The stop reclaimed the ticket at once,
        // so PlayFab holds nothing more for it. At a suspend, the matchmaking's own suspend
        // step has ended the ticket already, so nothing is left here, and no ticket ends twice.
        [HotPath]
        private void OnLibraryStopped(KitResult runningEnd)
        {
            if (!_ticket.HoldsSdkTicket)
            {
                return;
            }

            if (_ticket.IsSearching)
            {
                _ = _operations.Complete(_ticket.Search, runningEnd);
            }

            EndTicket(MatchTicketState.Ended);
        }

        // Gives each matchmaking state change of the PlayFab Multiplayer library to the matchmaking, during its pump.
        private sealed class SdkEvents : IMatchmakingStateChangeSink
        {
            private readonly PlayerMatchmaking _owner;

            internal SdkEvents(PlayerMatchmaking owner)
            {
                _owner = owner;
            }

            public bool HoldsTickets
            {
                [HotPath]
                get => _owner._ticket.HoldsSdkTicket;
            }

            [HotPath]
            public void OnTicketStatusChanged(
                PFMultiplayer.MatchmakingTicket ticket) => _owner.OnTicketStatusChanged(ticket);

            [HotPath]
            public void OnTicketCompleted(
                PFMultiplayer.MatchmakingTicket ticket,
                int result) => _owner.OnTicketCompleted(ticket, result);

            [HotPath]
            public void OnLibraryStopped(KitResult runningEnd) => _owner.OnLibraryStopped(runningEnd);
        }
    }
}
