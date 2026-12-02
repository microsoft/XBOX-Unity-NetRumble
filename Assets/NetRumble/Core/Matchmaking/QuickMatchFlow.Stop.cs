// The stop of a search: the cancel of its ticket, and the restore of the group.
// Ported from Godot NetRumble matchmaking_flow.gd and net_manager.gd.
#nullable enable

using NetRumble.Core.Net;
using NetRumble.Platform;
using NetRumble.Platform.Matchmaking;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    internal sealed partial class QuickMatchFlow
    {
        // The owner stops the running search, once, with reason. Before the ticket exists,
        // the owner restores the group at once. With a ticket, it asks the service to cancel it first,
        // and the restore waits for the service's answer: a ticket that could still match
        // keeps the group closed. The step that the stop leaves gives back its open request.
        private void StopAttempt(GroupFlowReason reason)
        {
            if (HasEnded
                || Role != QuickMatchRole.Owner
                || _search is not { IsStopping: false } search
                || !IsOwnersSearchPhase(Phase))
            {
                return;
            }

            search.BeginStop(reason);
            AbandonOpenRequest();
            if (search.HasTicket)
            {
                BeginCancel(search);
            }
            else
            {
                BeginRestore(search);
            }
        }

        // The binding cancel: the stop counts from the call, so no view after it offers a match to join.
        // The owner posts the cancel in the group lobby, tells the members, and waits for the
        // service's answer on the budget of a clean-up. The grace only marks when the answer is late.
        private void BeginCancel(SearchAttempt search)
        {
            var clock = _context.Clock;
            _context.Services.Tickets.RequestCancel(search.Ticket);
            _graceEnds = Deadline.After(clock, _context.Tuning.CancelGrace);
            _stepEnds = Deadline.After(clock, CleanupBudget);
            PostEnvelope(SearchEnvelope.For(search.Number, EnvelopePhase.Cancelling, search.GroupPlayers), _graceEnds);
            _network!.GroupFlow.BroadcastPhase(search.Number, GroupFlowPhase.Cancelling, FlowPhaseDetail.None);
            MoveTo(GroupFlowPhase.Cancelling, FlowStep.CancelRequested);
            if (!HasEnded)
            {
                TryFinishStop(search);
            }
        }

        // The owner's ticket ended its search by itself: no match came in time, or the service failed it.
        // The group is restored with the reason once the service's clean-up of the ticket is done.
        // Until then the group stays closed, held for that clean-up, and shown as cancelling.
        private void StopFromTicket(SearchAttempt search, GroupFlowReason reason)
        {
            if (search.IsStopping)
            {
                return;
            }

            search.BeginStop(reason);
            AbandonOpenRequest();
            if (IsTicketCleanupDone(search))
            {
                BeginRestore(search);
                return;
            }

            _stepEnds = Deadline.After(_context.Clock, CleanupBudget);
            _network!.GroupFlow.BroadcastPhase(search.Number, GroupFlowPhase.Cancelling, FlowPhaseDetail.None);
            MoveTo(GroupFlowPhase.Cancelling, FlowStep.HeldForCleanup);
        }

        // True when the service holds nothing more for the attempt's ticket.
        private bool IsTicketCleanupDone(SearchAttempt search)
            => !_context.Services.Tickets.TryRead(search.Ticket, out var view) || view.Cleanup == TicketCleanup.Done;

        // The owner's wait for the ticket's clean-up. The grace marks a cancel without an answer.
        // At the end of the budget, the ticket's own view still decides when it can;
        // else the Quick Match ends, and the shared cleanup takes the ticket.
        private void TickStop(SearchAttempt search)
        {
            var clock = _context.Clock;
            if (_stepEnds.HasPassed(clock))
            {
                if (!TryFinishStop(search))
                {
                    End(QuickMatchResult.ServiceFailed(PlatformStatus.TimedOut));
                }

                return;
            }

            if (_step == FlowStep.CancelRequested && _graceEnds.HasPassed(clock))
            {
                MoveTo(GroupFlowPhase.Cancelling, FlowStep.CancelUnanswered);
            }
        }

        // Reads the view of the stopping ticket, which may decide the stop now. True when it did.
        private bool TryFinishStop(SearchAttempt search)
        {
            if (!_context.Services.Tickets.TryRead(search.Ticket, out var view))
            {
                // The service holds nothing for the ticket, so nothing of it can match.
                BeginRestore(search);
                return true;
            }

            return DecideStoppingTicket(search, view);
        }

        // The view of a ticket whose attempt stops. The stop is binding: a match closes the group,
        // and nobody joins it, also a match that came before this player saw the stop.
        // A restart of the services or a suspend ends the Quick Match. The owner restores the group
        // once the service's clean-up of the ticket is done. True when the view decided the stop.
        private bool DecideStoppingTicket(SearchAttempt search, in TicketView view)
        {
            if (view.State == TicketState.Matched || view.LateMatch)
            {
                End(QuickMatchResult.Of(QuickMatchEnd.MatchAbandoned));
                return true;
            }

            if (view.State == TicketState.Stopped
                && SearchAttempt.EndOf(view) is { Kind: SearchEndKind.EndsQuickMatch } end)
            {
                End(QuickMatchResult.Of(end.End));
                return true;
            }

            if (Role == QuickMatchRole.Owner
                && Phase == GroupFlowPhase.Cancelling
                && view.HasResult
                && view.Cleanup == TicketCleanup.Done)
            {
                BeginRestore(search);
                return true;
            }

            return false;
        }

        // The owner restores the same group lobby after a stop, on the restore's budget: it tells the members why the
        // attempt stopped, posts the gathering with that reason, makes every player unready, and unlocks the lobby.
        // Only the owner of the group lobby may restore it, so a new owner ends the group, also at a retry.
        // The ticket goes back to the service first: its clean-up is done, or it never existed, so it can match nobody.
        // A private start whose switch was asked for posts the undo of the switch with the gathering.
        // A retry starts here again, with a new budget. The restore writes nothing while an earlier request of the
        // flow can still change the lobby: a lock that the stop gave back could land after the unlock and leave the
        // gathering locked, and a late post could overwrite the gathering's envelope. That wait shares the budget.
        private void BeginRestore(SearchAttempt search)
        {
            if (OwnershipLost())
            {
                End(QuickMatchResult.Of(QuickMatchEnd.GroupHostChanged));
                return;
            }

            ReleaseTicket(search);
            _reason = search.StopReason;
            _reasonAttempt = search.Number;
            _stepEnds = Deadline.After(_context.Clock, _context.Tuning.Restore);
            _network!.GroupFlow.BroadcastPhase(search.Number, GroupFlowPhase.RestoringStaging, ReasonDetail(0));
            if (!AreRequestsSettled())
            {
                MoveTo(GroupFlowPhase.RestoringStaging, FlowStep.AwaitingRequestsSettled);
                return;
            }

            PostGathering(search);
        }

        // No earlier request of the flow can change the group lobby any more, so the restore's first write
        // goes out now, on what is left of the restore's budget. The owner must still own the lobby.
        private void PostGathering(SearchAttempt search)
        {
            if (OwnershipLost())
            {
                End(QuickMatchResult.Of(QuickMatchEnd.GroupHostChanged));
                return;
            }

            _lobbyRequest = _context.Services.Lobbies.Update(
                _groupLobby,
                GatheringChange(SearchEnvelope.Stopped(search.Number, search.GroupPlayers, search.StopReason)),
                _stepEnds);
            _madeLobbyRequests.Add(_lobbyRequest);
            MoveTo(GroupFlowPhase.RestoringStaging, FlowStep.PostingGathering);
        }

        // The checked update that gives the group lobby its gathering again: the gathering's envelope;
        // and after the switch of a private start, the undo of the switch with it.
        private LobbyChange GatheringChange(SearchEnvelope gathering)
            => _private is { IsSwitchAsked: true }
                ? LobbyControls.PrivateRestore(gathering)
                : EnvelopeChange(gathering);

        // The gathering is posted, or its post failed. Either way every player is unready again, as in Godot.
        // A failed post, or an answer after the budget, leaves the restore unconfirmed,
        // and the flow asks for no unlock. Else the unlock comes next, on what is left of the budget.
        private void OnGatheringPosted(PlatformResult outcome)
        {
            _network!.ResetReadiness();
            if (HasEnded)
            {
                return;
            }

            if (outcome.Failed || _stepEnds.HasPassed(_context.Clock))
            {
                FailRestore(FailureStatus(outcome));
                return;
            }

            _lobbyRequest = _context.Services.Lobbies.Unlock(_groupLobby, _stepEnds);
            _madeLobbyRequests.Add(_lobbyRequest);
            MoveTo(GroupFlowPhase.RestoringStaging, FlowStep.Unlocking);
        }

        // The lobby is unlocked, or its unlock failed. A failed unlock,
        // or one after the budget, leaves the restore unconfirmed.
        private void OnGroupLobbyUnlocked(PlatformResult outcome)
        {
            if (outcome.Failed || _stepEnds.HasPassed(_context.Clock))
            {
                FailRestore(FailureStatus(outcome));
                return;
            }

            FinishRestore(_search!);
        }

        // An answer that worked, but after the budget, fails as a time-out.
        private static PlatformStatus FailureStatus(PlatformResult outcome)
            => outcome.Failed ? outcome.Status : PlatformStatus.TimedOut;

        // The group gathers again in the same lobby, on the same attempt number, with the reason.
        // Each member acknowledges the restored gathering before its next Ready counts.
        // The group gathers before the network takes new players, so a new player finds a gathering group.
        // The attempt has its result once the flow's state shows the gathering.
        private void FinishRestore(SearchAttempt search)
        {
            var network = _network!;
            _search = null;
            _private = null;
            _gatheringAcks.Clear();
            _composition = GroupConsent.Compose(Roster());
            Phase = GroupFlowPhase.Gathering;
            _step = FlowStep.Open;
            network.SetAcceptingJoins(true);
            network.GroupFlow.BroadcastPhase(search.Number, GroupFlowPhase.Gathering, ReasonDetail(0));
            AttemptEnded?.Invoke(search.RestoredResult());
            if (HasEnded)
            {
                return;
            }

            PublishView();
            AnswerHeldRequests();
        }

        // The restore is not confirmed, and its open request goes back to its service.
        // The undo of a private start's switch has no retry: only a confirmed undo proves the group's gathering,
        // so the Quick Match ends, and the shared cleanup leaves the lobby. Else, when no request of the
        // flow can still change anything, the group waits for the owner's retry or leave, with no deadline:
        // nothing is in flight, so it is a wait for a person, as in Godot. The group stays closed by its own admission,
        // which proves nothing about the lobby's lock. While the work of a request may still run, nothing proves
        // the lobby's state: the Quick Match ends at once with the failure, and the shared cleanup takes that work.
        private void FailRestore(PlatformStatus status)
        {
            AbandonOpenRequest();
            if (_private is { IsSwitchAsked: true })
            {
                End(QuickMatchResult.Of(QuickMatchEnd.PrivateNotStarted));
                return;
            }

            if (!AreRequestsSettled())
            {
                End(QuickMatchResult.ServiceFailed(status));
                return;
            }

            MoveTo(GroupFlowPhase.RestoringStaging, FlowStep.RestoreFailed);
        }

        // The restore's budget. A step of the restore past it fails; a wait for earlier requests that is
        // still unsettled then ends the Quick Match. A failed restore waits for a person, with no deadline.
        // Else a wait for earlier requests looks again, because no event tells that a request settled.
        private void TickRestore()
        {
            if (_step == FlowStep.RestoreFailed)
            {
                return;
            }

            if (_stepEnds.HasPassed(_context.Clock))
            {
                FailRestore(PlatformStatus.TimedOut);
            }
            else if (_step == FlowStep.AwaitingRequestsSettled && AreRequestsSettled())
            {
                PostGathering(_search!);
            }
        }

        // True when no request that the flow made can still change anything:
        // each one has an answer other than a time-out, or its work has ended and what it made is cleaned up.
        // A request that the flow gave back counts only once its work ended.
        private bool AreRequestsSettled()
        {
            foreach (var request in _madeLobbyRequests)
            {
                if (!_context.Services.Lobbies.IsSettled(request))
                {
                    return false;
                }
            }

            foreach (var request in _madeNetworkRequests)
            {
                if (!_context.Services.Networks.IsSettled(request))
                {
                    return false;
                }
            }

            return true;
        }

        // Lets go of the attempt's ticket. The flow keeps its handle,
        // and its end hands the ticket over. A second release does nothing.
        private void ReleaseTicket(SearchAttempt search)
        {
            if (search.HasTicket)
            {
                _context.Services.Tickets.Release(search.Ticket);
            }
        }

        // The flow leaves a step whose request may still be out, so it gives that request back:
        // the service then cleans up what the request makes. The flow keeps the
        // request for its hand-over. An abandon of an answered request does nothing.
        private void AbandonOpenRequest()
        {
            if (!_lobbyRequest.IsNone)
            {
                _context.Services.Lobbies.Abandon(_lobbyRequest);
                _lobbyRequest = RequestId.None;
            }

            if (!_networkRequest.IsNone)
            {
                _context.Services.Networks.Abandon(_networkRequest);
                _networkRequest = RequestId.None;
            }
        }

        // A checked update of the group lobby that no step waits for.
        // The flow keeps the request, and its end hands it over.
        private void PostEnvelope(SearchEnvelope envelope, Deadline deadline)
            => _madeLobbyRequests.Add(
                _context.Services.Lobbies.Update(_groupLobby, EnvelopeChange(envelope), deadline));

        // A guest whose wait for its owner has passed has no group: its wait for the owner's first state,
        // a frozen guest's wait for the owner's search while it does not know the time of the search,
        // its wait for the owner's stop, or its question about the owner's private start.
        // The check comes before any input, so a reply, a broadcast or an envelope that comes after
        // the deadline and before the next tick never syncs the guest and never gives it a budget,
        // and the guest asks and joins nothing more. The end comes once, and it starts no work.
        private bool EndIfOwnerSilent()
        {
            if (_follower is null
                || !(_follower.IsStateOverdue
                    || IsSearchWaitOverdue(_follower)
                    || IsStopWaitOverdue()
                    || IsPrivateQuestionOverdue()))
            {
                return false;
            }

            End(QuickMatchResult.Of(QuickMatchEnd.GroupHostSilent));
            return true;
        }

        // A frozen guest waits for the owner's search until it learns the time of the search,
        // or until the attempt stops. The time of the search, or the wait for the owner's stop,
        // then bounds it instead. So only a guest without that time, whose attempt still runs,
        // can pass this wait. A private start has no search: its own budget bounds it.
        private bool IsSearchWaitOverdue(OwnerStateFollower follower)
            => _private is null
                && _search is { IsStopping: false } search
                && !follower.HasSearchBudget
                && search.WaitEnds.HasPassed(_context.Clock);

        // A guest's wait for the owner's stop: after its own part of the search ended, or while it follows
        // the owner's cancel or restore. Each of these steps takes its budget once, when it begins.
        private bool IsStopWaitOverdue()
            => (_step == FlowStep.AwaitingOwnerStop
                || _step == FlowStep.FollowingCancel
                || _step == FlowStep.FollowingRestore)
                && _stepEnds.HasPassed(_context.Clock);

        // Whether the host of the guest's network is the owner of the group lobby.
        // An owner or a host key that is not known yet is no proof either way.
        private OwnerProof ProveOwner()
        {
            if (!_context.Services.Lobbies.TryRead(_groupLobby, out var view)
                || view.Owner.IsNone
                || !_context.Services.Networks.TryGetPeerKey(_groupLobby, MatchPeers.HostPeerId, out var host))
            {
                return OwnerProof.Pending;
            }

            return host == view.Owner ? OwnerProof.Proven : OwnerProof.Moved;
        }
    }
}
