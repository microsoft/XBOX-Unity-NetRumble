// The Party state changes that the owner handles first: chat controls and voice devices.

using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.Chat;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Networking
{
    public sealed partial class PartyOwner
    {
        // Party's data is valid only until the finish, so each handler copies what it keeps.
        [HotPath]
        private void ProcessStateChanges()
        {
            uint error = PartyCalls.StartProcessingStateChanges(_party, out List<PARTY_STATE_CHANGE> stateChanges);
            if (error != PartyCalls.Success)
            {
                _log.Write(
                    LogLevel.Warning,
                    StartProcessingFailedMessage,
                    KitResult.PartyFailure(KitErrorCode.SdkError, error, false));
                return;
            }

            try
            {
                for (int index = 0; index < stateChanges.Count; index++)
                {
                    PARTY_STATE_CHANGE stateChange = stateChanges[index];
                    Handle(stateChange);

                    // The network sees each change before the chat. So when Party authenticates the local player
                    // in a network, the network knows it before the chat connects its chat control there.
                    if (_network is not null)
                    {
                        _network.OnStateChange(stateChange);
                    }

                    if (_chat is not null)
                    {
                        _chat.OnStateChange(stateChange);
                    }
                }
            }
            finally
            {
                error = PartyCalls.FinishProcessingStateChanges(_party, stateChanges);
                if (error != PartyCalls.Success)
                {
                    _log.Write(
                        LogLevel.Warning,
                        FinishProcessingFailedMessage,
                        KitResult.PartyFailure(KitErrorCode.SdkError, error, false));
                }
            }
        }

        // The Party owner handles the state changes of the local user, its chat control and the
        // remote chat controls. After it, the Party network handles the changes of its network,
        // its endpoints and its messages, and then the player's chat reads typed text,
        // the transcriptions for captions and the chat's networks (IPartyStateChangeHandler).
        [HotPath]
        private void Handle(PARTY_STATE_CHANGE stateChange)
        {
            switch (stateChange.StateChangeType)
            {
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_CREATE_CHAT_CONTROL_COMPLETED:
                    OnCreateChatControlCompleted((PARTY_CREATE_CHAT_CONTROL_COMPLETED_STATE_CHANGE)stateChange);
                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_CHAT_CONTROL_CREATED:
                    OnChatControlCreated(((PARTY_CHAT_CONTROL_CREATED_STATE_CHANGE)stateChange).chatControl);
                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_CHAT_CONTROL_DESTROYED:
                    OnChatControlDestroyed((PARTY_CHAT_CONTROL_DESTROYED_STATE_CHANGE)stateChange);
                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_SET_CHAT_AUDIO_INPUT_COMPLETED:
                    var inputSet = (PARTY_SET_CHAT_AUDIO_INPUT_COMPLETED_STATE_CHANGE)stateChange;
                    OnVoiceInputSet(inputSet.result, inputSet.errorDetail);
                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_SET_CHAT_AUDIO_OUTPUT_COMPLETED:
                    var outputSet = (PARTY_SET_CHAT_AUDIO_OUTPUT_COMPLETED_STATE_CHANGE)stateChange;
                    OnVoiceOutputSet(outputSet.result, outputSet.errorDetail);
                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_LOCAL_CHAT_AUDIO_INPUT_CHANGED:
                    OnVoiceInputChanged((PARTY_LOCAL_CHAT_AUDIO_INPUT_CHANGED_STATE_CHANGE)stateChange);
                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_LOCAL_CHAT_AUDIO_OUTPUT_CHANGED:
                    OnVoiceOutputChanged((PARTY_LOCAL_CHAT_AUDIO_OUTPUT_CHANGED_STATE_CHANGE)stateChange);
                    break;
                case PARTY_STATE_CHANGE_TYPE.PARTY_STATE_CHANGE_TYPE_DESTROY_LOCAL_USER_COMPLETED:
                    OnDestroyLocalUserCompleted((PARTY_DESTROY_LOCAL_USER_COMPLETED_STATE_CHANGE)stateChange);
                    break;
            }
        }

        [HotPath]
        private void OnCreateChatControlCompleted(PARTY_CREATE_CHAT_CONTROL_COMPLETED_STATE_CHANGE completed)
        {
            // During a removal or a shutdown, Party destroys the new chat control with the local user.
            if (_state.Current != PartyOwnerState.AddingLocalPlayer)
            {
                return;
            }

            if (completed.result != PARTY_STATE_CHANGE_RESULT.PARTY_STATE_CHANGE_RESULT_SUCCEEDED)
            {
                KitResult failure = FromStateChange(completed.result, completed.errorDetail);
                _log.Write(LogLevel.Warning, ChatControlFailedMessage, failure);
                CompleteOperation(ref _addOperation, failure);
                StartRemoval();
                return;
            }

            _localChatControl = completed.localChatControl;
            _voiceInputDeviceState = default;
            _voiceOutputDeviceState = default;
            _voiceInputStateObserved = false;
            _voiceOutputStateObserved = false;
            _policy.SelectVoiceDevices(_localChatControl, out uint inputError, out uint outputError);
            MoveTo(PartyOwnerState.LocalPlayerReady);
            if (inputError != PartyCalls.Success)
            {
                SetVoiceInputDeviceState(PartyVoiceDeviceStatus.Failed, inputError);
            }

            if (outputError != PartyCalls.Success)
            {
                SetVoiceOutputDeviceState(PartyVoiceDeviceStatus.Failed, outputError);
            }

            _players.RequestAllDecisions();
            UpdateChat();
            if (CompleteOperation(ref _addOperation, KitResult.Success).Failed)
            {
                // The game canceled the operation, or its deadline passed,
                // so the owner takes the local player out again.
                _log.Write(LogLevel.Info, AddEndedMessage);
                StartRemoval();
            }
        }

        // Party gives the new remote chat control no permissions,
        // so chat with it is off until the rules allow it (Party.h, lines 9351-9352).
        [HotPath]
        private void OnChatControlCreated(PARTY_CHAT_CONTROL_HANDLE chatControl)
        {
            uint error = PartyCalls.IsLocal(chatControl, out bool isLocal);
            if (error == PartyCalls.Success && isLocal)
            {
                return;
            }

            string entityIdText = null;
            if (error == PartyCalls.Success)
            {
                error = PartyCalls.GetEntityId(chatControl, out entityIdText);
            }

            if (error != PartyCalls.Success)
            {
                _log.Write(
                    LogLevel.Warning,
                    RemoteChatControlUnreadableMessage,
                    KitResult.PartyFailure(KitErrorCode.SdkError, error, false));
                return;
            }

            KitResult parsed = EntityId.FromText(entityIdText, out EntityId entity);
            if (parsed.Failed)
            {
                _log.Write(LogLevel.Warning, RemoteChatControlUnreadableMessage, parsed);
                return;
            }

            KitResult added = _players.Add(chatControl, entity, out RemoteChatPlayer player);
            if (added.Failed)
            {
                _log.Write(LogLevel.Warning, RemoteChatPlayersFullMessage, added);
                return;
            }

            // The SDK gives a new wrapper of the chat control in each state change,
            // so the owner finds the player through the custom context.
            error = PartyCalls.SetCustomContext(chatControl, player);
            if (error != PartyCalls.Success)
            {
                _log.Write(
                    LogLevel.Warning,
                    ContextFailedMessage,
                    KitResult.PartyFailure(KitErrorCode.SdkError, error, false));
                _players.Remove(player);
                return;
            }

            UpdateChat();
        }

        // The destroyed chat control stays valid only until the owner finishes this batch (Party.h, line 5267),
        // so the owner drops each reference to it here.
        [HotPath]
        private void OnChatControlDestroyed(PARTY_CHAT_CONTROL_DESTROYED_STATE_CHANGE destroyed)
        {
            PARTY_CHAT_CONTROL_HANDLE chatControl = destroyed.chatControl;
            uint error = PartyCalls.GetCustomContext(chatControl, out object context);
            if (error == PartyCalls.Success && context is RemoteChatPlayer player)
            {
                ReleaseContext(player);
                _players.Remove(player);
                return;
            }

            // The local chat control, and a remote one that the owner did not track, have no player.
            bool isLocal = false;
            if (error == PartyCalls.Success)
            {
                error = PartyCalls.IsLocal(chatControl, out isLocal);
            }

            if (error != PartyCalls.Success)
            {
                OnUnknownChatControlDestroyed(KitResult.PartyFailure(KitErrorCode.SdkError, error, false));
            }
            else if (isLocal)
            {
                OnLocalChatControlDestroyed(
                    KitResult.PartyFailure(KitErrorCode.SdkError, destroyed.errorDetail, false));
            }
        }

        // Party destroys the local chat control when the owner removes the local user (Party.h, lines 11731-11738),
        // and when Party could not create it (Party.h, lines 7310-7313). Without it the session cannot chat.
        [HotPath]
        private void OnLocalChatControlDestroyed(KitResult reason)
        {
            _localChatControl = null;
            if (IsAddingOrReady())
            {
                _log.Write(LogLevel.Warning, LocalChatControlLostMessage, reason);
                CompleteOperation(ref _addOperation, reason);
                StartRemoval();
            }
        }

        // The destroyed chat control can be the local one or a tracked remote one.
        // So the owner uses no chat control again in this session.
        [HotPath]
        private void OnUnknownChatControlDestroyed(KitResult failure)
        {
            _localChatControl = null;
            _contextsTrusted = false;
            _log.Write(LogLevel.Error, ChatControlUnknownMessage, failure);
            if (IsAddingOrReady())
            {
                CompleteOperation(ref _addOperation, failure);
                StartRemoval();
            }
        }

        [HotPath]
        private void OnVoiceInputSet(PARTY_STATE_CHANGE_RESULT result, uint errorDetail)
        {
            if (result != PARTY_STATE_CHANGE_RESULT.PARTY_STATE_CHANGE_RESULT_SUCCEEDED
                && _state.Current == PartyOwnerState.LocalPlayerReady)
            {
                SetVoiceInputDeviceState(PartyVoiceDeviceStatus.Failed, errorDetail);
            }
        }

        [HotPath]
        private void OnVoiceOutputSet(PARTY_STATE_CHANGE_RESULT result, uint errorDetail)
        {
            if (result != PARTY_STATE_CHANGE_RESULT.PARTY_STATE_CHANGE_RESULT_SUCCEEDED
                && _state.Current == PartyOwnerState.LocalPlayerReady)
            {
                SetVoiceOutputDeviceState(PartyVoiceDeviceStatus.Failed, errorDetail);
            }
        }

        [HotPath]
        private void OnVoiceInputChanged(PARTY_LOCAL_CHAT_AUDIO_INPUT_CHANGED_STATE_CHANGE changed)
        {
            if (!IsLocalVoiceControl(changed.localChatControl))
            {
                return;
            }

            SetVoiceInputDeviceState(ToVoiceInputStatus(changed.state), changed.errorDetail);
        }

        [HotPath]
        private void OnVoiceOutputChanged(PARTY_LOCAL_CHAT_AUDIO_OUTPUT_CHANGED_STATE_CHANGE changed)
        {
            if (!IsLocalVoiceControl(changed.localChatControl))
            {
                return;
            }

            SetVoiceOutputDeviceState(ToVoiceOutputStatus(changed.state), changed.errorDetail);
        }

        [HotPath]
        private bool IsLocalVoiceControl(PARTY_CHAT_CONTROL_HANDLE chatControl)
        {
            if (chatControl is null || _state.Current != PartyOwnerState.LocalPlayerReady)
            {
                return false;
            }

            uint error = PartyCalls.IsLocal(chatControl, out bool isLocal);
            return error == PartyCalls.Success && isLocal;
        }

        [HotPath]
        private void SetVoiceInputDeviceState(PartyVoiceDeviceStatus status, uint error)
        {
            bool wasFailed = _voiceInputStateObserved && _voiceInputDeviceState.Status != PartyVoiceDeviceStatus.Ready;
            _voiceInputDeviceState = new PartyVoiceDeviceState(status, error);
            _voiceInputStateObserved = true;
            if (status != PartyVoiceDeviceStatus.Ready && !wasFailed)
            {
                _log.Write(
                    LogLevel.Warning,
                    VoiceInputUnavailableMessage,
                    KitResult.PartyFailure(KitErrorCode.SdkError, error, false));
            }
        }

        [HotPath]
        private void SetVoiceOutputDeviceState(PartyVoiceDeviceStatus status, uint error)
        {
            bool wasFailed =
                _voiceOutputStateObserved && _voiceOutputDeviceState.Status != PartyVoiceDeviceStatus.Ready;
            _voiceOutputDeviceState = new PartyVoiceDeviceState(status, error);
            _voiceOutputStateObserved = true;
            if (status != PartyVoiceDeviceStatus.Ready && !wasFailed)
            {
                _log.Write(
                    LogLevel.Warning,
                    VoiceOutputUnavailableMessage,
                    KitResult.PartyFailure(KitErrorCode.SdkError, error, false));
            }
        }

        [HotPath]
        private static PartyVoiceDeviceStatus ToVoiceInputStatus(PARTY_AUDIO_INPUT_STATE state)
            => state switch
            {
                PARTY_AUDIO_INPUT_STATE.PARTY_AUDIO_INPUT_STATE_INITIALIZED => PartyVoiceDeviceStatus.Ready,
                PARTY_AUDIO_INPUT_STATE.PARTY_AUDIO_INPUT_STATE_NO_INPUT => PartyVoiceDeviceStatus.NotSelected,
                PARTY_AUDIO_INPUT_STATE.PARTY_AUDIO_INPUT_STATE_NOT_FOUND => PartyVoiceDeviceStatus.NotFound,
                PARTY_AUDIO_INPUT_STATE.PARTY_AUDIO_INPUT_STATE_USER_CONSENT_DENIED
                    => PartyVoiceDeviceStatus.ConsentDenied,
                PARTY_AUDIO_INPUT_STATE.PARTY_AUDIO_INPUT_STATE_UNSUPPORTED_FORMAT
                    => PartyVoiceDeviceStatus.UnsupportedFormat,
                PARTY_AUDIO_INPUT_STATE.PARTY_AUDIO_INPUT_STATE_ALREADY_IN_USE => PartyVoiceDeviceStatus.InUse,
                PARTY_AUDIO_INPUT_STATE.PARTY_AUDIO_INPUT_STATE_UNKNOWN_ERROR => PartyVoiceDeviceStatus.Failed,
                _ => PartyVoiceDeviceStatus.Failed,
            };

        [HotPath]
        private static PartyVoiceDeviceStatus ToVoiceOutputStatus(PARTY_AUDIO_OUTPUT_STATE state)
            => state switch
            {
                PARTY_AUDIO_OUTPUT_STATE.PARTY_AUDIO_OUTPUT_STATE_INITIALIZED => PartyVoiceDeviceStatus.Ready,
                PARTY_AUDIO_OUTPUT_STATE.PARTY_AUDIO_OUTPUT_STATE_NO_OUTPUT => PartyVoiceDeviceStatus.NotSelected,
                PARTY_AUDIO_OUTPUT_STATE.PARTY_AUDIO_OUTPUT_STATE_NOT_FOUND => PartyVoiceDeviceStatus.NotFound,
                PARTY_AUDIO_OUTPUT_STATE.PARTY_AUDIO_OUTPUT_STATE_UNSUPPORTED_FORMAT
                    => PartyVoiceDeviceStatus.UnsupportedFormat,
                PARTY_AUDIO_OUTPUT_STATE.PARTY_AUDIO_OUTPUT_STATE_ALREADY_IN_USE => PartyVoiceDeviceStatus.InUse,
                PARTY_AUDIO_OUTPUT_STATE.PARTY_AUDIO_OUTPUT_STATE_UNKNOWN_ERROR => PartyVoiceDeviceStatus.Failed,
                _ => PartyVoiceDeviceStatus.Failed,
            };
    }
}
