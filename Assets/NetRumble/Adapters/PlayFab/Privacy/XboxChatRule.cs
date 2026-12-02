using NetRumble.Adapters.PlayFab.Chat;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Privacy
{
    // The chat rule of an Xbox session, as in Godot NetRumble and MonoGame NetRumble. Chat with a remote
    // player stays off until the PlayFab adapter confirms the player's XUID claim and the privacy check answers.
    // The avoid list blocks voice and text. The mute list blocks voice only, because an Xbox mute is about audio.
    internal static class XboxChatRule
    {
        [HotPath]
        internal static ChatDecision Decide(in RemoteChatFacts facts)
        {
            if (!facts.XboxIdVerified || !facts.PrivacyKnown)
            {
                return ChatDecision.Denied;
            }

            XboxPrivacyFacts privacy = facts.Privacy;
            bool voiceAllowed = privacy.VoicePermitted && !privacy.OnMuteList && !privacy.OnAvoidList;
            bool textAllowed = privacy.TextPermitted && !privacy.OnAvoidList;
            return new ChatDecision(voiceAllowed, textAllowed);
        }
    }
}
