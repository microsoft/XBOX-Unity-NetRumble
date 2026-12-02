// The play session: its first start, and the later rounds in the same lobby.
// Ported from Godot NetRumble matchmaking_flow.gd and net_manager.gd.
#nullable enable

using System;
using NetRumble.Core.Net;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    internal sealed partial class QuickMatchFlow
    {
        // This player holds the match's network: the play session begins, and with it the first start.
        // From here, the host's network admits only the players that the first start's rules take.
        private void BeginPlaySession(ArrangedHandoff handoff)
        {
            _session = PlaySession.Matched(handoff, _network!);
            _firstStart = new FirstStart(_session, _context);
        }

        // The host of a matched lobby reads the start rule: the lobby's members present, two to four,
        // each one connected, admitted, proven and done with its old group, its own group among them.
        // Anything not there yet waits, on what is left of the move's budget;
        // another owner, or a member of another version or match, ends the Quick Match.
        private void TryChooseFirstMatch()
        {
            if (_step != FlowStep.AwaitingPlayers
                || _firstStart is not { IsChosen: false } start
                || !_context.Services.Lobbies.TryRead(_session!.Lobby, out var lobby))
            {
                return;
            }

            var readiness = start.Present(lobby, out var chosen, out var wait);
            ReportVerdict(MoveJudge.StartRule, readiness.ToString(), wait);
            switch (readiness)
            {
                case StartReadiness.OwnerChanged:
                    End(QuickMatchResult.Of(QuickMatchEnd.MatchHostChanged));
                    return;
                case StartReadiness.Incompatible:
                    End(QuickMatchResult.Of(QuickMatchEnd.MatchIncompatible));
                    return;
                case StartReadiness.Ready:
                    BeginFirstCommit(start, chosen);
                    return;
            }
        }

        // The choice: the players are fixed, and the commit's budget starts now. The network takes nobody new
        // from here, and each newcomer that waits is turned away. The host readies the chosen players once,
        // because their group froze their Ready. Then it locks the lobby, on the commit's budget.
        private void BeginFirstCommit(FirstStart start, AdmittedPlayer[] chosen)
        {
            var session = _session!;
            start.Choose(chosen);
            _selectedCount = start.ChosenCount;
            _stepEnds = start.CommitEnds;
            session.Network.SetAcceptingJoins(false);
            session.Network.ReadyEveryone();
            if (HasEnded)
            {
                return;
            }

            _lobbyRequest = _context.Services.Lobbies.Lock(session.Lobby, _stepEnds);
            _madeLobbyRequests.Add(_lobbyRequest);
            MoveTo(GroupFlowPhase.CommittingStart, FlowStep.LockingMatch);
        }

        // The lock answered. Only a lock that the lobby shows counts. Then the owner,
        // the chosen players and their old groups are read again, and the choice is published, on the same budget.
        private void OnMatchLocked(PlatformResult outcome)
        {
            if (EndIfPlayOverdue())
            {
                return;
            }

            var session = _session!;
            var start = _firstStart!;
            var lobbies = _context.Services.Lobbies;
            if (outcome.Failed || !lobbies.TryRead(session.Lobby, out var lobby) || !lobby.IsLocked)
            {
                End(QuickMatchResult.Of(QuickMatchEnd.MatchUnsealed));
                return;
            }

            if (start.CommitProblem(lobby) is { } problem)
            {
                End(QuickMatchResult.Of(problem));
                return;
            }

            _lobbyRequest = lobbies.Update(session.Lobby, start.ChoiceChange(), _stepEnds);
            _madeLobbyRequests.Add(_lobbyRequest);
            MoveTo(GroupFlowPhase.CommittingStart, FlowStep.PublishingChoice);
        }

        // The choice is published. Everything is read once more, and then the first match is committed.
        private void OnChoicePublished(PlatformResult outcome)
        {
            if (EndIfPlayOverdue())
            {
                return;
            }

            if (outcome.Failed)
            {
                End(QuickMatchResult.Of(QuickMatchEnd.MatchUnsealed));
                return;
            }

            var session = _session!;
            var start = _firstStart!;
            var lobby = _context.Services.Lobbies.TryRead(session.Lobby, out var view) ? view : null;
            if (start.CommitProblem(lobby) is { } problem)
            {
                End(QuickMatchResult.Of(problem));
                return;
            }

            CommitFirstMatch(session, start);
        }

        // The host commits its first match: the start path starts it with the gate of the
        // chosen players, and each player waits until it runs, on the commit's budget.
        private void CommitFirstMatch(PlaySession session, FirstStart start)
        {
            MoveTo(GroupFlowPhase.CommittingStart, FlowStep.AwaitingRunning);
            if (!HasEnded)
            {
                MatchCommitted?.Invoke(new MatchStart(0, session.Network, start.Cohort, start.ChosenPlayers()));
            }
        }

        // A player who does not host the session follows the host's published choice once it names this player
        // and its whole group, its own admission is complete, and its host is proven the lobby's owner.
        // A choice without this player, or without its group, ends the Quick Match. The wait for the match to run
        // takes the commit's budget: from the moment that the host's start reached this player, or else from now.
        private void TryFollowFirstStart()
        {
            if (_step != FlowStep.AwaitingFirstStart
                || _firstStart is not { } start
                || !_context.Services.Lobbies.TryRead(_session!.Lobby, out var lobby))
            {
                return;
            }

            var verdict = start.ReadChoice(lobby, out var chosen, out var wait);
            ReportVerdict(MoveJudge.Choice, verdict.ToString(), wait);
            switch (verdict)
            {
                case ChoiceVerdict.Excluded:
                    End(QuickMatchResult.Of(QuickMatchEnd.MatchAlreadyStarted));
                    return;
                case ChoiceVerdict.GroupExcluded:
                    End(QuickMatchResult.Of(QuickMatchEnd.MatchMismatch));
                    return;
                case ChoiceVerdict.Included:
                    start.Follow(chosen);
                    _selectedCount = start.ChosenCount;
                    _stepEnds = start.CommitEnds;
                    MoveTo(GroupFlowPhase.CommittingStart, FlowStep.AwaitingRunning);
                    if (!HasEnded)
                    {
                        MatchCommitted?.Invoke(new MatchStart(0, _session.Network, null, start.ChosenPlayers()));
                    }

                    return;
            }
        }

        // The first match runs, or a later round starts: the session plays its match.
        // A match waits for people, so this step has no deadline.
        private void EnterGameplay()
        {
            _firstStart = null;
            _rounds ??= new RematchRounds(_session!, _context, 0, hostReturned: true);
            MoveTo(GroupFlowPhase.Gameplay, FlowStep.Playing);
        }

        // --- The play session: its later rounds ----------------------------------

        // The host opens the next round, on the restore's budget, taken now: it publishes the round's phase first,
        // so that an invitation read after it is taken or refused on the right side,
        // and then it unlocks the lobby. Its network takes players only after both are confirmed.
        private void BeginReopen(PlaySession session, RematchRounds rounds)
        {
            _stepEnds = Deadline.After(_context.Clock, _context.Tuning.Restore);
            _lobbyRequest = _context.Services.Lobbies.Update(
                session.Lobby,
                rounds.Control(SessionPhase.RematchGathering),
                _stepEnds);
            _madeLobbyRequests.Add(_lobbyRequest);
            MoveTo(GroupFlowPhase.RematchGathering, FlowStep.Reopening);
        }

        private void OnRoundReopened(PlatformResult outcome)
        {
            if (EndIfPlayOverdue())
            {
                return;
            }

            if (outcome.Failed)
            {
                End(QuickMatchResult.ServiceFailed(outcome.Status));
                return;
            }

            _lobbyRequest = _context.Services.Lobbies.Unlock(_session!.Lobby, _stepEnds);
            _madeLobbyRequests.Add(_lobbyRequest);
            MoveTo(GroupFlowPhase.RematchGathering, FlowStep.UnlockingRound);
        }

        // The round is open: the network takes invited players, and the round starts as soon as its start rule holds.
        private void OnRoundUnlocked(PlatformResult outcome)
        {
            if (EndIfPlayOverdue())
            {
                return;
            }

            if (outcome.Failed)
            {
                End(QuickMatchResult.ServiceFailed(outcome.Status));
                return;
            }

            _session!.Network.SetAcceptingJoins(true);
            MoveTo(GroupFlowPhase.RematchGathering, FlowStep.RoundOpen);
            if (!HasEnded)
            {
                TryCloseRound();
            }
        }

        // The host's open round starts once it holds two to four current players and each one is ready.
        // The host closes its own admission first, so that no newcomer is taken while the round closes,
        // and then it publishes the phase of play and locks the lobby, on the restore's budget, taken now.
        private void TryCloseRound()
        {
            if (_step != FlowStep.RoundOpen || _session is not { IsHost: true } session || _rounds is not { } rounds
                || !StartRule.ForQuickMatch(_context.Tuning).Allows(session.Network.Players))
            {
                return;
            }

            session.Network.SetAcceptingJoins(false);
            if (HasEnded)
            {
                return;
            }

            _stepEnds = Deadline.After(_context.Clock, _context.Tuning.Restore);
            _lobbyRequest =
                _context.Services.Lobbies.Update(session.Lobby, rounds.Control(SessionPhase.Gameplay), _stepEnds);
            _madeLobbyRequests.Add(_lobbyRequest);
            MoveTo(GroupFlowPhase.RematchGathering, FlowStep.Closing);
        }

        private void OnRoundClosed(PlatformResult outcome)
        {
            if (EndIfPlayOverdue())
            {
                return;
            }

            if (outcome.Failed)
            {
                End(QuickMatchResult.Of(QuickMatchEnd.MatchUnsealed));
                return;
            }

            _lobbyRequest = _context.Services.Lobbies.Lock(_session!.Lobby, _stepEnds);
            _madeLobbyRequests.Add(_lobbyRequest);
            MoveTo(GroupFlowPhase.RematchGathering, FlowStep.LockingRound);
        }

        // The round is closed. Its players can change while it closes, so the start rule is read again:
        // a round that no longer holds opens again, on a new budget; else its match starts.
        private void OnRoundLocked(PlatformResult outcome)
        {
            if (EndIfPlayOverdue())
            {
                return;
            }

            if (outcome.Failed)
            {
                End(QuickMatchResult.Of(QuickMatchEnd.MatchUnsealed));
                return;
            }

            var session = _session!;
            var rounds = _rounds!;
            if (!StartRule.ForQuickMatch(_context.Tuning).Allows(session.Network.Players))
            {
                BeginReopen(session, rounds);
                return;
            }

            EnterGameplay();
            if (!HasEnded)
            {
                MatchCommitted?.Invoke(new MatchStart(rounds.Round, session.Network, null, Array.Empty<PlayerKey>()));
            }
        }

        // A player who does not host the session reads whether its host opened a round after the one that it played.
        private void ReadHostReturn(PlaySession session, RematchRounds rounds)
        {
            if (_step == FlowStep.AwaitingHostReturn
                && _context.Services.Lobbies.TryRead(session.Lobby, out var lobby)
                && rounds.TryReadHostReturn(lobby))
            {
                MoveTo(GroupFlowPhase.RematchGathering, FlowStep.RoundOpen);
            }
        }

        // The host started a round, and this player follows it: its match starts now.
        private void FollowRound(PlaySession session, RematchRounds rounds)
        {
            rounds.FollowStart();
            EnterGameplay();
            if (!HasEnded)
            {
                MatchCommitted?.Invoke(new MatchStart(rounds.Round, session.Network, null, Array.Empty<PlayerKey>()));
            }
        }
    }
}
