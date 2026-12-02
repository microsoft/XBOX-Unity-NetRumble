using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Privacy
{
    // The chat that the rules allow with one remote player.
    // The default value allows nothing, so chat stays off until the checks answer.
    internal readonly struct ChatDecision
    {
        internal ChatDecision(bool voiceAllowed, bool textAllowed)
        {
            VoiceAllowed = voiceAllowed;
            TextAllowed = textAllowed;
        }

        internal static ChatDecision Denied
        {
            [HotPath]
            get => default;
        }

        // Voice in both directions.
        internal bool VoiceAllowed { get; }

        // Typed text in both directions: the player may receive the local player's text,
        // and the local player receives the player's text.
        internal bool TextAllowed { get; }
    }
}
