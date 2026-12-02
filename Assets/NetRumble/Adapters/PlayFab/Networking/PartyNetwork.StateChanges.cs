// The Party state changes of the network, which the Party owner hands on during its pump.

using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Networking
{
    public sealed partial class PartyNetwork
    {
        // Reads the state changes that the Party owner gives after its own handling, during the owner's pump.
        // Party's data is valid only during the owner's batch, so each handler copies what it keeps.
        [HotPath]
        private void OnStateChange(PARTY_STATE_CHANGE stateChange)
        {
            // The owner's pump comes before the network's pump, so the deadlines
            // and the game's cancels count here first. That can end the network.
            if (_network is not null)
            {
                ApplyPendingEnds(_clock.Now);
            }

            // The end of a create frees its tag, also after its network ended.
            PARTY_STATE_CHANGE_TYPE type = stateChange.StateChangeType;
            if (type == PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_CREATE_NEW_NETWORK_COMPLETED)
            {
                OnCreateNewNetworkCompleted((PARTY_CREATE_NEW_NETWORK_COMPLETED_STATE_CHANGE)stateChange);
                return;
            }

            if (_network is null)
            {
                return;
            }

            switch (type)
            {
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_CONNECT_TO_NETWORK_COMPLETED:
                    var connected = (PARTY_CONNECT_TO_NETWORK_COMPLETED_STATE_CHANGE)stateChange;
                    if (IsOurs(connected.network))
                    {
                        OnStartStepCompleted(connected.result, connected.errorDetail);
                    }

                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_AUTHENTICATE_LOCAL_USER_COMPLETED:
                    var authenticated = (PARTY_AUTHENTICATE_LOCAL_USER_COMPLETED_STATE_CHANGE)stateChange;
                    if (IsOurs(authenticated.network))
                    {
                        OnStartStepCompleted(authenticated.result, authenticated.errorDetail);
                    }

                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_CREATE_ENDPOINT_COMPLETED:
                    OnCreateEndpointCompleted((PARTY_CREATE_ENDPOINT_COMPLETED_STATE_CHANGE)stateChange);
                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_ENDPOINT_CREATED:
                    var endpointCreated = (PARTY_ENDPOINT_CREATED_STATE_CHANGE)stateChange;
                    if (IsOurs(endpointCreated.network))
                    {
                        OnEndpointCreated(endpointCreated.endpoint);
                    }

                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_ENDPOINT_DESTROYED:
                    OnEndpointDestroyed((PARTY_ENDPOINT_DESTROYED_STATE_CHANGE)stateChange);
                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_ENDPOINT_MESSAGE_RECEIVED:
                    OnMessageReceived((PARTY_ENDPOINT_MESSAGE_RECEIVED_STATE_CHANGE)stateChange);
                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_LOCAL_USER_REMOVED:
                    OnLocalUserRemoved((PARTY_LOCAL_USER_REMOVED_STATE_CHANGE)stateChange);
                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_NETWORK_DESCRIPTOR_CHANGED:
                    var descriptorChanged = (PARTY_NETWORK_DESCRIPTOR_CHANGED_STATE_CHANGE)stateChange;
                    if (IsOurs(descriptorChanged.network))
                    {
                        OnDescriptorChanged();
                    }

                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_NETWORK_DESTROYED:
                    OnNetworkDestroyed((PARTY_NETWORK_DESTROYED_STATE_CHANGE)stateChange);
                    break;
            }
        }

        // Party ended a create that it accepted: its tag is free again.
        // The result counts only when the create belongs to the network that runs.
        [HotPath]
        private void OnCreateNewNetworkCompleted(PARTY_CREATE_NEW_NETWORK_COMPLETED_STATE_CHANGE created)
        {
            if (created.asyncIdentifier is not NetworkTag tag)
            {
                return;
            }

            tag.EndCreate();
            if (ReferenceEquals(tag, _tag))
            {
                OnStartStepCompleted(created.result, created.errorDetail);
            }
        }

        // A failed step of a create or a join ends the network. Party's result says whether a later try may help.
        [HotPath]
        private void OnStartStepCompleted(PARTY_STATE_CHANGE_RESULT result, uint errorDetail)
        {
            if (result == PARTY_STATE_CHANGE_RESULT.PARTY_STATE_CHANGE_RESULT_SUCCEEDED)
            {
                return;
            }

            KitResult failure = PartyStateChangeResults.ToFailure(result, errorDetail);
            if (!_endChosen)
            {
                _log.Write(LogLevel.Warning, StartStepFailedMessage, failure);
            }

            StartLeave(NetworkEndReason.Failed, failure);
        }

        // The local endpoint is ready, so the local player can send: the network is connected.
        [HotPath]
        private void OnCreateEndpointCompleted(PARTY_CREATE_ENDPOINT_COMPLETED_STATE_CHANGE completed)
        {
            if (!IsOurs(completed.network))
            {
                return;
            }

            if (completed.result != PARTY_STATE_CHANGE_RESULT.PARTY_STATE_CHANGE_RESULT_SUCCEEDED)
            {
                OnStartStepCompleted(completed.result, completed.errorDetail);
                return;
            }

            if (_state.Current != PartyNetworkState.Connecting)
            {
                return;
            }

            // A network that the local player created gets the descriptor to share here.
            // The connection waited for the create, so Party can serialize the descriptor now (Party.h,
            // GetNetworkDescriptor). Without it, no player can join, so the create fails.
            if (_descriptor.IsEmpty)
            {
                KitResult read = ReadNetworkDescriptor(out _descriptor);
                if (read.Failed)
                {
                    _log.Write(LogLevel.Warning, CreatedDescriptorUnreadableMessage, read);
                    StartLeave(NetworkEndReason.Failed, read);
                    return;
                }
            }

            _localEndpoint = completed.localEndpoint;
            _localPeerId = PartyNetworkCalls.GetUniqueIdentifier(_localEndpoint, out ushort localPeerId)
                == PartyCalls.Success
                ? localPeerId
                : NoPeerId;
            MoveTo(PartyNetworkState.Connected);
            KitResult started = _operations.Complete(_startOperation, KitResult.Success);
            _startOperation = default;
            if (started.Failed)
            {
                // A guard: the check before each state change ends a canceled or
                // late create or join first, so its operation still runs here.
                StartLeave(NetworkEndReason.Canceled, KitResult.Failure(KitErrorCode.Canceled));
                return;
            }

            AnnouncePlayers();
        }

        // Tells the listeners about each player who was in the network before it was connected.
        // A listener may leave the network, and the loop stops then.
        [HotPath]
        private void AnnouncePlayers()
        {
            for (int index = 0; index < _players.Count && _state.Current == PartyNetworkState.Connected; index++)
            {
                RemoteNetworkPlayer player = _players.At(index);
                if (!player.Announced)
                {
                    Announce(player);
                }
            }
        }

        [HotPath]
        private void Announce(RemoteNetworkPlayer player)
        {
            player.MarkAnnounced();
            _listeners.Raise(new PlayerJoinedEvent(player.ToNetworkPlayer()));
        }

        // Tracks a remote player whose endpoint appeared. The listeners hear of the player when the network is
        // connected. The SDK makes a new string for the entity ID, so the network reads it once for each player.
        [HotPath]
        private void OnEndpointCreated(PARTY_ENDPOINT_HANDLE endpoint)
        {
            uint error = PartyNetworkCalls.IsLocal(endpoint, out bool isLocal);
            if (error == PartyCalls.Success && isLocal)
            {
                return;
            }

            ushort peerId = 0;
            string entityIdText = null;
            if (error == PartyCalls.Success)
            {
                error = PartyNetworkCalls.GetUniqueIdentifier(endpoint, out peerId);
            }

            if (error == PartyCalls.Success)
            {
                error = PartyNetworkCalls.GetEntityId(endpoint, out entityIdText);
            }

            if (error != PartyCalls.Success)
            {
                _log.Write(
                    LogLevel.Warning,
                    RemoteEndpointUnreadableMessage,
                    KitResult.PartyFailure(KitErrorCode.SdkError, error, false));
                return;
            }

            KitResult parsed = EntityId.FromText(entityIdText, out EntityId entity);
            if (parsed.Failed)
            {
                _log.Write(LogLevel.Warning, RemoteEndpointUnreadableMessage, parsed);
                return;
            }

            KitResult added = _players.Add(endpoint, entity, peerId, out RemoteNetworkPlayer player);
            if (added.Failed)
            {
                _log.Write(LogLevel.Warning, RemotePlayersFullMessage, added);
                return;
            }

            if (_state.Current == PartyNetworkState.Connected)
            {
                Announce(player);
            }
        }

        // The destroyed endpoint stays valid only until the owner finishes its batch,
        // so the network drops each reference to it here.
        [HotPath]
        private void OnEndpointDestroyed(PARTY_ENDPOINT_DESTROYED_STATE_CHANGE destroyed)
        {
            if (!IsOurs(destroyed.network))
            {
                return;
            }

            PARTY_ENDPOINT_HANDLE endpoint = destroyed.endpoint;
            uint error = PartyNetworkCalls.IsLocal(endpoint, out bool isLocal);
            if (error == PartyCalls.Success && isLocal)
            {
                OnLocalEndpointDestroyed(destroyed.reason, destroyed.errorDetail);
                return;
            }

            ushort peerId = 0;
            if (error == PartyCalls.Success)
            {
                error = PartyNetworkCalls.GetUniqueIdentifier(endpoint, out peerId);
            }

            RemoteNetworkPlayer player = error == PartyCalls.Success ? _players.Find(peerId) : null;
            if (player is null)
            {
                return;
            }

            bool wasAnnounced = player.Announced && _state.Current == PartyNetworkState.Connected;
            NetworkPlayer left = player.ToNetworkPlayer();
            _players.Remove(player);
            if (wasAnnounced)
            {
                _listeners.Raise(new PlayerLeftEvent(left));
            }
        }

        // Without its local endpoint, the local player cannot send, so the network ends. Party destroys the endpoint
        // when the local player leaves or is removed, and when the connection to the relay breaks (Party.h,
        // PartyDestroyedReason). When the Party owner removes the local player, the network leaves before
        // it reads this change (FollowOwnerRemoval), so only an end that the owner did not ask for warns.
        [HotPath]
        private void OnLocalEndpointDestroyed(PARTY_DESTROYED_REASON reason, uint errorDetail)
        {
            _localEndpoint = null;
            PartyNetworkState state = _state.Current;
            if (state != PartyNetworkState.Connecting && state != PartyNetworkState.Connected)
            {
                return;
            }

            KitResult failure = KitResult.PartyFailure(
                KitErrorCode.SdkError,
                errorDetail,
                reason == PARTY_DESTROYED_REASON.PARTY_DESTROYED_REASON_DISCONNECTED);
            if (!_endChosen)
            {
                _hasPartyEndFailure = true;
                _partyEndFailure = failure;
            }

            _log.Write(LogLevel.Warning, LocalEndpointLostMessage, failure);
            StartLeave(ToEndReason(reason, NetworkEndReason.LocalPlayerRemoved), failure);
        }

        // Party removes the local player from each network before it destroys the local user (Party.h,
        // LocalUserRemoved). The Party owner cleans Party up after the destroy,
        // so the network ends at once, while Party's handle of the network is valid.
        [HotPath]
        private void OnLocalUserRemoved(PARTY_LOCAL_USER_REMOVED_STATE_CHANGE removed)
        {
            if (removed.removedReason
                != PARTY_LOCAL_USER_REMOVED_REASON.PARTY_LOCAL_USER_REMOVED_REASON_DESTROY_LOCAL_USER
                || !IsOurs(removed.network))
            {
                return;
            }

            _log.Write(LogLevel.Info, LocalPlayerRemovedMessage);
            EndNetwork(NetworkEndReason.LocalPlayerRemoved, KitResult.Failure(KitErrorCode.Canceled));
        }

        // Party moved the network to another server, so its descriptor changed (Party.h, NetworkDescriptorChanged).
        [HotPath]
        private void OnDescriptorChanged()
        {
            PartyNetworkState state = _state.Current;
            if (state != PartyNetworkState.Connecting && state != PartyNetworkState.Connected)
            {
                return;
            }

            KitResult read = ReadNetworkDescriptor(out NetworkDescriptor descriptor);
            if (read.Failed)
            {
                _log.Write(LogLevel.Warning, DescriptorUnreadableMessage, read);
                return;
            }

            _descriptor = descriptor;
            _listeners.Raise(new DescriptorChangedEvent());
        }

        // Party destroyed the network: after the leave,
        // or because it lost the network. The network ends for the game here.
        [HotPath]
        private void OnNetworkDestroyed(PARTY_NETWORK_DESTROYED_STATE_CHANGE destroyed)
        {
            if (!IsOurs(destroyed.network))
            {
                return;
            }

            KitResult failure = KitResult.PartyFailure(
                KitErrorCode.SdkError,
                destroyed.errorDetail,
                destroyed.reason == PARTY_DESTROYED_REASON.PARTY_DESTROYED_REASON_DISCONNECTED);
            if (!_endChosen)
            {
                _hasPartyEndFailure = true;
                _partyEndFailure = failure;
                _log.Write(LogLevel.Warning, NetworkLostMessage, failure);
            }

            EndNetwork(ToEndReason(destroyed.reason, NetworkEndReason.Left), failure);
        }
    }
}
