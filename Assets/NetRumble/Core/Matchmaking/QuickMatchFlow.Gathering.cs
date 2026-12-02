// The owner's group gathers: consent, Ready, and the wait for an earlier ticket's clean-up.
// Ported from Godot NetRumble matchmaking_flow.gd and net_manager.gd.
#nullable enable

using NetRumble.Core.Net;
using NetRumble.Platform;

namespace NetRumble.Core.Matchmaking
{
    internal sealed partial class QuickMatchFlow
    {
        // Each change of the roster or of the group lobby. A full group whose wait for an earlier ticket is
        // over ends first. In every phase before a match, the owner must stay the owner of the group lobby:
        // a new owner ends the group, also during a cancel, a restore or a private start. While the group gathers,
        // a change of who is in the group asks every member to consent again, and a ready group starts its attempt.
        // While the group is frozen for a search or a private start, a change of the frozen group, or an unready,
        // stops the attempt. During a stop, a change of the members waits for the restore, as in Godot.
        // A change can also prove a member whose request for the owner's state waits.
        private void OnGroupChanged()
        {
            if (!IsBeforeMatch(Phase) || EndIfTicketCleanupWaitOverdue() || StopPrivateIfOverdue())
            {
                return;
            }

            if (OwnershipLost())
            {
                End(QuickMatchResult.Of(QuickMatchEnd.GroupHostChanged));
                return;
            }

            if (Phase == GroupFlowPhase.Cancelling || Phase == GroupFlowPhase.RestoringStaging)
            {
                AnswerHeldRequests();
                return;
            }

            if (IsOwnersSearchPhase(Phase))
            {
                AnswerHeldRequests();
                if (!HasEnded && !IsFrozenGroupIntact())
                {
                    StopAttempt(GroupFlowReason.GroupChanged);
                }

                return;
            }

            if (Phase == GroupFlowPhase.PrivatePreparing)
            {
                AnswerHeldRequests();
                if (!HasEnded && !IsFrozenGroupIntact())
                {
                    StopPrivate(GroupFlowReason.PrivateGroupChanged);
                }

                return;
            }

            NoteComposition();
            if (!HasEnded)
            {
                AnswerHeldRequests();
            }

            if (!HasEnded)
            {
                EvaluateReady();
            }
        }

        // Another member owns the group lobby. An owner that the lobby does not show yet is no loss.
        private bool OwnershipLost()
            => _context.Services.Lobbies.TryRead(_groupLobby, out var view)
                && !view.Owner.IsNone
                && !view.LocalPlayerIsOwner;

        // A join, a departure or a swap of players starts a new attempt.
        // A lobby connection that comes and goes is no such change.
        private void NoteComposition()
        {
            var composition = GroupConsent.Compose(Roster());
            if (_composition is not null && composition.SameAs(_composition))
            {
                return;
            }

            // Recorded before the reset, so the roster changes that the reset raises find no change.
            _attempt++;
            _composition = composition;
            _gatheringAcks.Clear();
            _network!.ResetReadiness();
            if (HasEnded)
            {
                return;
            }

            _network.GroupFlow.BroadcastPhase(_attempt, GroupFlowPhase.Gathering, FlowPhaseDetail.None);
            PublishView();
        }

        // The one dispatcher of a ready group. When the exact admitted group is ready, and each member gave its Ready
        // to the group as it is now, the group's size picks the route, once. A group that is not full searches. A full
        // group starts a private match in its own lobby. A full group whose earlier ticket still owes cleanup waits in
        // its gathering, on the budget of a clean-up, and it looks again at each tick and at each change of a ticket.
        private void EvaluateReady()
        {
            if (Role != QuickMatchRole.Owner || Phase != GroupFlowPhase.Gathering || _network is null
                || !_context.Services.Lobbies.TryRead(_groupLobby, out var lobby))
            {
                return;
            }

            var roster = Roster();
            var tuning = _context.Tuning;
            if (!GroupConsent.TryAdmit(roster, lobby, tuning, out var group)
                || !GroupConsent.AllReady(roster)
                || !GroupConsent.AllConsented(roster, _network.LocalPeerId, _attempt))
            {
                StopWaitingForTicketCleanup();
                return;
            }

            var cleanupOwed = EarlierTicketOwesCleanup();
            if (!cleanupOwed)
            {
                _ticketCleanupEnds = null;
            }

            switch (GroupConsent.Route(group, tuning, cleanupOwed))
            {
                case GroupRoute.Search:
                    BeginFreeze(group);
                    break;
                case GroupRoute.PrivateStart:
                    BeginPrivateStart(group);
                    break;
                case GroupRoute.WaitForTicketCleanup:
                    WaitForTicketCleanup();
                    break;
            }
        }

        // A full group that is ready waits while an earlier ticket of the group could still match it. The wait depends
        // on the service, so it has the budget of a clean-up, taken at the gathering's first wait and kept until no
        // earlier ticket owes clean-up or a search starts. A group that readies again after that budget ends at once.
        private void WaitForTicketCleanup()
        {
            _ticketCleanupEnds ??= Deadline.After(_context.Clock, CleanupBudget);
            if (_step != FlowStep.AwaitingTicketCleanup)
            {
                MoveTo(GroupFlowPhase.Gathering, FlowStep.AwaitingTicketCleanup);
            }

            if (!HasEnded)
            {
                EndIfTicketCleanupWaitOverdue();
            }
        }

        // The full group's wait for an earlier ticket. A settled ticket lets the group take its route,
        // also at the end of the budget, as the view of a stopping ticket still decides at the end of a stop's wait.
        private void TickTicketCleanupWait()
        {
            if (EndIfTicketCleanupWaitOverdue())
            {
                return;
            }

            if (!EarlierTicketOwesCleanup())
            {
                _ticketCleanupEnds = null;
                EvaluateReady();
            }
        }

        // An earlier ticket still owes clean-up after the budget of the full group's wait.
        // A late match of a ticket that the group let go of still wins; else the Quick Match ends, and the shared
        // cleanup takes the ticket. The tick and each change of the group check it first. True when the flow ended.
        private bool EndIfTicketCleanupWaitOverdue()
        {
            if (_step != FlowStep.AwaitingTicketCleanup
                || _ticketCleanupEnds is not { } cleanupEnds
                || !cleanupEnds.HasPassed(_context.Clock)
                || !EarlierTicketOwesCleanup())
            {
                return false;
            }

            if (!TryEndAtLetGoMatch())
            {
                End(QuickMatchResult.ServiceFailed(PlatformStatus.TimedOut));
            }

            return true;
        }

        // The group that waited for an earlier ticket is no longer ready as it was, so it simply gathers.
        private void StopWaitingForTicketCleanup()
        {
            if (_step == FlowStep.AwaitingTicketCleanup)
            {
                MoveTo(GroupFlowPhase.Gathering, FlowStep.Open);
            }
        }
    }
}
