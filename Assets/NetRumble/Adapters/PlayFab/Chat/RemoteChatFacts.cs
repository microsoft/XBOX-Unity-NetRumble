using NetRumble.Adapters.PlayFab.Privacy;

namespace NetRumble.Adapters.PlayFab.Chat
{
    // What the checks of an Xbox session know about one remote player.
    internal readonly struct RemoteChatFacts
    {
        internal RemoteChatFacts(bool xboxIdVerified, bool privacyKnown, XboxPrivacyFacts privacy)
        {
            XboxIdVerified = xboxIdVerified;
            PrivacyKnown = privacyKnown;
            Privacy = privacy;
        }

        // The PlayFab adapter confirmed the player's XUID claim against the entity that Party authenticated.
        internal bool XboxIdVerified { get; }

        // The privacy check answered for the confirmed XUID.
        internal bool PrivacyKnown { get; }

        internal XboxPrivacyFacts Privacy { get; }
    }
}
