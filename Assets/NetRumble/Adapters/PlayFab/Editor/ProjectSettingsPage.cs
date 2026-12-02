using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Editor
{
    /// <summary>
    /// Where the PlayFab adapter settings page appears in the Project Settings window.
    /// </summary>
    internal static class ProjectSettingsPage
    {
        /// <summary>
        /// The settings path of the page.
        /// </summary>
        internal const string SettingsPath = "Project/" + KitPackage.DisplayName;
    }
}
