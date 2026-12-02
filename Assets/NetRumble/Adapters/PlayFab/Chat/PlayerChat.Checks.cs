// The checks of each chat command, and the chat indicators of the players.

using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Chat
{
    public sealed partial class PlayerChat
    {
        [HotPath]
        private static ChatIndicator ToIndicator(PARTY_CHAT_CONTROL_CHAT_INDICATOR indicator)
        {
            switch (indicator)
            {
                case PARTY_CHAT_CONTROL_CHAT_INDICATOR.PARTY_CHAT_CONTROL_CHAT_INDICATOR_SILENT:
                    return ChatIndicator.Silent;
                case PARTY_CHAT_CONTROL_CHAT_INDICATOR.PARTY_CHAT_CONTROL_CHAT_INDICATOR_TALKING:
                    return ChatIndicator.Talking;
                case PARTY_CHAT_CONTROL_CHAT_INDICATOR.PARTY_CHAT_CONTROL_CHAT_INDICATOR_INCOMING_VOICE_DISABLED:
                    return ChatIndicator.VoiceOff;
                case PARTY_CHAT_CONTROL_CHAT_INDICATOR.PARTY_CHAT_CONTROL_CHAT_INDICATOR_INCOMING_COMMUNICATIONS_MUTED:
                    return ChatIndicator.Muted;
                case PARTY_CHAT_CONTROL_CHAT_INDICATOR.PARTY_CHAT_CONTROL_CHAT_INDICATOR_NO_REMOTE_INPUT:
                    return ChatIndicator.NoInput;
                case PARTY_CHAT_CONTROL_CHAT_INDICATOR.PARTY_CHAT_CONTROL_CHAT_INDICATOR_REMOTE_AUDIO_INPUT_MUTED:
                    return ChatIndicator.RemoteMuted;
                default:
                    return ChatIndicator.Unknown;
            }
        }

        [HotPath]
        private static LocalChatIndicator ToLocalIndicator(PARTY_LOCAL_CHAT_CONTROL_CHAT_INDICATOR indicator)
        {
            switch (indicator)
            {
                case PARTY_LOCAL_CHAT_CONTROL_CHAT_INDICATOR.PARTY_LOCAL_CHAT_CONTROL_CHAT_INDICATOR_SILENT:
                    return LocalChatIndicator.Silent;
                case PARTY_LOCAL_CHAT_CONTROL_CHAT_INDICATOR.PARTY_LOCAL_CHAT_CONTROL_CHAT_INDICATOR_TALKING:
                    return LocalChatIndicator.Talking;
                case PARTY_LOCAL_CHAT_CONTROL_CHAT_INDICATOR.PARTY_LOCAL_CHAT_CONTROL_CHAT_INDICATOR_AUDIO_INPUT_MUTED:
                    return LocalChatIndicator.Muted;
                case PARTY_LOCAL_CHAT_CONTROL_CHAT_INDICATOR.PARTY_LOCAL_CHAT_CONTROL_CHAT_INDICATOR_NO_AUDIO_INPUT:
                    return LocalChatIndicator.NoInput;
                default:
                    return LocalChatIndicator.Unknown;
            }
        }

        // The rules of typed text in both directions: a text with something to say, within the length of the settings.
        [HotPath]
        private KitResult CheckText(string text)
        {
            if (text is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (ChatTextRules.IsBlank(text))
            {
                return KitResult.Failure(KitErrorCode.InvalidText);
            }

            if (text.Length > _settings.MaxTextLength || ChatTextRules.Utf8ByteCount(text) > MaxTextUtf8Bytes)
            {
                return KitResult.Failure(KitErrorCode.TextTooLong);
            }

            return KitResult.Success;
        }

        [HotPath]
        private KitResult CheckCanChat()
        {
            KitResult allowed = CheckCommand();
            if (allowed.Failed)
            {
                return allowed;
            }

            FollowSession();
            if (_state.Current != PlayerChatState.Ready || !_owner.IsChatAllowed)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            return KitResult.Success;
        }

        // The first step of each chat command. InvalidState while the chat calls the game's text check,
        // which must not call the PlayFab adapter (IChatTextCheck), and ShutDown after the shutdown has begun.
        // Neither failure changes anything, and neither one logs.
        [HotPath]
        private KitResult CheckCommand()
        {
            if (_callingTextCheck)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            return _state.Current == PlayerChatState.ShutDown
                ? KitResult.Failure(KitErrorCode.ShutDown)
                : KitResult.Success;
        }

        [HotPath]
        private KitResult SetPlayerMuted(in EntityId player, bool muted)
        {
            KitResult allowed = CheckCommand();
            if (allowed.Failed)
            {
                return allowed;
            }

            if (player.IsEmpty)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            return _owner.SetMutedByPlayer(player, muted);
        }

        // The local chat control while the local player is ready, or null.
        [HotPath]
        private PARTY_CHAT_CONTROL_HANDLE ReadyChatControl()
        {
            if (_state.Current == PlayerChatState.ShutDown || _owner.State != PartyOwnerState.LocalPlayerReady)
            {
                return null;
            }

            return _owner.LocalChatControl;
        }

        [HotPath]
        private ChatIndicator ReadIndicator(RemoteChatPlayer player)
        {
            PARTY_CHAT_CONTROL_HANDLE localChatControl = ReadyChatControl();
            if (localChatControl is null || player.ChatControl is null
                || PartyCalls.GetChatIndicator(
                    localChatControl,
                    player.ChatControl,
                    out PARTY_CHAT_CONTROL_CHAT_INDICATOR indicator)
                    != PartyCalls.Success)
            {
                return ChatIndicator.Unknown;
            }

            return ToIndicator(indicator);
        }
    }
}
