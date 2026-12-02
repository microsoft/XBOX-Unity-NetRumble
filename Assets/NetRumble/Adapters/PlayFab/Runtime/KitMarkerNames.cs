namespace NetRumble.Adapters.PlayFab.Runtime
{
    // The prefixes of the PlayFab adapter's profiler markers. A measurement report splits its totals by them:
    // the PlayFab adapter's own code, calls into the SDK, and calls into Unity's GDK package.
    internal static class KitMarkerNames
    {
        internal const string Package = "PlayFabAdapter.";

        internal const string Sdk = Package + "Sdk.";

        internal const string Gdk = Package + "Gdk.";
    }
}
