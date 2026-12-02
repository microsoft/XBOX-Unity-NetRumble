namespace NetRumble.Adapters.PlayFab.Privacy
{
    // How far the PlayFab adapter is with the Xbox privacy check for voice and text of a confirmed XUID.
    internal enum PrivacyStatus
    {
        Unknown = 0,

        Checking = 1,

        Known = 2,

        // The check got no answer. The PlayFab adapter checks again when the roster changes.
        CheckFailed = 3,
    }
}
