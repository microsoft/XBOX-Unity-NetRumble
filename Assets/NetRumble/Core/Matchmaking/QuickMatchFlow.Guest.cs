// A guest of a Quick Match group follows the owner's state, search and stop.
// Ported from Godot NetRumble matchmaking_flow.gd and net_manager.gd.
#nullable enable

using System;
using NetRumble.Core.Net;
using NetRumble.Platform;

namespace NetRumble.Core.Matchmaking
{
    internal sealed partial class QuickMatchFlow
    {
        private void OnPhaseReceived(int attempt, GroupFlowPhase phase, FlowPhaseDetail detail)
        {
            if (HasEnded || _follower is null || EndIfOwnerSilent() || !IsBeforeMatch(Phase))
            {
                return;
            }

            var proof = ProveOwner();
            if (proof == OwnerProof.Moved)
            {
                End(QuickMatchResult.Of(QuickMatchEnd.GroupHostChanged));
                return;
            }

            // A guest that follows a private start checks its budget before it takes the message,
            // so an answer that comes after the budget is the answer to the budget's question.
            var following = _step == FlowStep.Following ? _private : null;
            if (following is not null)
            {
                AskAtPrivateBudgetEnd(following);
            }

            // A message from a host that is not proven the owner yet is dropped.
            // A guest that follows a private start asks the owner again once it can prove the owner.
            if (proof == OwnerProof.Pending)
            {
                following?.NoteMissed(detail.RequestId == _follower.PendingRequest ? detail.RequestId : 0);
                return;
            }

            var answered =
                detail.RequestId > 0 && detail.RequestId == _follower.PendingRequest && !_follower.IsRequestOverdue;
            if (detail.RequestId > 0)
            {
                _follower.TakeStateReply(attempt, phase, detail);
            }
            else
            {
                _follower.TakeOwnerPhase(attempt, phase, detail);
            }

            if (answered)
            {
                _private?.NoteAnswered();
            }

            FollowOwner();
            if (answered && !HasEnded && IsPrivateStartOverdue())
            {
                End(QuickMatchResult.Of(QuickMatchEnd.PrivateNotStarted));
            }
        }

        // The guest reads the group lobby: whether its owner is still the host of the guest's network,
        // and the search envelope. A guest whose search found a match follows the group's owner no more.
        private void ReconcileGroupLobby()
        {
            if (EndIfOwnerSilent() || !IsBeforeMatch(Phase))
            {
                return;
            }

            if (ProveOwner() == OwnerProof.Moved)
            {
                End(QuickMatchResult.Of(QuickMatchEnd.GroupHostChanged));
                return;
            }

            if (_step == FlowStep.Following && _private is { } following)
            {
                AskAtPrivateBudgetEnd(following);
            }

            if (_context.Services.Lobbies.TryRead(_groupLobby, out var view)
                && view.Setup.TryGetProperty(LobbyControls.SearchKey, out var text)
                && SearchEnvelope.TryDecode(text, out var envelope))
            {
                _follower!.TakeEnvelope(envelope);
            }

            FollowOwner();
        }

        // Acts on what the follower learned: the acknowledgement that the guest owes,
        // and where the owner is now. An attempt of this guest that the owner has left behind ends first.
        private void FollowOwner()
        {
            var follower = _follower!;
            if (follower.AcknowledgementDue >= 0)
            {
                _network!.GroupFlow.SendAck(follower.AcknowledgementDue, follower.AcknowledgementPhase);
                follower.NoteAcknowledged();
            }

            _attempt = follower.Attempt;
            if (_search is { } running && running.Number != follower.Attempt)
            {
                CloseFollowedAttempt(running, follower);
                if (HasEnded)
                {
                    return;
                }
            }

            switch (follower.Stage)
            {
                case OwnerStage.Frozen when follower.IsPrivateStart:
                    FollowOwnersPrivate(follower);
                    return;
                case OwnerStage.Frozen:
                case OwnerStage.Searching:
                    FollowOwnersSearch(follower);
                    return;
                case OwnerStage.Cancelling:
                    FollowOwnersCancel();
                    return;
                case OwnerStage.Restoring:
                    FollowOwnersRestore(follower);
                    return;
            }

            if (_search is { } restored)
            {
                FinishFollowedRestore(restored, follower);
                return;
            }

            if (follower.IsSynced && _step != FlowStep.Synced)
            {
                MoveTo(GroupFlowPhase.Gathering, FlowStep.Synced);
                return;
            }

            PublishView();
        }

        private void RequestOwnerState()
        {
            var follower = _follower!;
            follower.OpenRequest(_context.Tuning.StateRequest);
            _network!.GroupFlow.RequestState(follower.PendingRequest, follower.Attempt);
        }

        // The owner froze the group, or it searches. A new attempt of the owner starts this guest's attempt,
        // which waits for the owner's search at most the owner's two budgets:
        // the freeze and the search. In the search, the guest joins the owner's ticket.
        // A guest whose own part of the attempt is over waits for the owner's stop instead.
        private void FollowOwnersSearch(OwnerStateFollower follower)
        {
            var search = _search ??= SearchAttempt.Follow(
                follower.Attempt,
                Deadline.After(_context.Clock, _context.Tuning.Freeze + _context.Tuning.Search));
            if (search.IsStopping)
            {
                return;
            }

            if (follower.Stage == OwnerStage.Frozen)
            {
                if (_step != FlowStep.Frozen)
                {
                    MoveTo(GroupFlowPhase.Freezing, FlowStep.Frozen);
                }

                return;
            }

            if (!search.HasTicket && _step != FlowStep.JoiningTicket)
            {
                MoveTo(GroupFlowPhase.JoiningTicket, FlowStep.JoiningTicket);
                if (HasEnded)
                {
                    return;
                }
            }

            ReconcileGuestTicket();
        }

        // The guest joins the owner's ticket once for each attempt, and only as a player of
        // the group that the owner froze. The ticket's ID comes from the lobby's envelope.
        // The join needs the time that is left of the search, which only the owner can tell: without it, the guest
        // asks the owner, and it never makes up a budget of its own. An attempt that stops joins nothing more.
        private void ReconcileGuestTicket()
        {
            if (HasEnded
                || Role != QuickMatchRole.Guest
                || _search is not { HasTicket: false, IsStopping: false } search
                || (Phase != GroupFlowPhase.JoiningTicket && Phase != GroupFlowPhase.Searching))
            {
                return;
            }

            if (!_context.Services.Lobbies.TryRead(_groupLobby, out var lobby)
                || !TryReadEnvelope(lobby, out var envelope)
                || envelope.Attempt != search.Number
                || envelope.Phase != EnvelopePhase.Searching
                || envelope.TicketId.Length == 0
                || !Includes(envelope.Group, lobby.LocalPlayer))
            {
                return;
            }

            var follower = _follower!;
            if (!follower.HasSearchBudget)
            {
                RequestTicketBudget();
                return;
            }

            // The owner can tell a time that is already used up, and the guest's own time can
            // end before the ticket's ID comes. A search whose time is used up joins nothing.
            if (follower.SearchEnds.HasPassed(_context.Clock))
            {
                EndSearchWindow(search);
                return;
            }

            // A guest never joins while a ticket that it let go of could still match it.
            // It asks the owner to stop instead.
            if (EarlierTicketOwesCleanup())
            {
                AskOwnerToStop();
                return;
            }

            // The envelope that names the ticket also names the frozen group,
            // which the move into a found match waits for.
            var ticket = _context.Services.Tickets.Join(envelope.TicketId, follower.SearchEnds);
            _madeTickets.Add(ticket);
            search.NoteFollowedGroup(envelope.Group);
            search.BeginTicket(ticket, follower.SearchEnds);
        }

        // The guest asks the owner for its state, to learn the time that is left of the search. One request at a time.
        private void RequestTicketBudget()
        {
            var follower = _follower!;
            if (follower.PendingRequest != 0)
            {
                return;
            }

            RequestOwnerState();
            _ticketRequest = follower.PendingRequest;
        }

        // A guest that cannot join, or keep, the owner's ticket cannot restart the group alone.
        // It asks the owner to stop the search, once for each attempt.
        // Its own part of the attempt is then over, and it waits for the owner's stop.
        private void AskOwnerToStop()
        {
            if (_search is not { } search || _network is null)
            {
                return;
            }

            if (!search.StopAsked)
            {
                search.NoteStopAsked();
                _network.GroupFlow.SendAck(search.Number, GroupFlowPhase.Cancelling);
            }

            search.BeginStop(GroupFlowReason.None);
            AwaitOwnerStop();
        }

        // A guest's own part of the search ended: its ticket stopped, or the time of the search is used up.
        // Only the owner stops the group and restores it, so the guest waits for the owner.
        // A guest whose ticket failed asks the owner to stop first.
        private void OnOwnSearchEnded(SearchAttempt search, GroupFlowReason reason)
        {
            if (reason == GroupFlowReason.SearchFailed)
            {
                AskOwnerToStop();
                return;
            }

            search.BeginStop(GroupFlowReason.None);
            AwaitOwnerStop();
        }

        // The guest waits for the owner's stop, at most the owner's longest stop:
        // its wait for the ticket's clean-up, then its restore. The budget starts once, with this step.
        private void AwaitOwnerStop()
        {
            if (_step == FlowStep.AwaitingOwnerStop
                || _step == FlowStep.FollowingCancel
                || _step == FlowStep.FollowingRestore)
            {
                return;
            }

            _stepEnds = Deadline.After(_context.Clock, GuestStopWait);
            MoveTo(Phase, FlowStep.AwaitingOwnerStop);
        }

        // The owner cancels the search. The guest's own ticket stops with it, at the service. The guest waits for
        // the owner's restore, at most the owner's longest stop, from the moment that it learned of the cancel.
        private void FollowOwnersCancel()
        {
            if (_step == FlowStep.FollowingCancel || _step == FlowStep.FollowingRestore)
            {
                return;
            }

            _search?.BeginStop(GroupFlowReason.None);
            _stepEnds = Deadline.After(_context.Clock, GuestStopWait);
            MoveTo(GroupFlowPhase.Cancelling, FlowStep.FollowingCancel);
        }

        // The owner restores the group, with the reason of the stop. The guest lets go of its ticket,
        // and it waits for the group to gather again, at most the restore's budget.
        // A guest that comes in during the restore waits in the same way.
        private void FollowOwnersRestore(OwnerStateFollower follower)
        {
            if (_step == FlowStep.FollowingRestore)
            {
                return;
            }

            if (_search is { } search)
            {
                search.BeginStop(OwnersReasonFor(search, follower));
                ReleaseTicket(search);
            }

            _stepEnds = Deadline.After(_context.Clock, _context.Tuning.Restore);
            MoveTo(GroupFlowPhase.RestoringStaging, FlowStep.FollowingRestore);
        }

        // The group gathers again after the owner's restore. The guest's attempt has its one result,
        // with the owner's reason, once the flow's state shows the gathering.
        private void FinishFollowedRestore(SearchAttempt search, OwnerStateFollower follower)
        {
            search.BeginStop(OwnersReasonFor(search, follower));
            ReleaseTicket(search);
            _search = null;
            _private = null;
            Phase = GroupFlowPhase.Gathering;
            _step = FlowStep.Synced;
            AttemptEnded?.Invoke(search.RestoredResult());
            if (!HasEnded)
            {
                PublishView();
            }
        }

        // The owner moved on to a newer attempt while this guest still held an older one:
        // the guest missed that attempt's gathering. Its ticket goes back to the service,
        // and the attempt ends with the reason that the guest knows, if any. It is not a restore that this guest saw.
        private void CloseFollowedAttempt(SearchAttempt search, OwnerStateFollower follower)
        {
            search.BeginStop(OwnersReasonFor(search, follower));
            ReleaseTicket(search);
            _search = null;
            _private = null;
            AttemptEnded?.Invoke(search.EndedResult());
        }

        // The reason that the owner gave for the stop of this attempt, or none when the guest does not know it.
        private static GroupFlowReason OwnersReasonFor(SearchAttempt search, OwnerStateFollower follower)
            => follower.ReasonAttempt == search.Number ? follower.Reason : GroupFlowReason.None;

        // A guest's wait for the owner's stop: the owner's wait for the ticket's clean-up, then the owner's restore.
        private TimeSpan GuestStopWait => CleanupBudget + _context.Tuning.Restore;
    }
}
