namespace NetRumble.Adapters.PlayFab.Privacy
{
    // What Xbox privacy says about chat with one remote player, through Unity's GDK package:
    // the separate checks of voice and text, and whether the player is on the local player's mute list or avoid list.
    internal readonly struct XboxPrivacyFacts
    {
        internal XboxPrivacyFacts(bool voicePermitted, bool textPermitted, bool onMuteList, bool onAvoidList)
        {
            VoicePermitted = voicePermitted;
            TextPermitted = textPermitted;
            OnMuteList = onMuteList;
            OnAvoidList = onAvoidList;
        }

        // The check of the permission "communicate using voice" allowed it.
        internal bool VoicePermitted { get; }

        // The check of the permission "communicate using text" allowed it.
        internal bool TextPermitted { get; }

        internal bool OnMuteList { get; }

        internal bool OnAvoidList { get; }
    }
}
