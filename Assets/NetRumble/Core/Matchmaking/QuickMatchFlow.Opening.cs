// The owner opens a Quick Match group: the group lobby, its Party network and its phase.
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
        private void OnLobbyRequestCompleted(RequestId request, LobbyResult result)
        {
            if (HasEnded || request != _lobbyRequest)
            {
                return;
            }

            _lobbyRequest = RequestId.None;
            if (EndIfStartHeldTooLong())
            {
                return;
            }

            switch (_step)
            {
                case FlowStep.CreatingLobby:
                    OnGroupLobbyCreated(result);
                    break;
                case FlowStep.PostingEnvelope:
                    OnFreezePosted(result.Outcome);
                    break;
                case FlowStep.Locking:
                    OnGroupLobbyLocked(result.Outcome);
                    break;
                case FlowStep.Switching:
                    OnPrivateSwitched(result.Outcome);
                    break;
                case FlowStep.PublishingTicket:
                    OnTicketPublished(result.Outcome);
                    break;
                case FlowStep.PostingGathering:
                    OnGatheringPosted(result.Outcome);
                    break;
                case FlowStep.Unlocking:
                    OnGroupLobbyUnlocked(result.Outcome);
                    break;
                case FlowStep.JoiningArranged:
                    OnArrangedJoined(result);
                    break;
                case FlowStep.PostingHandoffMark:
                    OnHandoffMarked(result.Outcome);
                    break;
                case FlowStep.ReportingRetirement:
                    OnRetirementReported(result.Outcome);
                    break;
                case FlowStep.LockingMatch:
                    OnMatchLocked(result.Outcome);
                    break;
                case FlowStep.PublishingChoice:
                    OnChoicePublished(result.Outcome);
                    break;
                case FlowStep.Reopening:
                    OnRoundReopened(result.Outcome);
                    break;
                case FlowStep.UnlockingRound:
                    OnRoundUnlocked(result.Outcome);
                    break;
                case FlowStep.Closing:
                    OnRoundClosed(result.Outcome);
                    break;
                case FlowStep.LockingRound:
                    OnRoundLocked(result.Outcome);
                    break;
            }
        }

        private void OnGroupLobbyCreated(LobbyResult result)
        {
            // A lobby that the service made is the flow's from here, also when the entry ends now.
            _groupLobby = result.Lobby;
            if (EntryEnd(result.Outcome) is { } end)
            {
                End(end);
                return;
            }

            _networkRequest =
                _context.Services.Networks.PrepareHost(_groupLobby, LobbyControls.NetworkInvitationId, _stepEnds);
            _madeNetworkRequests.Add(_networkRequest);
            MoveTo(GroupFlowPhase.CreatingStaging, FlowStep.PreparingNetwork);
        }

        private void OnNetworkRequestCompleted(RequestId request, NetworkResult result)
        {
            if (HasEnded || request != _networkRequest)
            {
                return;
            }

            _networkRequest = RequestId.None;
            if (EndIfStartHeldTooLong())
            {
                return;
            }

            switch (_step)
            {
                case FlowStep.PreparingNetwork:
                    OnNetworkPrepared(result);
                    break;
                case FlowStep.Publishing:
                    OnNetworkPublished(result);
                    break;
                case FlowStep.LeavingOldNetwork:
                    OnOldNetworkLeft(result.Outcome);
                    break;
                case FlowStep.PreparingMatchNetwork:
                    OnMatchNetworkPrepared(result);
                    break;
                case FlowStep.JoiningMatchNetwork:
                    OnMatchNetworkJoined(result);
                    break;
                case FlowStep.PublishingMatchNetwork:
                    OnMatchNetworkPublished(result.Outcome);
                    break;
            }
        }

        // The network opens to players at once, before its descriptor is in the lobby, so the first player
        // who can find it is admitted. The owner's rules go with it: no member's Ready counts before the
        // member acknowledged the current attempt, and a frozen group keeps each member's Ready and look.
        private void OnNetworkPrepared(NetworkResult result)
        {
            if (EntryEnd(result.Outcome) is { } end)
            {
                End(end);
                return;
            }

            if (result.Transport is null)
            {
                End(QuickMatchResult.ServiceFailed(PlatformStatus.Failed));
                return;
            }

            var setup = _context.Setup;
            AttachNetwork(
                new PartyMatchNetwork(
                    result.Transport,
                    setup.NewLocalPlayer(),
                    setup.BuildId,
                    setup.GameMode,
                    setup.Diagnostics,
                    this,
                    _newcomers));
            _networkRequest = _context.Services.Networks.Publish(_groupLobby, GatheringPhase(), _stepEnds);
            _madeNetworkRequests.Add(_networkRequest);
            MoveTo(GroupFlowPhase.CreatingStaging, FlowStep.Publishing);
        }

        // A member that the network admitted before this answer is in the first attempt, attempt 0. Its request for the
        // owner's state waited, and the owner answers it now.
        private void OnNetworkPublished(NetworkResult result)
        {
            if (EntryEnd(result.Outcome) is { } end)
            {
                End(end);
                return;
            }

            _composition = GroupConsent.Compose(Roster());
            MoveTo(GroupFlowPhase.Gathering, FlowStep.Open);
            if (!HasEnded)
            {
                AnswerHeldRequests();
            }
        }

        // How an answer of the entry ends the entry: its budget passed,
        // also for an answer that worked; or the answer failed.
        private QuickMatchResult? EntryEnd(PlatformResult outcome)
        {
            if (_stepEnds.HasPassed(_context.Clock) || outcome.Status == PlatformStatus.TimedOut)
            {
                return QuickMatchResult.Of(QuickMatchEnd.EntryTimedOut);
            }

            return outcome.Failed ? QuickMatchResult.ServiceFailed(outcome.Status) : (QuickMatchResult?)null;
        }

        private static LobbyChange GatheringPhase() => new LobbyChange(
            null,
            Array.Empty<LobbyProperty>(),
            new[] { LobbyControls.PhaseProperty(SessionPhase.Gathering) },
            Array.Empty<LobbyEntry>());
    }
}
