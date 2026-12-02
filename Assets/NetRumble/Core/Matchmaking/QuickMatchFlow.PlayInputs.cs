// The play session's inputs, deadlines and ends.
// Ported from Godot NetRumble matchmaking_flow.gd and net_manager.gd.
#nullable enable

using NetRumble.Core.Net;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    internal sealed partial class QuickMatchFlow
    {
        // The steps of the play session, from the end of the move
        // into a matched lobby, or from a private start's commit, on.
        private static bool IsPlayStep(FlowStep step)
            => step == FlowStep.AwaitingPlayers
                || step == FlowStep.AwaitingFirstStart
                || step == FlowStep.LockingMatch
                || step == FlowStep.PublishingChoice
                || step == FlowStep.AwaitingRunning
                || step == FlowStep.Playing
                || step == FlowStep.AwaitingHostReturn
                || step == FlowStep.Reopening
                || step == FlowStep.UnlockingRound
                || step == FlowStep.RoundOpen
                || step == FlowStep.Closing
                || step == FlowStep.LockingRound;

        // The steps of the play session that have a deadline:
        // all but a match that runs and a round that gathers its players.
        private static bool HasPlayDeadline(FlowStep step)
            => IsPlayStep(step) && step != FlowStep.Playing && step != FlowStep.RoundOpen;

        // The tick of the play session. It checks the deadline of the step,
        // and what the director reported about the first match. It allocates nothing.
        private void TickPlay() => EndIfPlayOverdue();

        // The play session checks this before every input and at the tick, so that an input that
        // comes after a deadline and before the next tick starts nothing. First the first match:
        // a loss that the director reported ends the Quick Match, and a run goes on to the match,
        // each as it came within the commit's budget or after it. Then a start that reached this
        // player before it could follow, and then the step's own deadline. True when the flow ended.
        private bool EndIfPlayOverdue()
        {
            if (HasEnded || _session is null || !IsPlayStep(_step))
            {
                return false;
            }

            if (_firstStart?.Cohort is { } cohort && _step == FlowStep.AwaitingRunning)
            {
                switch (cohort.Outcome)
                {
                    case CohortOutcome.Lost:
                        End(
                            QuickMatchResult.Of(
                                cohort.CameInTime ? QuickMatchEnd.MatchMemberLost : QuickMatchEnd.CommitTimedOut));
                        return true;
                    case CohortOutcome.Ran when !cohort.CameInTime:
                        End(QuickMatchResult.Of(QuickMatchEnd.CommitTimedOut));
                        return true;
                    case CohortOutcome.Ran:
                        EnterGameplay();
                        return HasEnded;
                }
            }

            if (EndIfStartHeldTooLong())
            {
                return true;
            }

            if (!HasPlayDeadline(_step) || !_stepEnds.HasPassed(_context.Clock))
            {
                return false;
            }

            End(PlayStepEnd());
            return true;
        }

        // The host's start reached this player before it could follow the host's choice, and the commit's
        // budget from that moment passed. The players did not come together in time. True when the flow ended.
        private bool EndIfStartHeldTooLong()
        {
            if (_firstStart is not { IsTold: true, IsChosen: false } start
                || !AwaitsFirstStart()
                || !start.CommitEnds.HasPassed(_context.Clock))
            {
                return false;
            }

            End(QuickMatchResult.Of(QuickMatchEnd.MatchLate));
            return true;
        }

        // A player who does not host the session and has not followed its first start yet:
        // after its network joined a matched lobby, or after its private start's commit.
        private bool AwaitsFirstStart()
            => _session is { IsHost: false }
                && (Phase == GroupFlowPhase.AdmittingCohort || _step == FlowStep.AwaitingFirstStart);

        // How a step of the play session ends at its deadline, or with an answer after it.
        // The host's wait for its players, and a wait to follow the host's start once it came, are late players.
        // A private guest's wait for an owner whose start never came, and each step of the commit,
        // did not start in time. A guest's wait for its host's return has its own words.
        // The open of a round ends with the words of a time-out, and its close could not lock the match.
        private QuickMatchResult PlayStepEnd() => _step switch
        {
            FlowStep.AwaitingPlayers => QuickMatchResult.Of(QuickMatchEnd.MatchLate),
            FlowStep.AwaitingFirstStart when _firstStart is { IsTold: true } || _session!.Origin == PlayOrigin.Matchmade
                => QuickMatchResult.Of(QuickMatchEnd.MatchLate),
            FlowStep.AwaitingFirstStart => QuickMatchResult.Of(QuickMatchEnd.CommitTimedOut),
            FlowStep.LockingMatch => QuickMatchResult.Of(QuickMatchEnd.CommitTimedOut),
            FlowStep.PublishingChoice => QuickMatchResult.Of(QuickMatchEnd.CommitTimedOut),
            FlowStep.AwaitingRunning => QuickMatchResult.Of(QuickMatchEnd.CommitTimedOut),
            FlowStep.AwaitingHostReturn => QuickMatchResult.Of(QuickMatchEnd.HostDidNotReturn),
            FlowStep.Closing => QuickMatchResult.Of(QuickMatchEnd.MatchUnsealed),
            FlowStep.LockingRound => QuickMatchResult.Of(QuickMatchEnd.MatchUnsealed),
            _ => QuickMatchResult.ServiceFailed(PlatformStatus.TimedOut),
        };

        // Another owner of the play lobby ends the Quick Match: before the first match runs,
        // as a change of the match's host; once a match ran, as a closed match.
        private QuickMatchEnd OwnerChangedEnd()
            => Phase == GroupFlowPhase.Gameplay || Phase == GroupFlowPhase.RematchGathering
                ? QuickMatchEnd.MatchOwnerChanged
                : QuickMatchEnd.MatchHostChanged;

        // While a match runs, it runs over Party, and nobody locks, unlocks or reads the play lobby until the players
        // are back in it. The service moves the lobby's owner when the host's connection to the lobby's notifications
        // drops, also while the host still runs the match. So then another owner ends nothing: the host
        // plays the match out, and another player goes on while the host of its network is still the session's owner
        // by the key that the network authenticated. Back in the lobby, the owner check counts again (ReturnToLobby).
        private bool PlaysOnThroughOwnerChange(PlaySession session)
            => Phase == GroupFlowPhase.Gameplay && (session.IsHost || session.IsHostProven(_context.Services.Networks));

        // A change of the play lobby. The deadlines come first. The move into a matched lobby takes the view in,
        // as it did. Another owner ends the Quick Match in every phase of the session but a running match;
        // while the players arrive, a player of this player's own group that was there and is gone ends it too.
        // Then the host judges its waiting newcomers again, reads the start rule or the known
        // losses of its commit; and another player reads the host's choice or the host's return.
        private void OnPlayLobbyChanged(PlaySession session)
        {
            if (EndIfHandoffOverdue() || EndIfPlayOverdue())
            {
                return;
            }

            if (_handoff is { } handoff)
            {
                ObserveArrangedLobby(handoff);
            }

            if (!_context.Services.Lobbies.TryRead(session.Lobby, out var lobby))
            {
                PublishView();
                return;
            }

            if (session.IsOwnerChanged(lobby))
            {
                if (!PlaysOnThroughOwnerChange(session))
                {
                    End(QuickMatchResult.Of(OwnerChangedEnd()));
                    return;
                }

                ReportVerdict(MoveJudge.PlayOwner, "Kept", MoveWait.OwnerDiffers);
            }

            if (Phase == GroupFlowPhase.AdmittingCohort && _handoff is { } moved && moved.IsGroupMemberLost(lobby))
            {
                End(QuickMatchResult.Of(QuickMatchEnd.MatchMemberLost));
                return;
            }

            if (session.IsHost)
            {
                OnHostLobbyChanged(session, lobby);
            }
            else
            {
                OnGuestLobbyChanged(session);
            }

            if (!HasEnded)
            {
                PublishView();
            }
        }

        private void OnHostLobbyChanged(PlaySession session, LobbyView lobby)
        {
            session.Network.ReconsiderWaitingPeers();
            if (HasEnded)
            {
                return;
            }

            if (_step == FlowStep.AwaitingPlayers)
            {
                TryChooseFirstMatch();
            }
            else if (_firstStart is { IsChosen: true } start
                && Phase == GroupFlowPhase.CommittingStart
                && start.KnownLoss(lobby) is { } loss)
            {
                End(QuickMatchResult.Of(loss));
            }
        }

        private void OnGuestLobbyChanged(PlaySession session)
        {
            if (_step == FlowStep.AwaitingHostReturn)
            {
                ReadHostReturn(session, _rounds!);
                return;
            }

            if (AwaitsFirstStart())
            {
                ActOnHostChoice();
            }
        }

        // A player who waits to follow its first start reads the host's choice:
        // at its last wait it follows a choice that names it and its group. In an earlier step,
        // a choice that leaves this player or its group out ends its Quick Match at once.
        private void ActOnHostChoice()
        {
            if (_step == FlowStep.AwaitingFirstStart)
            {
                TryFollowFirstStart();
                return;
            }

            if (_firstStart is not { } start || !_context.Services.Lobbies.TryRead(_session!.Lobby, out var lobby))
            {
                return;
            }

            var verdict = start.ReadChoice(lobby, out _, out var wait);
            ReportVerdict(MoveJudge.Choice, verdict.ToString(), wait);
            switch (verdict)
            {
                case ChoiceVerdict.Excluded:
                    End(QuickMatchResult.Of(QuickMatchEnd.MatchAlreadyStarted));
                    return;
                case ChoiceVerdict.GroupExcluded:
                    End(QuickMatchResult.Of(QuickMatchEnd.MatchMismatch));
                    return;
            }
        }

        // The roster of a network that this player hosts changed: an admission, a departure, a Ready.
        // The deadlines come first. The host's start rule, or the start rule of its open round, is read again.
        private void OnPlayRosterChanged()
        {
            if (EndIfHandoffOverdue() || EndIfPlayOverdue())
            {
                return;
            }

            if (_step == FlowStep.AwaitingPlayers)
            {
                TryChooseFirstMatch();
            }
            else if (_step == FlowStep.RoundOpen)
            {
                TryCloseRound();
            }
        }

        // A player left the network that this player hosts. The deadlines come first.
        // Before the first match runs, a chosen player who leaves ends the Quick Match,
        // and so does a player of the host's own group before the choice;
        // another player who leaves is no longer present. After the first match, a player who leaves only leaves.
        private void OnPlayPeerLeft(int peerId)
        {
            if (EndIfHandoffOverdue() || EndIfPlayOverdue() || _firstStart is not { } start)
            {
                return;
            }

            if (start.Cohort is { IsPending: true } cohort && cohort.HoldsPeer(peerId))
            {
                End(QuickMatchResult.Of(QuickMatchEnd.MatchMemberLost));
                return;
            }

            if (!start.IsChosen && start.IsOwnGroupPeer(peerId))
            {
                End(QuickMatchResult.Of(QuickMatchEnd.MatchMemberLost));
                return;
            }

            start.ForgetPeer(peerId);
        }

        // A match state from the host of this player's network. The deadlines come first.
        // While this player waits to follow its first start, the host's start sets the commit's budget from now,
        // once, and the host's choice is read again. A player that follows its first match goes on to
        // the match when it runs. A player back in the lobby follows the host's start of the next round.
        private void OnMatchStateReceived(MatchState state)
        {
            if (HasEnded || _session is not { IsHost: false } session || state == MatchState.Loading
                || EndIfHandoffOverdue() || EndIfPlayOverdue())
            {
                return;
            }

            if (AwaitsFirstStart() && _firstStart is { } start)
            {
                start.NoteTold();
                ActOnHostChoice();
                return;
            }

            if (_step == FlowStep.AwaitingRunning && state.HasMatchState(MatchState.Running))
            {
                EnterGameplay();
            }
            else if ((_step == FlowStep.RoundOpen || _step == FlowStep.AwaitingHostReturn) && _rounds is { } rounds)
            {
                FollowRound(session, rounds);
            }
        }

        private static PlayerKey[] KeysOf(AdmittedGroup group)
        {
            var keys = new PlayerKey[group.Count];
            var index = 0;
            foreach (var member in group.Members)
            {
                keys[index++] = member.Player;
            }

            return keys;
        }
    }
}
