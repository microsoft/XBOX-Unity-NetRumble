// The checks of each call, and the start of a network: its tag, descriptor and connection.

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Networking
{
    public sealed partial class PartyNetwork
    {
        private static StateMachine<PartyNetworkState> CreateStateMachine() =>
            new StateMachine<PartyNetworkState>(
                PartyNetworkState.NoNetwork,
                new StateTransition<PartyNetworkState>(PartyNetworkState.NoNetwork, PartyNetworkState.Connecting),
                new StateTransition<PartyNetworkState>(PartyNetworkState.Connecting, PartyNetworkState.Connected),
                new StateTransition<PartyNetworkState>(PartyNetworkState.Connecting, PartyNetworkState.Leaving),
                new StateTransition<PartyNetworkState>(PartyNetworkState.Connected, PartyNetworkState.Leaving),
                new StateTransition<PartyNetworkState>(PartyNetworkState.Connecting, PartyNetworkState.NoNetwork),
                new StateTransition<PartyNetworkState>(PartyNetworkState.Connected, PartyNetworkState.NoNetwork),
                new StateTransition<PartyNetworkState>(PartyNetworkState.Leaving, PartyNetworkState.NoNetwork),
                new StateTransition<PartyNetworkState>(PartyNetworkState.NoNetwork, PartyNetworkState.ShutDown),
                new StateTransition<PartyNetworkState>(PartyNetworkState.Connecting, PartyNetworkState.ShutDown),
                new StateTransition<PartyNetworkState>(PartyNetworkState.Connected, PartyNetworkState.ShutDown),
                new StateTransition<PartyNetworkState>(PartyNetworkState.Leaving, PartyNetworkState.ShutDown));

        // The reason of an end that Party reports. requested: the reason when Party destroyed the object on request.
        [HotPath]
        private static NetworkEndReason ToEndReason(PARTY_DESTROYED_REASON reason, NetworkEndReason requested)
        {
            switch (reason)
            {
                case PARTY_DESTROYED_REASON.PARTY_DESTROYED_REASON_REQUESTED:
                    return requested;
                case PARTY_DESTROYED_REASON.PARTY_DESTROYED_REASON_DEVICE_LOST_AUTHENTICATION:
                    return NetworkEndReason.LocalPlayerRemoved;
                case PARTY_DESTROYED_REASON.PARTY_DESTROYED_REASON_CREATION_FAILED:
                    return NetworkEndReason.Failed;
                default:
                    return NetworkEndReason.ConnectionLost;
            }
        }

        // The checks of a create or a join that need no state, in the order of their results.
        [HotPath]
        private KitResult CheckStart(string invitationId)
        {
            if (_shuttingDown || _state.Current == PartyNetworkState.ShutDown)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (invitationId is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (invitationId.Length > MaxInvitationIdLength)
            {
                return KitResult.Failure(KitErrorCode.TextTooLong);
            }

            if (invitationId.Length == 0)
            {
                return KitResult.Failure(KitErrorCode.InvalidText);
            }

            // Printable ASCII with no space: each character is one UTF-8 byte, so Party's limit in bytes holds.
            for (int index = 0; index < invitationId.Length; index++)
            {
                char character = invitationId[index];
                if (character <= ' ' || character > '~')
                {
                    return KitResult.Failure(KitErrorCode.InvalidText);
                }
            }

            return KitResult.Success;
        }

        // A create or a join needs no network, the local player ready in the Party owner,
        // and a device that the gate does not call offline. The chat connects the local chat control
        // when Party authenticates the local player, so the network refuses the earlier states.
        [HotPath]
        private KitResult CheckCanConnect()
        {
            if (_state.Current != PartyNetworkState.NoNetwork)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            PartyOwnerState ownerState = _owner.State;
            if (ownerState != PartyOwnerState.LocalPlayerReady)
            {
                return KitResult.Failure(KitErrorCode.InvalidState, 0, ownerState == PartyOwnerState.AddingLocalPlayer);
            }

            return _connectivityGate.CheckOnlinePlay();
        }

        [HotPath]
        private KitResult CheckCanSend(ReadOnlySpan<byte> bytes, PartyMessageDelivery delivery)
        {
            if (_shuttingDown || _state.Current == PartyNetworkState.ShutDown)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (bytes.Length == 0 || bytes.Length > _settings.MaxMessageBytes
                || delivery < PartyMessageDelivery.Unreliable || delivery > PartyMessageDelivery.ReliableSequenced)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            // A game's call between the Party owner's cleanup and the next pump of the network finds the session gone,
            // and the local endpoint with it.
            return _state.Current == PartyNetworkState.Connected && _localEndpoint is not null && IsSessionAlive()
                ? KitResult.Success
                : KitResult.Failure(KitErrorCode.InvalidState);
        }

        // targets: the reused array of one player, or null for every remote endpoint of the network.
        [HotPath]
        private KitResult SendNow(
            PARTY_ENDPOINT_HANDLE[] targets,
            ReadOnlySpan<byte> bytes,
            PartyMessageDelivery delivery)
        {
            _sendBuffer[0] = NetworkMessageFrame.GameMessage;
            bytes.CopyTo(new Span<byte>(_sendBuffer, NetworkMessageFrame.HeaderBytes, bytes.Length));
            uint error = PartyNetworkCalls.SendMessage(
                _localEndpoint,
                targets,
                delivery,
                _queuing,
                _sendBufferAddress,
                NetworkMessageFrame.HeaderBytes + bytes.Length);
            return error == PartyCalls.Success
                ? KitResult.Success
                : KitResult.PartyFailure(KitErrorCode.SdkError, error, false);
        }

        [HotPath]
        private MonotonicTime Deadline() => _clock.Now + _settings.OperationTimeout;

        // Starts the operation of a create or a join, with a tag that no unfinished create of this Party session holds.
        // So a late state change of an older network or create never matches the new network.
        [HotPath]
        private KitResult StartConnecting(out OperationHandle operation)
        {
            operation = default;
            NetworkTag tag = FindFreeTag();
            if (tag is null)
            {
                return KitResult.Failure(KitErrorCode.PoolFull);
            }

            KitResult started = _operations.Start(Deadline(), out operation);
            if (started.Succeeded)
            {
                _tag = tag;
            }

            return started;
        }

        // A tag is free when Party has reported the end of its create.
        // Party's cleanup ends the creates of a Party session without a report, so a create of an
        // earlier session does not hold its tag. No network runs here, so no network holds a tag.
        [HotPath]
        private NetworkTag FindFreeTag()
        {
            PARTY_HANDLE party = _owner.PartyHandle;
            for (int index = 0; index < _tags.Length; index++)
            {
                NetworkTag tag = _tags[index];
                if (!tag.IsCreating(party))
                {
                    return tag;
                }
            }

            return null;
        }

        // Keeps the text of Party's descriptor. The SDK makes a new string for it.
        [HotPath]
        private static KitResult ReadDescriptor(
            PARTY_NETWORK_DESCRIPTOR partyDescriptor,
            out NetworkDescriptor descriptor)
        {
            descriptor = default;
            uint error = PartyNetworkCalls.SerializeDescriptor(partyDescriptor, out string text);
            return error == PartyCalls.Success
                ? NetworkDescriptor.FromText(text, out descriptor)
                : KitResult.PartyFailure(KitErrorCode.SdkError, error, false);
        }

        // Reads the current descriptor of the network that runs. The SDK makes new objects and a new string for it.
        [HotPath]
        private KitResult ReadNetworkDescriptor(out NetworkDescriptor descriptor)
        {
            descriptor = default;
            uint error = PartyNetworkCalls.GetDescriptor(_network, out PARTY_NETWORK_DESCRIPTOR partyDescriptor);
            return error == PartyCalls.Success
                ? ReadDescriptor(partyDescriptor, out descriptor)
                : KitResult.PartyFailure(KitErrorCode.SdkError, error, false);
        }

        // Connects the local device to the network, and queues the authentication of the
        // local player and the creation of its endpoint. Party queues each call until the
        // call before it completes (Party.h, ConnectToNetwork and AuthenticateLocalUser).
        // When a call fails at once, the PlayFab adapter leaves the network again, and the command fails with no event.
        [HotPath]
        private KitResult Connect(PARTY_NETWORK_DESCRIPTOR descriptor, string invitationId)
        {
            uint error =
                PartyNetworkCalls.ConnectToNetwork(_owner.PartyHandle, descriptor, out PARTY_NETWORK_HANDLE network);
            if (error != PartyCalls.Success)
            {
                return KitResult.PartyFailure(KitErrorCode.SdkError, error, false);
            }

            _network = network;
            _sessionLocalUser = _owner.LocalUser;
            error = PartyNetworkCalls.SetCustomContext(network, _tag);
            if (error == PartyCalls.Success)
            {
                error = PartyNetworkCalls.AuthenticateLocalUser(network, _sessionLocalUser, invitationId);
            }

            if (error == PartyCalls.Success)
            {
                error = PartyNetworkCalls.CreateEndpoint(network, _sessionLocalUser, out _);
            }

            if (error == PartyCalls.Success)
            {
                return KitResult.Success;
            }

            KitResult failure = KitResult.PartyFailure(KitErrorCode.SdkError, error, false);
            _log.Write(LogLevel.Warning, StartAbandonedMessage, failure);
            ClearTag();
            _ = PartyNetworkCalls.LeaveNetwork(network);
            return failure;
        }

        // Gives the create or the join its result. A command that failed after its operation started
        // gives the game no handle, so its operation ends here, and the PlayFab adapter forgets the network.
        [HotPath]
        private KitResult FinishStart(KitResult outcome, ref OperationHandle operation)
        {
            if (outcome.Failed)
            {
                _ = _operations.Complete(operation, outcome);
                _ = operation.Release();
                operation = default;
                ForgetNetwork();
                return outcome;
            }

            _startOperation = operation;
            _droppedAtStart = _droppedMessages;
            _nextConnectivityCheck = _clock.Now + ConnectivityCheckInterval;
            MoveTo(PartyNetworkState.Connecting);
            return KitResult.Success;
        }

        // Records why the network ends. The first reason wins. A create or a join that still runs ends with the result.
        [HotPath]
        private void ChooseEnd(NetworkEndReason reason, in KitResult startResult)
        {
            if (_endChosen)
            {
                return;
            }

            _endChosen = true;
            _endReason = reason;
            if (_startOperation != default)
            {
                _ = _operations.Complete(_startOperation, startResult);
                _startOperation = default;
            }
        }
    }
}
