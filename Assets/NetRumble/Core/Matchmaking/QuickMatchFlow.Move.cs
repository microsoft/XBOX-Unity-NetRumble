// The move into a found match: the matched lobby, the switch of networks and the admission.
// Ported from Godot NetRumble matchmaking_flow.gd and net_manager.gd.
#nullable enable

using NetRumble.Core.Net;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    internal sealed partial class QuickMatchFlow
    {
        // The tick after the match was found: this player joins the match's lobby through its matched ticket, on the
        // join's budget, taken now. The owner also posts in the group lobby that the group found its match, on the
        // same budget, and no step waits for that post. A cancel, a leave or a retire while the join is out gives the
        // join back: the service leaves the lobby that a late answer makes, and nobody of this player joins the match.
        private void BeginArrangedJoin()
        {
            if (_handoff is not { } handoff)
            {
                End(QuickMatchResult.Of(QuickMatchEnd.MatchJoinUnproven));
                return;
            }

            var tuning = _context.Tuning;
            _stepEnds = Deadline.After(_context.Clock, tuning.ArrangedJoin);
            if (Role == QuickMatchRole.Owner)
            {
                PostEnvelope(SearchEnvelope.For(_attempt, EnvelopePhase.Matched, handoff.Premade), _stepEnds);
            }

            _lobbyRequest = _context.Services.Lobbies.JoinArranged(handoff.Reference, tuning.Capacity, _stepEnds);
            _madeLobbyRequests.Add(_lobbyRequest);
            MoveTo(GroupFlowPhase.JoiningArranged, FlowStep.JoiningArranged);
        }

        // The join answered. A lobby that it gave is this player's from here, also when the step ends now, and the end
        // gives it to the shared cleanup. A join that worked ends the hold on the matched ticket, and the move's one
        // budget starts. This player is ready for the loss of the old group's network from here, and then it posts its
        // marks and its mark that it is ready for the swap, in one checked update, because the join carries no marks.
        private void OnArrangedJoined(LobbyResult result)
        {
            var handoff = _handoff!;
            if (!result.Lobby.IsNone)
            {
                handoff.NoteLobby(result.Lobby);
            }

            if (result.Outcome.Failed || handoff.Lobby.IsNone || _stepEnds.HasPassed(_context.Clock))
            {
                End(HandoffStepEnd(FailureStatus(result.Outcome)));
                return;
            }

            _context.Services.Tickets.Release(handoff.Ticket);
            handoff.BeginHandoff(Deadline.After(_context.Clock, _context.Tuning.Handoff));
            _stepEnds = handoff.HandoffEnds;
            ObserveArrangedLobby(handoff);
            ReportMatchLobby();
            _lobbyRequest = _context.Services.Lobbies.Update(handoff.Lobby, handoff.HandoffMarks(), _stepEnds);
            _madeLobbyRequests.Add(_lobbyRequest);
            MoveTo(GroupFlowPhase.ArmingHandoff, FlowStep.PostingHandoffMark);
        }

        // The marks are in the match's lobby. From here,
        // this player waits only for its own group and the lobby's owner.
        private void OnHandoffMarked(PlatformResult outcome)
        {
            if (outcome.Failed || _stepEnds.HasPassed(_context.Clock))
            {
                End(HandoffStepEnd(FailureStatus(outcome)));
                return;
            }

            MoveTo(GroupFlowPhase.ArmingHandoff, FlowStep.AwaitingPremade);
            if (!HasEnded)
            {
                ActOnPremade(_handoff!);
            }
        }

        // Reads the match's lobby for this player's own group, and acts on the verdict.
        // A final verdict ends the Quick Match. A group that is still on its way is waited for, on the move's budget,
        // and each change of the lobby reads it again. A ready group lets the move go on from where it waited.
        private void ActOnPremade(ArrangedHandoff handoff)
        {
            var verdict = JudgePremade(handoff);
            if (verdict == PremadeVerdict.Waiting)
            {
                if (_step != FlowStep.AwaitingPremade)
                {
                    MoveTo(Phase, FlowStep.AwaitingPremade);
                }

                return;
            }

            if (verdict != PremadeVerdict.Ready)
            {
                End(QuickMatchResult.Of(ArrangedHandoff.EndOf(verdict)));
                return;
            }

            ContinueAfterPremade(handoff);
        }

        // The verdict on the latest view of the match's lobby, which the move takes in first.
        // The diagnostics get the verdict, and why the move still waits.
        private PremadeVerdict JudgePremade(ArrangedHandoff handoff)
        {
            PremadeVerdict verdict;
            MoveWait wait;
            if (_context.Services.Lobbies.TryRead(handoff.Lobby, out var lobby))
            {
                handoff.Observe(lobby);
                verdict = handoff.Judge(lobby, _context.Tuning, out wait);
            }
            else
            {
                verdict = handoff.Judge(null, _context.Tuning, out wait);
            }

            ReportVerdict(MoveJudge.Premade, verdict.ToString(), wait);
            return verdict;
        }

        private void ObserveArrangedLobby(ArrangedHandoff handoff)
        {
            if (_context.Services.Lobbies.TryRead(handoff.Lobby, out var lobby))
            {
                handoff.Observe(lobby);
            }
        }

        // The group is ready, so the move goes on from where it waited: the swap begins; the match's network is
        // made or joined; the owner's network, which it made already, opens; or a guest waits for its admission.
        private void ContinueAfterPremade(ArrangedHandoff handoff)
        {
            switch (Phase)
            {
                case GroupFlowPhase.ArmingHandoff:
                    BeginSwitch(handoff);
                    break;
                case GroupFlowPhase.SwitchingTransport when _network is null:
                    BeginMatchNetwork(handoff);
                    break;
                case GroupFlowPhase.SwitchingTransport:
                    OpenMatchNetwork(handoff);
                    break;
                case GroupFlowPhase.AdmittingCohort:
                    AwaitAdmission(handoff);
                    break;
            }
        }

        // The swap begins with the old group's network. This player stops reading it,
        // and leaves it. Only a confirmed leave counts: the match's network is never
        // made or joined on the guess that a failed or unanswered leave worked.
        private void BeginSwitch(ArrangedHandoff handoff)
        {
            DetachNetwork();
            _networkRequest = _context.Services.Networks.Leave(_groupLobby, handoff.HandoffEnds);
            _madeNetworkRequests.Add(_networkRequest);
            MoveTo(GroupFlowPhase.SwitchingTransport, FlowStep.LeavingOldNetwork);
        }

        // The old group's network is left. The group is read again before anything new is made.
        private void OnOldNetworkLeft(PlatformResult outcome)
        {
            if (outcome.Failed || _stepEnds.HasPassed(_context.Clock))
            {
                End(HandoffStepEnd(FailureStatus(outcome)));
                return;
            }

            ActOnPremade(_handoff!);
        }

        // The owner of the match's lobby makes the match's network, on its own part of the move's budget:
        // at most the owner's budget for the network, and never past the move's.
        // Each other player joins that network once the owner publishes it, on what is left of the move's budget.
        private void BeginMatchNetwork(ArrangedHandoff handoff)
        {
            var networks = _context.Services.Networks;
            var clock = _context.Clock;
            if (handoff.IsArrangedOwner)
            {
                var left = handoff.HandoffEnds.Remaining(clock);
                _stepEnds =
                    Deadline.After(clock, _context.Tuning.OwnerNetwork < left ? _context.Tuning.OwnerNetwork : left);
                _networkRequest = networks.PrepareHost(handoff.Lobby, LobbyControls.NetworkInvitationId, _stepEnds);
                _madeNetworkRequests.Add(_networkRequest);
                MoveTo(GroupFlowPhase.SwitchingTransport, FlowStep.PreparingMatchNetwork);
                return;
            }

            _networkRequest = networks.Join(handoff.Lobby, LobbyControls.NetworkInvitationId, handoff.HandoffEnds);
            _madeNetworkRequests.Add(_networkRequest);
            MoveTo(GroupFlowPhase.SwitchingTransport, FlowStep.JoiningMatchNetwork);
        }

        // The owner's network is made. The group is read again, because the lobby kept moving while the network was
        // made. Nobody can reach the network before its descriptor is published, so it can wait for the group here.
        private void OnMatchNetworkPrepared(NetworkResult result)
        {
            if (result.Outcome.Failed || _stepEnds.HasPassed(_context.Clock))
            {
                End(HandoffStepEnd(FailureStatus(result.Outcome)));
                return;
            }

            if (result.Transport is null)
            {
                End(QuickMatchResult.ServiceFailed(PlatformStatus.Failed));
                return;
            }

            var handoff = _handoff!;
            AttachNetwork(NewMatchNetwork(result.Transport));
            BeginPlaySession(handoff);
            _stepEnds = handoff.HandoffEnds;
            ActOnPremade(handoff);
        }

        // The owner's network becomes the match's session. It takes players at once, and its descriptor goes out last,
        // with the round's control and the kind of a matched lobby, in one checked update. The lobby stays open,
        // so players of the match who are still on their way can come in. Only the first start locks it.
        private void OpenMatchNetwork(ArrangedHandoff handoff)
        {
            _playOrigin = PlayOrigin.Matchmade;
            _network!.SetAcceptingJoins(true);
            _networkRequest =
                _context.Services.Networks.Publish(handoff.Lobby, handoff.Publication(), handoff.HandoffEnds);
            _madeNetworkRequests.Add(_networkRequest);
            MoveTo(GroupFlowPhase.AdmittingCohort, FlowStep.PublishingMatchNetwork);
        }

        // The match's network is published: the owner's place in the match is sure,
        // so it marks that it is done with its old group.
        private void OnMatchNetworkPublished(PlatformResult outcome)
        {
            if (outcome.Failed || _stepEnds.HasPassed(_context.Clock))
            {
                End(HandoffStepEnd(FailureStatus(outcome)));
                return;
            }

            BeginRetirement(_handoff!);
        }

        // A guest's network becomes its session in the same step as the join, because the host's messages
        // come right after, and a network taken on later would miss them. So the group is read once, at once.
        // A final verdict ends the move with nothing of the network used, and the shared cleanup leaves it.
        // A group that is still on its way is waited for before the admission.
        private void OnMatchNetworkJoined(NetworkResult result)
        {
            if (result.Outcome.Failed || _stepEnds.HasPassed(_context.Clock))
            {
                End(HandoffStepEnd(FailureStatus(result.Outcome)));
                return;
            }

            if (result.Transport is null)
            {
                End(QuickMatchResult.ServiceFailed(PlatformStatus.Failed));
                return;
            }

            var handoff = _handoff!;
            var verdict = JudgePremade(handoff);
            if (verdict != PremadeVerdict.Ready && verdict != PremadeVerdict.Waiting)
            {
                End(QuickMatchResult.Of(ArrangedHandoff.EndOf(verdict)));
                return;
            }

            _playOrigin = PlayOrigin.Matchmade;
            AttachNetwork(NewMatchNetwork(result.Transport));
            BeginPlaySession(handoff);
            if (verdict == PremadeVerdict.Waiting)
            {
                MoveTo(GroupFlowPhase.AdmittingCohort, FlowStep.AwaitingPremade);
                return;
            }

            AwaitAdmission(handoff);
        }

        // A guest waits until the host of the match's network admits it,
        // on what is left of the move's budget. The admission can have come already.
        private void AwaitAdmission(ArrangedHandoff handoff)
        {
            MoveTo(GroupFlowPhase.AdmittingCohort, FlowStep.AwaitingAdmission);
            if (!HasEnded && _network is { IsAdmitted: true })
            {
                BeginRetirement(handoff);
            }
        }

        // The host of the match's network admitted this guest.
        private void OnJoinAccepted()
        {
            if (HasEnded || _step != FlowStep.AwaitingAdmission || EndIfHandoffOverdue())
            {
                return;
            }

            BeginRetirement(_handoff!);
        }

        // The host of the match's network turned this guest away, with a reason.
        private void OnJoinRefused(JoinRefusal refusal)
        {
            if (HasEnded || _handoff is null || Phase != GroupFlowPhase.AdmittingCohort || EndIfHandoffOverdue())
            {
                return;
            }

            End(QuickMatchResult.Of(RefusalEnd(refusal.Reason)));
        }

        // How a refusal by the host of the match's network ends the Quick Match.
        // A reason that such a host never gives proves only that the match could not be joined.
        private static QuickMatchEnd RefusalEnd(JoinRefusalReason reason) => reason switch
        {
            JoinRefusalReason.MatchInProgress => QuickMatchEnd.MatchAlreadyStarted,
            JoinRefusalReason.MatchAlreadyStarted => QuickMatchEnd.MatchAlreadyStarted,
            JoinRefusalReason.SessionFull => QuickMatchEnd.MatchFull,
            JoinRefusalReason.ProtocolMismatch => QuickMatchEnd.MatchIncompatible,
            _ => QuickMatchEnd.MatchJoinUnproven,
        };

        // This player's place in the match is sure: its network is published, or the host admitted it.
        // It marks in the match's lobby that it is done with its old group, at once:
        // it left the old group's network at the swap, and from here it keeps the old group lobby unread
        // until the Quick Match ends, when the shared cleanup leaves it. The move leaves no lobby,
        // because a lobby's leave can stall every lobby notification of this player on an XBOX console while it
        // reads the match's lobby. The old group lobby's loss no longer ends the Quick Match from here.
        private void BeginRetirement(ArrangedHandoff handoff)
        {
            _keepsOldGroupLobby = true;
            _lobbyRequest =
                _context.Services.Lobbies.Update(handoff.Lobby, handoff.RetirementMark(), handoff.HandoffEnds);
            _madeLobbyRequests.Add(_lobbyRequest);
            MoveTo(GroupFlowPhase.AdmittingCohort, FlowStep.ReportingRetirement);
        }

        // The match's lobby shows that this player is done with its old group.
        // The first start comes next: the host of the match's network waits for its players
        // and chooses them, and each other player waits until it can follow that choice.
        private void OnRetirementReported(PlatformResult outcome)
        {
            if (outcome.Failed || _stepEnds.HasPassed(_context.Clock))
            {
                End(HandoffStepEnd(FailureStatus(outcome)));
                return;
            }

            if (_session!.IsHost)
            {
                MoveTo(GroupFlowPhase.AdmittingCohort, FlowStep.AwaitingPlayers);
                if (!HasEnded)
                {
                    TryChooseFirstMatch();
                }

                return;
            }

            MoveTo(GroupFlowPhase.AdmittingCohort, FlowStep.AwaitingFirstStart);
            if (!HasEnded)
            {
                TryFollowFirstStart();
            }
        }

        // A lobby changed during the move. The deadline comes first.
        // A change of the match's lobby is taken in, and a wait for this player's own group reads it again.
        // Every other change waits for the step that reads it: the move reads the old group lobby no more.
        private void OnHandoffLobbyChanged(ArrangedHandoff handoff, LobbyHandle lobby)
        {
            if (EndIfHandoffOverdue())
            {
                return;
            }

            if (lobby == handoff.Lobby && _step == FlowStep.AwaitingPremade)
            {
                ActOnPremade(handoff);
            }
            else if (lobby == handoff.Lobby)
            {
                ObserveArrangedLobby(handoff);
                PublishView();
            }
        }

        // The tick of the move. Every step checks its deadline.
        // The first start after the move has its own tick (TickPlay).
        private void TickHandoff() => EndIfHandoffOverdue();

        // A step of the move whose deadline passed, while its work is in flight or while it waits.
        // The tick and every input of the move check it first, so an answer, a change or a message that comes after the
        // deadline and before the next tick starts nothing. The end comes once, as the step's own time-out. A host's
        // start that reached a waiting player, and whose commit's budget passed, comes first. True when the flow ended.
        private bool EndIfHandoffOverdue()
        {
            if (EndIfStartHeldTooLong())
            {
                return true;
            }

            if (_handoff is null || !HasHandoffDeadline(_step) || !_stepEnds.HasPassed(_context.Clock))
            {
                return false;
            }

            End(HandoffStepEnd(PlatformStatus.TimedOut));
            return true;
        }

        // The steps of the move that have a deadline:
        // every step after the found match but the last, which ends at the next tick.
        private static bool HasHandoffDeadline(FlowStep step)
            => step == FlowStep.JoiningArranged
                || step == FlowStep.PostingHandoffMark
                || step == FlowStep.AwaitingPremade
                || step == FlowStep.LeavingOldNetwork
                || step == FlowStep.PreparingMatchNetwork
                || step == FlowStep.JoiningMatchNetwork
                || step == FlowStep.PublishingMatchNetwork
                || step == FlowStep.AwaitingAdmission
                || step == FlowStep.ReportingRetirement;

        // How a step of the move ends when its answer failed or came late, or when its deadline passed;
        // a late answer counts as a time-out. A join that failed or timed out proves nothing about why: the match can
        // have started without this player. A wait for this player's own group that runs out means that the group
        // did not arrive in time. The leave of the old group's network, and the mark that this player is done with
        // its old group, have words of their own. Every other step ends with the words of the failed call's status.
        private QuickMatchResult HandoffStepEnd(PlatformStatus status) => _step switch
        {
            FlowStep.JoiningArranged when status == PlatformStatus.TimedOut
                || status == PlatformStatus.Failed
                || status == PlatformStatus.NetworkFailure
                => QuickMatchResult.Of(QuickMatchEnd.MatchJoinUnproven),
            FlowStep.AwaitingPremade => QuickMatchResult.Of(QuickMatchEnd.MatchLate),
            FlowStep.LeavingOldNetwork => QuickMatchResult.Of(QuickMatchEnd.OldNetworkNotLeft),
            FlowStep.ReportingRetirement => QuickMatchResult.Of(QuickMatchEnd.GroupNotRetired),
            _ => QuickMatchResult.ServiceFailed(status),
        };

        // The match network of a network that the move made or joined, with the owner's rules
        // for the choices of each player and the play session's rules for each newcomer.
        private PartyMatchNetwork NewMatchNetwork(IMatchTransport transport)
        {
            var setup = _context.Setup;
            return new PartyMatchNetwork(
                transport,
                setup.NewLocalPlayer(),
                setup.BuildId,
                setup.GameMode,
                setup.Diagnostics,
                this,
                _newcomers);
        }
    }
}
