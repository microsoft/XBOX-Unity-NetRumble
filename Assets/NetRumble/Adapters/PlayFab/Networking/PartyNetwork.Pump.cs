// What each pump checks: ended starts and leaves, the Party owner, the connectivity gate and the claims.

using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Networking
{
    public sealed partial class PartyNetwork
    {
        // Recognizes what ended a create or a join since the network last looked: its deadline or the game's cancel.
        // Then the network leaves with Canceled, the reason that matches the operation's final result.
        // It raises no event, so LeaveNetwork and Suspend use it too:
        // a leave or a suspend that follows a cancel keeps the reason Canceled.
        [HotPath]
        private void ApplyEndedStart(MonotonicTime now)
        {
            _operations.ExpireDeadlines(now);
            CheckEndedStart();
        }

        // ApplyEndedStart, then the ends that the network raises at once: a removal of the local player by the Party
        // owner, a network whose session ended, and a late leave. The pump calls it, and so does each state change,
        // before the network reads it. So an operation keeps the final result that it got first,
        // the network ends with the matching reason, and a later answer of Party finds the network leaving.
        [HotPath]
        private void ApplyPendingEnds(MonotonicTime now)
        {
            ApplyEndedStart(now);
            FollowOwnerRemoval();
            FollowOwnerSession();
            CheckLeaveDeadline(now);
        }

        // The Party owner removes the local player: at RemoveLocalPlayer, at a restart of the multiplayer services,
        // or after a failure of its own. Party destroys the local endpoint before it removes the player from
        // the network (Party.h, LocalUserRemoved), so the network leaves first, with the reason of the removal,
        // and the end of its endpoint is no loss. A create or a join that still runs ends with Canceled.
        [HotPath]
        private void FollowOwnerRemoval()
        {
            PartyNetworkState state = _state.Current;
            if ((state != PartyNetworkState.Connecting && state != PartyNetworkState.Connected)
                || _owner.State != PartyOwnerState.RemovingLocalPlayer)
            {
                return;
            }

            _log.Write(LogLevel.Info, OwnerRemovesPlayerMessage);
            StartLeave(NetworkEndReason.LocalPlayerRemoved, KitResult.Failure(KitErrorCode.Canceled));
        }

        // When the Party owner's session ended without a state change that the network read,
        // for example after the owner's cleanup, the network ends without a call to Party: Party's cleanup
        // reclaimed the network, and the network cleared its custom context first (ReleasePartyContexts).
        // The warning tells only of an end with no reason yet; a suspend or a leave chose its reason before.
        [HotPath]
        private void FollowOwnerSession()
        {
            if (_network is null || IsSessionAlive())
            {
                return;
            }

            if (!_endChosen)
            {
                _log.Write(LogLevel.Warning, SessionEndedMessage);
            }

            EndNetwork(NetworkEndReason.LocalPlayerRemoved, KitResult.Failure(KitErrorCode.Canceled));
        }

        // A create or a join whose operation ended by a cancel or by its deadline ends the network with Canceled,
        // the reason that matches the operation's final result. The operation keeps that result.
        [HotPath]
        private void CheckEndedStart()
        {
            if (_state.Current == PartyNetworkState.Connecting && !_operations.IsRunning(_startOperation))
            {
                StartLeave(NetworkEndReason.Canceled, KitResult.Failure(KitErrorCode.Canceled));
            }
        }

        // Ends a leave that Party did not finish in time, and a network that the network drops at once.
        [HotPath]
        private void CheckLeaveDeadline(MonotonicTime now)
        {
            if (_state.Current != PartyNetworkState.Leaving || now < _leaveDeadline)
            {
                return;
            }

            if (!_endsAtNextPump)
            {
                _log.Write(LogLevel.Warning, LeaveTimedOutMessage);
            }

            EndNetwork(_endReason, KitResult.Failure(KitErrorCode.TimedOut));
        }

        // Reads the gate once a second while a network starts or runs.
        // When the device stays offline for the grace period, the network ends. The gate is read once
        // more at the end of the grace period, so a device that came back in time keeps its network.
        [HotPath]
        private void CheckConnectivity(MonotonicTime now)
        {
            PartyNetworkState state = _state.Current;
            if ((state != PartyNetworkState.Connecting && state != PartyNetworkState.Connected)
                || now < _nextConnectivityCheck)
            {
                return;
            }

            _connectivity = _connectivityGate.ReadStatus();
            if (!ConnectivityGate.IsOffline(_connectivity))
            {
                if (_offline)
                {
                    _offline = false;
                    _log.Write(LogLevel.Info, OnlineAgainMessage);
                }

                _nextConnectivityCheck = now + ConnectivityCheckInterval;
                return;
            }

            if (!_offline)
            {
                _offline = true;
                _offlineSince = now;
                _log.Write(LogLevel.Warning, OfflineMessage);
            }

            MonotonicTime graceEnd = _offlineSince + _settings.OfflineGracePeriod;
            if (now >= graceEnd)
            {
                _log.Write(LogLevel.Warning, ConnectivityLostMessage);
                DropNetwork(NetworkEndReason.ConnectivityLost, KitResult.Failure(KitErrorCode.Offline));
                return;
            }

            MonotonicTime next = now + ConnectivityCheckInterval;
            _nextConnectivityCheck = next < graceEnd ? next : graceEnd;
        }

        // Sends the claim of the local player's Xbox user ID once to each player, reliably and in order.
        // The Party owner of the other player checks the claim before its chat rules trust it.
        // Without an Xbox player, there is no claim.
        [HotPath]
        private void SendPendingClaims()
        {
            if (_state.Current != PartyNetworkState.Connected || _localEndpoint is null)
            {
                return;
            }

            XboxUserId localXboxUserId = _owner.LocalXboxUserId;
            if (localXboxUserId.IsEmpty)
            {
                return;
            }

            for (int index = 0; index < _players.Count; index++)
            {
                RemoteNetworkPlayer player = _players.At(index);
                if (player.ClaimSent)
                {
                    continue;
                }

                NetworkMessageFrame.WriteXboxIdClaim(_sendBuffer, localXboxUserId);
                uint error = PartyNetworkCalls.SendMessage(
                    _localEndpoint,
                    player.Target,
                    PartyMessageDelivery.ReliableSequenced,
                    _queuing,
                    _sendBufferAddress,
                    NetworkMessageFrame.XboxIdClaimBytes);
                if (error != PartyCalls.Success)
                {
                    if (!_claimFailureLogged)
                    {
                        _claimFailureLogged = true;
                        _log.Write(
                            LogLevel.Warning,
                            ClaimFailedMessage,
                            KitResult.PartyFailure(KitErrorCode.SdkError, error, false));
                    }

                    return;
                }

                player.MarkClaimSent();
            }
        }
    }
}
