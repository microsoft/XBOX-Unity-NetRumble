// The events of the lobby service and the network that a Quick Match follows.
// Ported from Godot NetRumble matchmaking_flow.gd and net_manager.gd.
#nullable enable

using System.Collections.Generic;
using NetRumble.Core.Net;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    internal sealed partial class QuickMatchFlow
    {
        private void OnLobbyChanged(LobbyHandle lobby)
        {
            if (!HasEnded && !lobby.IsNone && IsMatchLobby(lobby))
            {
                ReportMatchLobby();
            }

            // The play lobby, once this player holds the match's network:
            // in every step but the wait for its own group, which the move judges by itself.
            if (!HasEnded
                && !lobby.IsNone
                && _session is { } session
                && lobby == session.Lobby
                && _step != FlowStep.AwaitingPremade)
            {
                OnPlayLobbyChanged(session);
                return;
            }

            if (!HasEnded && !lobby.IsNone && _handoff is { } handoff)
            {
                OnHandoffLobbyChanged(handoff, lobby);
                return;
            }

            if (HasEnded || lobby.IsNone || lobby != _groupLobby)
            {
                return;
            }

            if (Role == QuickMatchRole.Owner)
            {
                OnGroupChanged();
            }
            else
            {
                ReconcileGroupLobby();
            }
        }

        // The group lobby, the match's lobby during the move into the match, or the play lobby, is lost.
        // A lobby that this player leaves is never reported lost, and neither is the old group lobby that the
        // move keeps until the end. During the move and the play session, a deadline that passed comes first.
        private void OnLobbyLost(LobbyHandle lobby)
        {
            if (HasEnded
                || lobby.IsNone
                || !IsHeldLobby(lobby)
                || (_keepsOldGroupLobby && lobby == _groupLobby)
                || EndIfHandoffOverdue()
                || EndIfPlayOverdue())
            {
                return;
            }

            End(QuickMatchResult.Of(QuickMatchEnd.LobbyLost));
        }

        private bool IsHeldLobby(LobbyHandle lobby)
            => lobby == _groupLobby
                || lobby == (_handoff?.Lobby ?? LobbyHandle.None)
                || lobby == (_session?.Lobby ?? LobbyHandle.None);

        private static void AddHeldLobby(List<LobbyHandle> lobbies, LobbyHandle lobby)
        {
            if (!lobby.IsNone)
            {
                lobbies.Add(lobby);
            }
        }

        // The host of the play session reads its start rules;
        // the owner of the group reads its group. The chat follows the players.
        private void OnRosterChanged()
        {
            if (!HasEnded)
            {
                RosterChanged?.Invoke();
            }

            if (!HasEnded && _session is { IsHost: true })
            {
                OnPlayRosterChanged();
                return;
            }

            if (!HasEnded && Role == QuickMatchRole.Owner)
            {
                OnGroupChanged();
            }
        }

        // The host's admission opened or closed: on the host its own, on a guest the host's that its network mirrors.
        // The view reads it again, so the player's activity stops or starts its offer at once, as Godot's guest does.
        private void OnJoinAdmissionChanged(bool open)
        {
            if (!HasEnded)
            {
                PublishView();
            }
        }

        // The network can seat a later player under the same peer, so that player's first request and
        // acknowledgement must start fresh. The host of a play session reads the departure against its first start.
        private void OnPlayerLeft(int peerId)
        {
            _answeredRequests.Remove(peerId);
            _heldRequests.Remove(peerId);
            _gatheringAcks.Remove(peerId);
            _heldAttempts.Remove(peerId);
            if (!HasEnded && _session is { IsHost: true })
            {
                OnPlayPeerLeft(peerId);
            }
        }

        // The owner's own network is lost; for a guest, the host of the group left or cannot be reached. Once this
        // player is ready for the swap, the old group's network going away is expected: this player stops reading it,
        // and the move goes on. The match's network lost before the match began ends the Quick Match: for its host as
        // its own network's loss, and for each other player as the match's host gone. Once a match ran, each other
        // player reads it as a closed match. During the move and the play session, a deadline that passed comes first.
        private void OnConnectionLost(ConnectionEnd connectionEnd)
        {
            if (HasEnded || EndIfHandoffOverdue() || EndIfPlayOverdue())
            {
                return;
            }

            if (Phase == GroupFlowPhase.ArmingHandoff)
            {
                DetachNetwork();
                return;
            }

            if (_session is { } session
                && (Phase == GroupFlowPhase.CommittingStart
                    || Phase == GroupFlowPhase.Gameplay
                    || Phase == GroupFlowPhase.RematchGathering))
            {
                End(session.IsHost
                    ? QuickMatchResult.ServiceFailed(PlatformStatus.NetworkFailure)
                    : QuickMatchResult.Of(
                        Phase == GroupFlowPhase.CommittingStart
                            ? QuickMatchEnd.MatchHostLeftBeforeStart
                            : QuickMatchEnd.MatchHostLeft));
                return;
            }

            if (_handoff is { } handoff
                && (Phase == GroupFlowPhase.SwitchingTransport || Phase == GroupFlowPhase.AdmittingCohort))
            {
                End(handoff.IsArrangedOwner
                    ? QuickMatchResult.ServiceFailed(PlatformStatus.NetworkFailure)
                    : QuickMatchResult.Of(QuickMatchEnd.MatchHostLeftBeforeStart));
                return;
            }

            End(Role == QuickMatchRole.Owner
                ? QuickMatchResult.ServiceFailed(PlatformStatus.NetworkFailure)
                : QuickMatchResult.Of(QuickMatchEnd.GroupHostLeft));
        }
    }
}
