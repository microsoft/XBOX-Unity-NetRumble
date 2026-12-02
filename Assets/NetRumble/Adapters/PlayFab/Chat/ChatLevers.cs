using NetRumble.Adapters.PlayFab.Privacy;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Chat
{
    // The three settings of Party chat between the local chat control and one remote chat control:
    // the chat permissions and the two incoming mutes. The default value is Party's own default
    // for a new remote chat control: no permissions and no mutes (Party.h, lines 9351-9352).
    internal readonly struct ChatLevers
    {
        private const PARTY_CHAT_PERMISSION_OPTIONS NoPermission =
            PARTY_CHAT_PERMISSION_OPTIONS.PARTY_CHAT_PERMISSION_OPTIONS_NONE;

        // Party has no permission for sending text: each send names its recipients (Party.h, lines 2206-2214).
        private const PARTY_CHAT_PERMISSION_OPTIONS VoicePermissions =
            PARTY_CHAT_PERMISSION_OPTIONS.PARTY_CHAT_PERMISSION_OPTIONS_SEND_AUDIO
                | PARTY_CHAT_PERMISSION_OPTIONS.PARTY_CHAT_PERMISSION_OPTIONS_RECEIVE_AUDIO;

        private const PARTY_CHAT_PERMISSION_OPTIONS TextPermissions =
            PARTY_CHAT_PERMISSION_OPTIONS.PARTY_CHAT_PERMISSION_OPTIONS_RECEIVE_TEXT;

        internal ChatLevers(PARTY_CHAT_PERMISSION_OPTIONS permissions, bool incomingAudioMuted, bool incomingTextMuted)
        {
            Permissions = permissions;
            IncomingAudioMuted = incomingAudioMuted;
            IncomingTextMuted = incomingTextMuted;
        }

        internal PARTY_CHAT_PERMISSION_OPTIONS Permissions { get; }

        internal bool IncomingAudioMuted { get; }

        internal bool IncomingTextMuted { get; }

        private bool SendsAudio
            => (Permissions & PARTY_CHAT_PERMISSION_OPTIONS.PARTY_CHAT_PERMISSION_OPTIONS_SEND_AUDIO) != NoPermission;

        // Party plays a player's voice only when the permission allows it and the incoming audio is not muted.
        private bool ReceivesAudio
            => (Permissions & PARTY_CHAT_PERMISSION_OPTIONS.PARTY_CHAT_PERMISSION_OPTIONS_RECEIVE_AUDIO) != NoPermission
                && !IncomingAudioMuted;

        private bool ReceivesText => (Permissions & TextPermissions) != NoPermission && !IncomingTextMuted;

        // The settings for a decision. The player's own mute turns off the incoming voice only, as in Godot NetRumble
        // (6db9e8e: scripts/services/chat_service.gd, lines 288-324). The mute cannot lift what the rules stop.
        [HotPath]
        internal static ChatLevers For(ChatDecision decision, bool mutedByPlayer)
        {
            PARTY_CHAT_PERMISSION_OPTIONS permissions = NoPermission;
            if (decision.VoiceAllowed)
            {
                permissions |= VoicePermissions;
            }

            if (decision.TextAllowed)
            {
                permissions |= TextPermissions;
            }

            return new ChatLevers(permissions, !decision.VoiceAllowed || mutedByPlayer, !decision.TextAllowed);
        }

        [HotPath]
        internal bool Matches(ChatLevers other) =>
            Permissions == other.Permissions
                && IncomingAudioMuted == other.IncomingAudioMuted
                && IncomingTextMuted == other.IncomingTextMuted;

        // True when these settings let some chat through that the other settings stop: voice out, voice in or text in.
        [HotPath]
        internal bool AllowsMoreThan(ChatLevers other) =>
            (SendsAudio && !other.SendsAudio)
                || (ReceivesAudio && !other.ReceivesAudio)
                || (ReceivesText && !other.ReceivesText);
    }
}
