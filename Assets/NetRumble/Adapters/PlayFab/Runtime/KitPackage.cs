namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// Identifies the PlayFab adapter package in code.
    /// </summary>
    /// <remarks>
    /// These values match <c>name</c> and <c>displayName</c> in the package's <c>package.json</c>.
    /// Change both places together.
    /// </remarks>
    public static class KitPackage
    {
        /// <summary>
        /// The package ID that the Unity Package Manager uses.
        /// </summary>
        public const string Id = "com.microsoft.playfab.kit";

        /// <summary>
        /// The package name that people see.
        /// </summary>
        public const string DisplayName = "The PlayFab adapter";
    }
}
