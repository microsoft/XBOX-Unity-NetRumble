// The life of a ticket: its checks, its start, its moves between states and its end.

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using PF = global::PlayFab;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Matchmaking
{
    public sealed partial class PlayerMatchmaking
    {
        // A ticket ID comes from another player, so it is checked before the PlayFab adapter uses it.
        // A match ID from PlayFab passes the same check.
        [HotPath]
        private static KitResult CheckId(string id)
        {
            if (id == null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (id.Length == 0)
            {
                return KitResult.Failure(KitErrorCode.InvalidText);
            }

            if (id.Length > MaxIdLength)
            {
                return KitResult.Failure(KitErrorCode.TextTooLong);
            }

            for (int index = 0; index < id.Length; index++)
            {
                char character = id[index];
                if (character < ' ' || character > '~')
                {
                    return KitResult.Failure(KitErrorCode.InvalidText);
                }
            }

            return KitResult.Success;
        }

        [HotPath]
        private static MatchTicketState ToWaitingState(PFMultiplayer.MatchmakingTicketStatus status)
        {
            switch (status)
            {
                case PFMultiplayer.MatchmakingTicketStatus.WaitingForPlayers:
                    return MatchTicketState.WaitingForPlayers;
                case PFMultiplayer.MatchmakingTicketStatus.WaitingForMatch:
                    return MatchTicketState.WaitingForMatch;
                default:
                    // Creating and joining stay Submitting. The ticket's completion brings the end of the search.
                    return MatchTicketState.None;
            }
        }

        // A new ticket needs valid options and a free place: no ticket, or a ticket whose state is final.
        [HotPath]
        private KitResult CheckNewTicket(MatchTicketOptions options)
        {
            if (_state != ServiceState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (options == null || !options.HasValidQueueName() || !options.HasValidTimeout())
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (_ticketIds.Count > 0 && !_ticket.IsFinal)
            {
                return KitResult.Failure(
                    KitErrorCode.InvalidState,
                    0,
                    retryMayHelp: _ticket.State != MatchTicketState.CleanupOverdue);
            }

            return KitResult.Success;
        }

        // The deadline of a search is the time limit of its ticket. The limit is a whole number of seconds,
        // so FromTicks gives it exactly, without the floating-point checks of FromSeconds.
        [HotPath]
        private MonotonicTime SearchDeadline(MatchTicketOptions options) => _clock.Now
            + TimeSpan.FromTicks(options.TimeoutSeconds * TimeSpan.TicksPerSecond);

        // The ticket begins when the SDK took the create or the join. Otherwise the command fails,
        // the game gets no handle, and an earlier final ticket keeps its place.
        [HotPath]
        private KitResult BeginTicket(
            KitResult called,
            PFMultiplayer.MatchmakingTicket started,
            PF.PFPlayerEntity entity,
            ref OperationHandle operation,
            out MatchTicketHandle ticket)
        {
            ticket = default;
            if (called.Succeeded && started == null)
            {
                called = _library.LastFailure();
            }

            if (called.Succeeded)
            {
                called = TrackTicket(started, entity, operation);
            }

            if (called.Failed)
            {
                _log.Write(LogLevel.Warning, StartFailedMessage, in called);
                EndFailedCommand(ref operation, called);
                return called;
            }

            ticket = new MatchTicketHandle(this, _ticket.Id);
            return KitResult.Success;
        }

        // Gives the new ticket the place of the one ticket. A final ticket gives its place up here,
        // so its handle no longer matches. When the PlayFab adapter cannot follow the new ticket,
        // it cancels it at once, so that no match comes for a player who never joins it.
        [HotPath]
        private KitResult TrackTicket(
            PFMultiplayer.MatchmakingTicket started,
            PF.PFPlayerEntity entity,
            OperationHandle search)
        {
            if (_ticketIds.Count > 0)
            {
                FreeTicket();
            }

            KitResult tracked = _ticketIds.Acquire(out SlotId id);
            if (tracked.Succeeded)
            {
                tracked = _ticket.Begin(id, entity, search, started);
                if (tracked.Failed)
                {
                    _log.Write(LogLevel.Error, StateChangeRefusedMessage, (long)MatchTicketState.Submitting);
                    _ = _ticketIds.Release(id);
                }
            }

            if (tracked.Failed)
            {
                _ = MatchmakingCalls.Cancel(started);
            }

            return tracked;
        }

        // A command that fails after its operation started gives the game no handle, so the operation ends here.
        [HotPath]
        private void EndFailedCommand(ref OperationHandle operation, KitResult failure)
        {
            _ = _operations.Complete(operation, failure);
            _ = operation.Release();
            operation = default;
        }

        [HotPath]
        private void FreeTicket()
        {
            SlotId id = _ticket.Id;
            KitResult released = _ticket.Release();
            KitResult freed = _ticketIds.Release(id);
            if (released.Failed || freed.Failed)
            {
                _log.Write(LogLevel.Error, SlotNotFreedMessage);
            }
        }

        [HotPath]
        private bool IsCurrent(MatchTicketHandle ticket) => ReferenceEquals(ticket.Owner, this)
            && _ticketIds.IsLive(ticket.Slot);

        // A player who signed out, or signed in again, is another player for PlayFab.
        // So the ticket and its results belong only to the entity that made the ticket.
        [HotPath]
        private bool BelongsToSignedInPlayer() => ReferenceEquals(_signIn.Entity, _ticket.Entity);

        [HotPath]
        private KitResult CheckMatched(MatchTicketHandle ticket)
        {
            if (!IsCurrent(ticket))
            {
                return KitResult.Failure(KitErrorCode.InvalidHandle);
            }

            if (_ticket.State == MatchTicketState.Matched)
            {
                return KitResult.Success;
            }

            return KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: _ticket.IsSearching);
        }

        [HotPath]
        private void MoveTicket(MatchTicketState next)
        {
            if (_ticket.MoveTo(next).Failed)
            {
                _log.Write(LogLevel.Error, StateChangeRefusedMessage, (long)next);
            }
        }

        [HotPath]
        private void EndTicket(MatchTicketState final)
        {
            if (_ticket.End(final).Failed)
            {
                _log.Write(LogLevel.Error, StateChangeRefusedMessage, (long)final);
            }
        }

        // The binding stop: the game canceled the search, or its deadline passed. OperationTable.IsRunning sees that
        // end also after the game released the handle. The pump calls it before the SDK's events, so a stop of the
        // game always comes before PlayFab's report in the same pump, and a late match can never reach the game.
        [HotPath]
        private void StopEndedSearch(MonotonicTime now)
        {
            if (!_ticket.IsSearching || _operations.IsRunning(_ticket.Search))
            {
                return;
            }

            StopTicket(now);
        }

        // Asks PlayFab to cancel the ticket of a stopped search, and starts the time limit of the clean-up.
        // PlayFab answers with the ticket's completion: canceled, or matched when the match came first.
        // A cancel that fails at once changes nothing for the game:
        // PlayFab still ends the ticket, and the time limit covers an answer that never comes.
        [HotPath]
        private void StopTicket(MonotonicTime now)
        {
            if (_ticket.BeginCleanup(now + _settings.CleanupTimeLimit).Failed)
            {
                _log.Write(LogLevel.Error, StateChangeRefusedMessage, (long)MatchTicketState.CleaningUp);
            }

            _library.ClearLastError();
            KitResult canceled = MatchmakingCalls.Cancel(_ticket.SdkTicket);
            if (canceled.Succeeded && _library.LastError < 0)
            {
                canceled = _library.LastFailure();
            }

            if (canceled.Failed)
            {
                _log.Write(LogLevel.Warning, CancelFailedMessage, in canceled);
            }
        }
    }
}
