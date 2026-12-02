// The chat follows the Party session, and applies the volume, the microphone and the captions to it.

using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Chat
{
    public sealed partial class PlayerChat
    {
        // Follows the session of the Party owner. A new wrapper of the local chat control means a new session,
        // so the work of the old session ends, the microphone of the new chat control starts muted,
        // and the new chat control gets the caption options again.
        [HotPath]
        private void FollowSession()
        {
            PARTY_CHAT_CONTROL_HANDLE chatControl = _owner.LocalChatControl;
            if (!ReferenceEquals(chatControl, _sessionChatControl))
            {
                if (_sessionChatControl is not null)
                {
                    DropTextWork(KitErrorCode.Canceled);
                    _connectedNetworks = 0;
                    _microphoneMuted = true;
                }

                _sessionChatControl = chatControl;
                _microphoneApplied = false;
                _microphoneFailureLogged = false;
                _volumeFailureLogged = false;
                for (int index = 0; index < _owner.RemoteChatPlayerCount; index++)
                {
                    _owner.RemoteChatPlayerAt(index).ResetVolume();
                }

                _captions.BeginSession();
            }

            bool ready = chatControl is not null && _owner.State == PartyOwnerState.LocalPlayerReady;
            PlayerChatState next = ready ? PlayerChatState.Ready : PlayerChatState.NoChatControl;
            if (_state.Current == next)
            {
                return;
            }

            if (!ready)
            {
                DropTextWork(KitErrorCode.Canceled);
            }

            MoveTo(next);
        }

        [HotPath]
        private KitResult ApplyVoiceRenderVolume()
        {
            PARTY_CHAT_CONTROL_HANDLE local = ReadyChatControl();
            if (local is null || !ReferenceEquals(local, _sessionChatControl))
            {
                return KitResult.Success;
            }

            KitResult result = KitResult.Success;
            for (int index = 0; index < _owner.RemoteChatPlayerCount; index++)
            {
                RemoteChatPlayer player = _owner.RemoteChatPlayerAt(index);
                if (player.HasVolume(_voiceRenderVolume))
                {
                    continue;
                }

                uint error = PartyCalls.SetAudioRenderVolume(local, player.ChatControl, _voiceRenderVolume);
                if (error == PartyCalls.Success)
                {
                    player.RecordVolume(_voiceRenderVolume);
                }
                else if (result.Succeeded)
                {
                    result = KitResult.PartyFailure(KitErrorCode.SdkError, error, true);
                }
            }

            if (result.Failed && !_volumeFailureLogged)
            {
                _log.Write(LogLevel.Warning, VolumeFailedMessage, result);
                _volumeFailureLogged = true;
            }
            else if (result.Succeeded)
            {
                _volumeFailureLogged = false;
            }

            return result;
        }

        [HotPath]
        private void ApplyMicrophone()
        {
            if (_state.Current == PlayerChatState.Ready
                && (!_microphoneApplied || _appliedMicrophoneMuted != _microphoneMuted))
            {
                _ = PushMicrophone();
            }
        }

        [HotPath]
        private void ApplyCaptions()
        {
            if (_state.Current == PlayerChatState.Ready)
            {
                _captions.Apply(_sessionChatControl);
            }
        }

        // Gives Party the wish of the game at once when the chat control is ready. Otherwise the pump gives it later.
        [HotPath]
        private KitResult ApplyMicrophoneNow()
        {
            if (_state.Current != PlayerChatState.Ready
                || (_microphoneApplied && _appliedMicrophoneMuted == _microphoneMuted))
            {
                return KitResult.Success;
            }

            return PushMicrophone();
        }

        // A failure is logged once until the next success, because the pump tries again in each frame.
        [HotPath]
        private KitResult PushMicrophone()
        {
            uint error = PartyCalls.SetAudioInputMuted(_sessionChatControl, _microphoneMuted);
            if (error != PartyCalls.Success)
            {
                KitResult failure = KitResult.PartyFailure(KitErrorCode.SdkError, error, true);
                if (!_microphoneFailureLogged)
                {
                    _log.Write(LogLevel.Warning, MicrophoneFailedMessage, failure);
                    _microphoneFailureLogged = true;
                }

                return failure;
            }

            _microphoneApplied = true;
            _appliedMicrophoneMuted = _microphoneMuted;
            _microphoneFailureLogged = false;
            return KitResult.Success;
        }
    }
}
