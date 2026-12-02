// The ticket of a search, and the end of the search: a match, a stop or a late match.
// Ported from Godot NetRumble matchmaking_flow.gd and net_manager.gd.
#nullable enable

using NetRumble.Core.Net;
using NetRumble.Platform;
using NetRumble.Platform.Matchmaking;

namespace NetRumble.Core.Matchmaking
{
    internal sealed partial class QuickMatchFlow
    {
        // A ticket changed. The current attempt's ticket moves the search on, or its stop.
        // A ticket that the group let go of can still bring a late match, which closes the group.
        // Its settlement can let a full group that waits for it start.
        private void OnTicketChanged(TicketHandle ticket)
        {
            if (HasEnded)
            {
                return;
            }

            if (_search is { HasTicket: true } search && ticket == search.Ticket)
            {
                if (_context.Services.Tickets.TryRead(ticket, out var view))
                {
                    OnTicketView(search, view);
                }

                return;
            }

            if (IsLetGoMatch(ticket))
            {
                End(QuickMatchResult.Of(QuickMatchEnd.MatchAbandoned));
                return;
            }

            EvaluateReady();
        }

        // A match on a ticket that this flow let go of, while the group is still before any match.
        // The stop was binding, so the group closes, whatever the order in which the events came.
        private bool IsLetGoMatch(TicketHandle ticket)
            => IsBeforeMatch(Phase)
                && _madeTickets.Contains(ticket)
                && _context.Services.Tickets.TryRead(ticket, out var view)
                && (view.LateMatch || view.State == TicketState.Matched);

        // At the end of a wait that a let-go ticket holds,
        // a late match of such a ticket still decides the end first. True when it did.
        private bool TryEndAtLetGoMatch()
        {
            foreach (var ticket in _madeTickets)
            {
                if (IsLetGoMatch(ticket))
                {
                    End(QuickMatchResult.Of(QuickMatchEnd.MatchAbandoned));
                    return true;
                }
            }

            return false;
        }

        private void OnTicketView(SearchAttempt search, TicketView view)
        {
            if (search.IsStopping)
            {
                DecideStoppingTicket(search, view);
                return;
            }

            if (view.HasResult)
            {
                OnSearchEnded(search, SearchAttempt.EndOf(view));
                return;
            }

            if (!SearchAttempt.IsTaken(view))
            {
                return;
            }

            if (_step == FlowStep.CreatingTicket)
            {
                PublishTicket(search, view.TicketId);
            }
            else if (_step == FlowStep.JoiningTicket)
            {
                // The service took this guest into the owner's ticket. A ticket's handle alone never means that.
                MoveTo(GroupFlowPhase.Searching, FlowStep.Searching);
            }
        }

        // The deadlines of a search and of its stop: the owner's freeze, the end of the search's own time, the owner's
        // wait for the ticket's clean-up, and its restore. The owner's private start has its one budget here too.
        // A guest's waits for its owner are checked with its other waits, before every input too.
        private void TickSearch(SearchAttempt search)
        {
            var clock = _context.Clock;
            if (Role == QuickMatchRole.Owner)
            {
                switch (Phase)
                {
                    case GroupFlowPhase.Freezing:
                        if (search.FreezeEnds.HasPassed(clock))
                        {
                            StopAttempt(GroupFlowReason.FreezeFailed);
                        }

                        return;
                    case GroupFlowPhase.PrivatePreparing:
                        StopPrivateIfOverdue();
                        return;
                    case GroupFlowPhase.Cancelling:
                        TickStop(search);
                        return;
                    case GroupFlowPhase.RestoringStaging:
                        TickRestore();
                        return;
                }
            }

            if (!search.IsStopping && TryGetSearchEnds(search, out var searchEnds) && searchEnds.HasPassed(clock))
            {
                EndSearchWindow(search);
            }
        }

        // The end of the search's own time: the owner's from its ticket's creation, and a guest's as the owner told it.
        private bool TryGetSearchEnds(SearchAttempt search, out Deadline searchEnds)
        {
            if (Role == QuickMatchRole.Owner)
            {
                searchEnds = search.SearchEnds;
                return search.HasTicket;
            }

            var follower = _follower!;
            searchEnds = follower.SearchEnds;
            return follower.HasSearchBudget;
        }

        // The search's own time is used up. A ticket whose result is known already ends as that result says.
        // Else no match came in time: the search found no match, which is neither a cancel nor a failure.
        // The owner then cancels its ticket, and a guest waits for the owner's stop.
        private void EndSearchWindow(SearchAttempt search)
        {
            if (TryEndAtTicketResult(search))
            {
                return;
            }

            if (Role == QuickMatchRole.Owner)
            {
                StopAttempt(GroupFlowReason.NoMatch);
            }
            else
            {
                OnOwnSearchEnded(search, GroupFlowReason.NoMatch);
            }
        }

        // A ticket's result that the service already knows decides the end before a
        // deadline or an answer of the flow does, also when its event has not come yet.
        private bool TryEndAtTicketResult(SearchAttempt search)
        {
            if (!search.HasTicket || !_context.Services.Tickets.TryRead(search.Ticket, out var view) || !view.HasResult)
            {
                return false;
            }

            OnSearchEnded(search, SearchAttempt.EndOf(view));
            return true;
        }

        private void OnSearchEnded(SearchAttempt search, SearchEnd end)
        {
            switch (end.Kind)
            {
                case SearchEndKind.Matched:
                    EnterMatched(search);
                    break;
                case SearchEndKind.Stopped:
                    OnTicketStopped(end.Reason);
                    break;
                case SearchEndKind.EndsQuickMatch:
                    End(QuickMatchResult.Of(end.End));
                    break;
            }
        }

        // The ticket's search ended by itself, with reason. The owner stops the group's attempt with that reason.
        // A guest waits for the owner's stop, and a guest whose ticket failed asks the owner to stop first.
        private void OnTicketStopped(GroupFlowReason reason)
        {
            if (_search is not { } search)
            {
                return;
            }

            if (Role == QuickMatchRole.Owner)
            {
                StopFromTicket(search, reason);
            }
            else
            {
                OnOwnSearchEnded(search, reason);
            }
        }

        // The search found a match, and the attempt has its result once the flow's state shows the match.
        // The owner's open publication goes back to its service. The move into the match takes from the matched
        // ticket's view the match and the reference to its lobby, and from the attempt this player's own group.
        // The join of the match's lobby starts at the next tick, so a cancel, a leave or a retire
        // that comes first ends the group, and the end gives the ticket back: nobody joins the match.
        private void EnterMatched(SearchAttempt search)
        {
            AbandonOpenRequest();
            _search = null;
            _handoff = NewHandoff(search);
            Phase = GroupFlowPhase.Matched;
            _step = FlowStep.Matched;
            ReportStep();
            AttemptEnded?.Invoke(AttemptResult.Matched(search.Number));
            if (!HasEnded)
            {
                PublishView();
            }
        }

        // The move into the match that the attempt's ticket found,
        // or null when the ticket's view names no match to join.
        private ArrangedHandoff? NewHandoff(SearchAttempt search)
            => _context.Services.Tickets.TryRead(search.Ticket, out var view)
                && view.State == TicketState.Matched
                && search.Premade.Count > 0
                ? ArrangedHandoff.Begin(view.MatchId, view.ArrangedLobby, search.Ticket, search.Premade)
                : null;
    }
}
