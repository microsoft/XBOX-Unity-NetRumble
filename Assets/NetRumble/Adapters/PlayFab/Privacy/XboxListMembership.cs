namespace NetRumble.Adapters.PlayFab.Privacy
{
    // A remote player's place on one Xbox list, the mute list or the avoid list, after a privacy check.
    internal enum XboxListMembership
    {
        // The check could not read the list, so the list tells nothing new.
        Unknown = 0,

        NotListed = 1,

        Listed = 2,
    }
}
