// The chat's connections to the Party networks of the device, and its Party state changes.

using System;
using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Chat
{
    public sealed partial class PlayerChat
    {
        // Connects the local chat control to each network in which
        // Party authenticated the local player, while chat is allowed.
        [HotPath]
        private void OnLocalUserAuthenticated(PARTY_AUTHENTICATE_LOCAL_USER_COMPLETED_STATE_CHANGE completed)
        {
            if (completed.result != PARTY_STATE_CHANGE_RESULT.PARTY_STATE_CHANGE_RESULT_SUCCEEDED
                || !_owner.IsChatAllowed)
            {
                return;
            }

            if (_state.Current != PlayerChatState.Ready)
            {
                _log.Write(LogLevel.Warning, NotReadyForNetworkMessage);
                return;
            }

            Connect(completed.network);
        }

        [HotPath]
        private void OnConnectionChanged(PARTY_STATE_CHANGE_RESULT result, uint errorDetail, string failureMessage)
        {
            if (result != PARTY_STATE_CHANGE_RESULT.PARTY_STATE_CHANGE_RESULT_SUCCEEDED)
            {
                _log.Write(
                    LogLevel.Warning,
                    failureMessage,
                    KitResult.PartyFailure(KitErrorCode.SdkError, errorDetail, false));
            }
        }

        // Counts the networks of the local chat control.
        // Party reports the joins and the leaves of remote chat controls too.
        [HotPath]
        private void CountNetwork(PARTY_CHAT_CONTROL_HANDLE chatControl, int change)
        {
            if (PartyCalls.IsLocal(chatControl, out bool isLocal) == PartyCalls.Success && isLocal)
            {
                _connectedNetworks = Math.Max(0, _connectedNetworks + change);
            }
        }

        [HotPath]
        private void Connect(PARTY_NETWORK_HANDLE network)
        {
            uint error = PartyCalls.ConnectChatControl(network, _sessionChatControl);
            if (error != PartyCalls.Success)
            {
                _log.Write(
                    LogLevel.Warning,
                    ConnectFailedMessage,
                    KitResult.PartyFailure(KitErrorCode.SdkError, error, false));
            }
        }

        // A network in which the local player is not authenticated refuses the connection, and the chat logs it.
        [HotPath]
        private void ConnectToDeviceNetworks()
        {
            KitResult read = _owner.GetNetworks(out PARTY_NETWORK_HANDLE[] networks);
            if (read.Failed || networks is null)
            {
                _log.Write(LogLevel.Warning, NetworksUnreadableMessage, read);
                return;
            }

            for (int index = 0; index < networks.Length; index++)
            {
                Connect(networks[index]);
            }
        }

        [HotPath]
        private KitResult DisconnectFromNetworks()
        {
            uint error = PartyCalls.GetNetworks(_sessionChatControl, out PARTY_NETWORK_HANDLE[] networks);
            if (error != PartyCalls.Success || networks is null)
            {
                KitResult failure = KitResult.PartyFailure(KitErrorCode.SdkError, error, false);
                _log.Write(LogLevel.Warning, NetworksUnreadableMessage, failure);
                return failure;
            }

            KitResult outcome = KitResult.Success;
            for (int index = 0; index < networks.Length; index++)
            {
                error = PartyCalls.DisconnectChatControl(networks[index], _sessionChatControl);
                if (error != PartyCalls.Success)
                {
                    KitResult failure = KitResult.PartyFailure(KitErrorCode.SdkError, error, false);
                    _log.Write(LogLevel.Warning, DisconnectFailedMessage, failure);
                    outcome = failure;
                }
            }

            return outcome;
        }

        // Reads the state changes that the Party owner gives after its own handling, during the owner's pump.
        [HotPath]
        private void OnStateChange(PARTY_STATE_CHANGE stateChange)
        {
            if (_state.Current == PlayerChatState.ShutDown)
            {
                return;
            }

            switch (stateChange.StateChangeType)
            {
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_CHAT_TEXT_RECEIVED:
                    FollowSession();
                    OnTextReceived((PARTY_CHAT_TEXT_RECEIVED_STATE_CHANGE)stateChange);
                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_AUTHENTICATE_LOCAL_USER_COMPLETED:
                    FollowSession();
                    OnLocalUserAuthenticated((PARTY_AUTHENTICATE_LOCAL_USER_COMPLETED_STATE_CHANGE)stateChange);
                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_CONNECT_CHAT_CONTROL_COMPLETED:
                    var connected = (PARTY_CONNECT_CHAT_CONTROL_COMPLETED_STATE_CHANGE)stateChange;
                    OnConnectionChanged(connected.result, connected.errorDetail, ConnectFailedMessage);
                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_DISCONNECT_CHAT_CONTROL_COMPLETED:
                    var disconnected = (PARTY_DISCONNECT_CHAT_CONTROL_COMPLETED_STATE_CHANGE)stateChange;
                    OnConnectionChanged(disconnected.result, disconnected.errorDetail, DisconnectFailedMessage);
                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_CHAT_CONTROL_JOINED_NETWORK:
                    FollowSession();
                    CountNetwork(((PARTY_CHAT_CONTROL_JOINED_NETWORK_STATE_CHANGE)stateChange).chatControl, 1);
                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_CHAT_CONTROL_LEFT_NETWORK:
                    FollowSession();
                    CountNetwork(((PARTY_CHAT_CONTROL_LEFT_NETWORK_STATE_CHANGE)stateChange).chatControl, -1);
                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_VOICE_CHAT_TRANSCRIPTION_RECEIVED:
                    FollowSession();
                    if (_state.Current == PlayerChatState.Ready)
                    {
                        _captions.OnTranscriptionReceived(
                            (PARTY_VOICE_CHAT_TRANSCRIPTION_RECEIVED_STATE_CHANGE)stateChange);
                    }

                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_SET_TRANSCRIPTION_OPTIONS_COMPLETED:
                    FollowSession();
                    if (_state.Current == PlayerChatState.Ready)
                    {
                        _captions.OnOptionsSet((PARTY_SET_TRANSCRIPTION_OPTIONS_COMPLETED_STATE_CHANGE)stateChange);
                    }

                    break;
            }
        }

        [HotPath]
        private void MoveTo(PlayerChatState next)
        {
            KitResult moved = _state.MoveTo(next);
            if (moved.Failed)
            {
                _log.Write(LogLevel.Error, StateChangeRefusedMessage, (long)next);
            }
        }
    }
}
