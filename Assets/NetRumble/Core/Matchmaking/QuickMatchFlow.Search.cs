// The owner's search: the freeze, the ticket, and the members' acknowledgements and state requests.
// Ported from Godot NetRumble matchmaking_flow.gd and net_manager.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core.Net;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    internal sealed partial class QuickMatchFlow
    {
        // A group of 1 to 3 freezes for a search, with a new attempt number and the freeze's budget.
        private void BeginFreeze(AdmittedGroup group)
            => FreezeGroup(group, GroupFlowPhase.Freezing, EnvelopePhase.Freezing, _context.Tuning.Freeze);

        // The group freezes for an attempt, with a new attempt number and the attempt's budget:
        // a search, or a private start. Nobody new joins the group from here, and every member hears of it at once,
        // so it withdraws its own activity and acknowledges. The owner posts the attempt in the group lobby.
        // The reason of the last stop is done with, and so is the budget of the gathering's wait for an earlier ticket.
        private void FreezeGroup(
            AdmittedGroup group,
            GroupFlowPhase phase,
            EnvelopePhase envelopePhase,
            TimeSpan budget)
        {
            var network = _network!;
            _attempt++;
            _reason = GroupFlowReason.None;
            _reasonAttempt = 0;
            _ticketCleanupEnds = null;
            var search =
                SearchAttempt.Freeze(_attempt, group, network.LocalPeerId, Deadline.After(_context.Clock, budget));
            _search = search;
            _lobbyRequest = _context.Services.Lobbies.Update(
                _groupLobby,
                EnvelopeChange(SearchEnvelope.For(search.Number, envelopePhase, search.GroupPlayers)),
                search.FreezeEnds);
            _madeLobbyRequests.Add(_lobbyRequest);
            network.SetAcceptingJoins(false);
            network.GroupFlow.BroadcastPhase(search.Number, phase, FlowPhaseDetail.None);
            MoveTo(phase, FlowStep.PostingEnvelope);
        }

        // The freeze is in the group lobby. The lock comes next, on what is left of the attempt's budget.
        private void OnFreezePosted(PlatformResult outcome)
        {
            if (FreezeStepFailed(outcome))
            {
                StopFailedFreeze();
                return;
            }

            _lobbyRequest = _context.Services.Lobbies.Lock(_groupLobby, _search!.FreezeEnds);
            _madeLobbyRequests.Add(_lobbyRequest);
            MoveTo(Phase, FlowStep.Locking);
        }

        // The lobby is locked. The freeze ends when each frozen member has acknowledged it, maybe already.
        private void OnGroupLobbyLocked(PlatformResult outcome)
        {
            if (FreezeStepFailed(outcome))
            {
                StopFailedFreeze();
                return;
            }

            MoveTo(Phase, FlowStep.AwaitingAcks);
            if (!HasEnded)
            {
                TryFinishFreeze();
            }
        }

        // A step of the freeze fails when its answer failed or timed out,
        // or when the answer came after the attempt's budget.
        private bool FreezeStepFailed(PlatformResult outcome)
            => outcome.Failed || _search!.FreezeEnds.HasPassed(_context.Clock);

        // A freeze that failed stops its attempt, with the reason of the attempt's route.
        private void StopFailedFreeze()
        {
            if (_private is null)
            {
                StopAttempt(GroupFlowReason.FreezeFailed);
            }
            else
            {
                StopPrivate(GroupFlowReason.PrivateStartFailed);
            }
        }

        // The members, their readiness and the ownership can all move while the lock and the acknowledgements are out.
        // So once every frozen member acknowledged the freeze, the owner reads them again:
        // the ticket, or the switch of a private start, must describe the group as it is now.
        private void TryFinishFreeze()
        {
            var search = _search!;
            if (!search.IsFreezeAcknowledged())
            {
                return;
            }

            if (_private is { } start)
            {
                TrySwitch(search, start);
                return;
            }

            if (search.FreezeEnds.HasPassed(_context.Clock))
            {
                StopAttempt(GroupFlowReason.FreezeFailed);
                return;
            }

            if (!_context.Services.Lobbies.TryRead(_groupLobby, out var lobby)
                || !lobby.LocalPlayerIsOwner
                || !search.IsIntact(Roster(), lobby, _context.Tuning))
            {
                StopAttempt(GroupFlowReason.GroupChanged);
                return;
            }

            BeginTicket(search);
        }

        // One ticket for the frozen group. The search has one budget from here, for every member: the ticket's
        // creation, the publication of its ID, each guest's join and the search for opponents all spend it.
        private void BeginTicket(SearchAttempt search)
        {
            var searchEnds = Deadline.After(_context.Clock, _context.Tuning.Search);
            var ticket = _context.Services.Tickets.Create(_groupLobby, search.OtherMembers(), searchEnds);
            _madeTickets.Add(ticket);
            search.BeginTicket(ticket, searchEnds);
            MoveTo(GroupFlowPhase.CreatingTicket, FlowStep.CreatingTicket);
        }

        // The owner publishes the ticket's ID in the group lobby,
        // once, on the search's budget. The members join with it.
        private void PublishTicket(SearchAttempt search, string ticketId)
        {
            // The envelope carries only a token, so a ticket that the
            // members cannot be told about cannot search as a group.
            if (!LobbyProperty.IsToken(ticketId))
            {
                StopAttempt(GroupFlowReason.SearchFailed);
                return;
            }

            // A ticket that the service took after the search's own time was used up starts no publication.
            if (search.SearchEnds.HasPassed(_context.Clock))
            {
                EndSearchWindow(search);
                return;
            }

            _lobbyRequest = _context.Services.Lobbies.Update(
                _groupLobby,
                EnvelopeChange(SearchEnvelope.Searching(search.Number, search.GroupPlayers, ticketId)),
                search.SearchEnds);
            _madeLobbyRequests.Add(_lobbyRequest);
            MoveTo(GroupFlowPhase.Searching, FlowStep.PublishingTicket);
        }

        // The ticket's ID is in the group lobby. The owner tells every member how much of the search's budget is left:
        // each device's clock is its own, so a budget crosses the network as the time that is left.
        // What is known decides the end, in this order: the ticket's own result,
        // then a failure of the publication, then the end of the search's own time.
        // So a publication that failed at the end of the search's time is a failure, not "no match".
        private void OnTicketPublished(PlatformResult outcome)
        {
            var search = _search!;
            if (TryEndAtTicketResult(search))
            {
                return;
            }

            if (outcome.Failed)
            {
                StopAttempt(GroupFlowReason.SearchFailed);
                return;
            }

            if (search.SearchEnds.HasPassed(_context.Clock))
            {
                StopAttempt(GroupFlowReason.NoMatch);
                return;
            }

            _network!.GroupFlow.BroadcastPhase(
                search.Number,
                GroupFlowPhase.Searching,
                SearchDetail(search.SearchEnds, 0));
            MoveTo(GroupFlowPhase.Searching, FlowStep.Searching);
        }

        // The phase detail of a search: the time that is left of it,
        // and the number of the request that it answers, or 0.
        private FlowPhaseDetail SearchDetail(Deadline searchEnds, int requestId)
            => new FlowPhaseDetail(requestId, RemainingMilliseconds(searchEnds), null, null, GroupFlowReason.None);

        private int RemainingMilliseconds(Deadline deadline)
            => (int)Math.Min(int.MaxValue, (long)deadline.Remaining(_context.Clock).TotalMilliseconds);

        // One checked update of the group lobby that writes the search envelope.
        private static LobbyChange EnvelopeChange(SearchEnvelope envelope) => new LobbyChange(
            null,
            Array.Empty<LobbyProperty>(),
            new[] { new LobbyEntry(LobbyControls.SearchKey, envelope.Encode()) },
            Array.Empty<LobbyEntry>());

        // The owner's phases of a search, from the freeze until the ticket's search ends.
        private static bool IsOwnersSearchPhase(GroupFlowPhase phase)
            => phase == GroupFlowPhase.Freezing
                || phase == GroupFlowPhase.CreatingTicket
                || phase == GroupFlowPhase.Searching;

        // The phases before any match: the group gathers, searches, prepares a private
        // start or comes back from a stop. A guest follows the group's owner only in them,
        // and a match on a ticket that the group let go of closes the group only in them.
        private static bool IsBeforeMatch(GroupFlowPhase phase)
            => phase == GroupFlowPhase.Gathering
                || phase == GroupFlowPhase.Freezing
                || phase == GroupFlowPhase.CreatingTicket
                || phase == GroupFlowPhase.JoiningTicket
                || phase == GroupFlowPhase.Searching
                || phase == GroupFlowPhase.Cancelling
                || phase == GroupFlowPhase.RestoringStaging
                || phase == GroupFlowPhase.PrivatePreparing;

        // The frozen group is still exactly the group in the lobby, and each of its players is still ready.
        // A lobby that cannot be read now decides nothing: its loss ends the group on its own.
        private bool IsFrozenGroupIntact()
            => _search is null
                || !_context.Services.Lobbies.TryRead(_groupLobby, out var lobby)
                || _search.IsIntact(Roster(), lobby, _context.Tuning);

        // An earlier ticket of this flow that the service still holds: its search could still match the group.
        private bool EarlierTicketOwesCleanup()
        {
            foreach (var ticket in _madeTickets)
            {
                if ((_search is null || ticket != _search.Ticket) && !_context.Services.Tickets.IsSettled(ticket))
                {
                    return true;
                }
            }

            return false;
        }

        // A member's report for the current attempt: its acknowledgement of the gathering, so that its next Ready
        // counts; its acknowledgement of the freeze or of the private start; its acknowledgement of the private start's
        // switch, which it read from the lobby; or its request to stop the search, because it cannot join the ticket.
        private void OnAckReceived(int peerId, int attempt, GroupFlowPhase phase)
        {
            if (HasEnded || Role != QuickMatchRole.Owner || attempt != _attempt)
            {
                return;
            }

            if (phase == GroupFlowPhase.Gathering)
            {
                if (Phase == GroupFlowPhase.Gathering && _network!.Players.Contains(peerId))
                {
                    _gatheringAcks[peerId] = attempt;
                }

                return;
            }

            if (_search is not { } search || !search.IsFrozenPeer(peerId) || StopPrivateIfOverdue())
            {
                return;
            }

            if (phase == Phase && (phase == GroupFlowPhase.Freezing || phase == GroupFlowPhase.PrivatePreparing))
            {
                search.NoteFreezeAck(peerId);
                if (_step == FlowStep.AwaitingAcks)
                {
                    TryFinishFreeze();
                }
            }
            else if (phase == GroupFlowPhase.CommittingStart && Phase == GroupFlowPhase.PrivatePreparing)
            {
                _private!.NoteCommitAck(peerId);
                if (_step == FlowStep.AwaitingCommitAcks)
                {
                    TryCommitPrivateStart();
                }
            }
            else if (phase == GroupFlowPhase.Cancelling && IsOwnersSearchPhase(Phase))
            {
                StopAttempt(GroupFlowReason.GuestJoinFailed);
            }
        }

        // A frozen member says that it leaves during the search, before it disconnects.
        // Its consent ends, so the owner stops the search for the group, with the reason that a player left.
        // A departure without the message reads as a changed group.
        private void OnLeaveReceived(int peerId, int attempt)
        {
            if (HasEnded
                || Role != QuickMatchRole.Owner
                || attempt != _attempt
                || _search is not { } search
                || !search.IsFrozenPeer(peerId))
            {
                return;
            }

            StopAttempt(GroupFlowReason.MemberLeft);
        }

        // The owner's rule for a member's Ready, which its network asks for each Ready of a member.
        // A frozen group keeps its readiness, because the ticket describes the group as it was at the freeze:
        // a Ready changes nothing there. While the group gathers, a member's Ready counts only after
        // the member acknowledged the current attempt; a missing acknowledgement is not attempt 0.
        // The owner's own Ready and every unready always count, and an unready stops a search.
        private bool CountsReady(int peerId)
        {
            if (QuickMatchPhases.IsFrozen(Phase))
            {
                return false;
            }

            // A play session between and during its matches follows the rules of a hosted match: each Ready counts.
            if (Phase == GroupFlowPhase.RematchGathering || Phase == GroupFlowPhase.Gameplay)
            {
                return true;
            }

            return Phase == GroupFlowPhase.Gathering
                && _gatheringAcks.TryGetValue(peerId, out var acknowledged)
                && acknowledged == _attempt;
        }

        bool IPlayerChoiceRules.CountsReady(int peerId) => CountsReady(peerId);

        // A member may change the look of its ship whenever the owner's
        // own screen allows it: never while the group is frozen.
        bool IPlayerChoiceRules.AllowsAppearance(int peerId) => _view.AllowsCustomization;

        // The owner answers each request once. A request waits until the owner can answer: in its gathering, its search
        // or its stop, for a member that is proven. A guest that the network admitted while the owner published the
        // network asks before the group opens. The guest's own deadline bounds the wait, and the owner never renews it.
        private void OnStateRequested(int peerId, int requestId, int knownAttempt)
        {
            if (HasEnded || Role != QuickMatchRole.Owner || requestId <= 0 || !_network!.Players.Contains(peerId))
            {
                return;
            }

            if ((_answeredRequests.TryGetValue(peerId, out var answered) && answered >= requestId)
                || (_heldRequests.TryGetValue(peerId, out var held) && held >= requestId))
            {
                return;
            }

            _heldRequests[peerId] = requestId;
            _heldAttempts[peerId] = knownAttempt;
            StopPrivateIfOverdue();
            AnswerHeldRequests();
            AnswerFirstStartRequests();
        }

        // Answers each waiting request that the owner can answer now: in its gathering,
        // its search or its stop, and to a member whose network key is a connected member of the group lobby.
        // The answer is what the owner would broadcast now, with the request's number.
        private void AnswerHeldRequests()
        {
            if (!IsBeforeMatch(Phase) || _heldRequests.Count == 0)
            {
                return;
            }

            var answerable = new List<int>(_heldRequests.Count);
            foreach (var held in _heldRequests)
            {
                if (IsProvenMember(held.Key))
                {
                    answerable.Add(held.Key);
                }
            }

            foreach (var peerId in answerable)
            {
                var requestId = _heldRequests[peerId];
                _heldRequests.Remove(peerId);
                _heldAttempts.Remove(peerId);
                _answeredRequests[peerId] = requestId;
                SendStateTo(peerId, requestId);
            }
        }

        // The owner of a private match answers a request about its first start while that start is under way:
        // one of the four, on the peer that it held when the group froze and still here, that asks about the
        // attempt of the commit. The answer is the commit's session and the first start. Nobody else is answered,
        // and nothing once the first match runs. A guest that missed the commit takes it from this answer.
        private void AnswerFirstStartRequests()
        {
            if (HasEnded
                || Role != QuickMatchRole.Owner
                || Phase != GroupFlowPhase.CommittingStart
                || _heldRequests.Count == 0
                || _session is not { Origin: PlayOrigin.Private } session
                || EndIfPlayOverdue()
                || _firstStart?.Cohort is not { Outcome: CohortOutcome.Pending } cohort)
            {
                return;
            }

            var answerable = new List<int>(_heldRequests.Count);
            foreach (var held in _heldRequests)
            {
                if (_heldAttempts.TryGetValue(held.Key, out var known)
                    && known == _attempt
                    && cohort.IsPresent(held.Key))
                {
                    answerable.Add(held.Key);
                }
            }

            foreach (var peerId in answerable)
            {
                var requestId = _heldRequests[peerId];
                _heldRequests.Remove(peerId);
                _heldAttempts.Remove(peerId);
                _answeredRequests[peerId] = requestId;
                session.Network.GroupFlow.SendPhaseTo(
                    peerId,
                    _attempt,
                    GroupFlowPhase.CommittingStart,
                    new FlowPhaseDetail(
                        requestId,
                        null,
                        session.SessionId,
                        new FlowStartState(0, 1, MatchState.Starting),
                        GroupFlowReason.None));
            }
        }

        // The owner's state for one member's request. The making of the ticket reads as the freeze,
        // a search carries the time that is left of it, a private start carries only its phase,
        // and a restore and a gathering carry the reason of the last stop.
        private void SendStateTo(int peerId, int requestId)
        {
            var flow = _network!.GroupFlow;
            switch (Phase)
            {
                case GroupFlowPhase.Searching:
                    flow.SendPhaseTo(
                        peerId,
                        _attempt,
                        GroupFlowPhase.Searching,
                        SearchDetail(_search!.SearchEnds, requestId));
                    break;
                case GroupFlowPhase.Freezing:
                case GroupFlowPhase.CreatingTicket:
                    flow.SendPhaseTo(
                        peerId,
                        _attempt,
                        GroupFlowPhase.Freezing,
                        new FlowPhaseDetail(requestId, null, null, null, GroupFlowReason.None));
                    break;
                case GroupFlowPhase.Cancelling:
                    flow.SendPhaseTo(
                        peerId,
                        _attempt,
                        GroupFlowPhase.Cancelling,
                        new FlowPhaseDetail(requestId, null, null, null, GroupFlowReason.None));
                    break;
                case GroupFlowPhase.PrivatePreparing:
                    flow.SendPhaseTo(
                        peerId,
                        _attempt,
                        GroupFlowPhase.PrivatePreparing,
                        new FlowPhaseDetail(requestId, null, null, null, GroupFlowReason.None));
                    break;
                case GroupFlowPhase.RestoringStaging:
                    flow.SendPhaseTo(peerId, _attempt, GroupFlowPhase.RestoringStaging, ReasonDetail(requestId));
                    break;
                default:
                    flow.SendPhaseTo(peerId, _attempt, GroupFlowPhase.Gathering, ReasonDetail(requestId));
                    break;
            }
        }

        // The phase detail of a restore or a gathering: the reason of the last stop,
        // and the number of the request that it answers, or 0.
        private FlowPhaseDetail ReasonDetail(int requestId)
            => new FlowPhaseDetail(requestId, null, null, null, _reason);

        private bool IsProvenMember(int peerId)
            => _network!.Players.Contains(peerId)
                && _context.Services.Networks.TryGetPeerKey(_groupLobby, peerId, out var player)
                && _context.Services.Lobbies.TryRead(_groupLobby, out var view)
                && view.TryFindMember(player, out var member)
                && member.IsConnected;

        // The roster as the rules of consent read it: each player's peer,
        // key, readiness, and the last attempt that it acknowledged.
        private GroupSeat[] Roster()
        {
            var network = _network!;
            var seats = new GroupSeat[network.Players.Count];
            var index = 0;
            foreach (var player in network.Players)
            {
                var acknowledged = _gatheringAcks.TryGetValue(player.PeerId, out var attempt)
                    ? attempt
                    : NoAcknowledgement;
                seats[index++] =
                    new GroupSeat(player.PeerId, PlayerOf(player.PeerId), player.IsBot, player.IsReady, acknowledged);
            }

            return seats;
        }

        private PlayerKey PlayerOf(int peerId)
        {
            if (peerId == _network!.LocalPeerId)
            {
                return _context.Services.Lobbies.TryRead(_groupLobby, out var view) ? view.LocalPlayer : PlayerKey.None;
            }

            return _context.Services.Networks.TryGetPeerKey(_groupLobby, peerId, out var player)
                ? player
                : PlayerKey.None;
        }
    }
}
