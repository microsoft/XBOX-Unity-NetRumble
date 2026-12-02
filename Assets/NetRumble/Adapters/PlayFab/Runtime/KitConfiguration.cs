namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// The checked values of a <see cref="KitSettings"/> asset.
    /// </summary>
    /// <remarks>
    /// The runtime makes it once, when the game creates the runtime, and it never changes.
    /// So a change to the asset while the game runs does not reach a running runtime.
    /// <see cref="KitSettings.TryCreateConfiguration"/> makes it.
    /// </remarks>
    public sealed class KitConfiguration
    {
        internal KitConfiguration(
            string titleId,
            LogLevel logLevel,
            KitFeatures enabledFeatures,
            KitPoolSizes poolSizes,
            KitDiagnostics diagnostics)
        {
            TitleId = titleId;
            LogLevel = logLevel;
            EnabledFeatures = enabledFeatures;
            PoolSizes = poolSizes;
            Diagnostics = diagnostics;
        }

        /// <summary>
        /// Gets the PlayFab title ID: 1 to <see cref="KitSettings.MaxTitleIdLength"/> ASCII letters and digits.
        /// </summary>
        public string TitleId { get; }

        /// <summary>
        /// Gets the most detailed level that the log of the PlayFab adapter writes.
        /// </summary>
        public LogLevel LogLevel { get; }

        /// <summary>
        /// Gets the features that the game turned on.
        /// </summary>
        public KitFeatures EnabledFeatures { get; }

        /// <summary>
        /// Gets the sizes of the pools.
        /// </summary>
        public KitPoolSizes PoolSizes { get; }

        /// <summary>
        /// Gets the diagnostics that the game turned on. Each of them makes garbage, so they are off by default.
        /// </summary>
        public KitDiagnostics Diagnostics { get; }

        /// <summary>
        /// Tells whether the game turned on every feature of a set.
        /// </summary>
        /// <param name="features">One feature or several.</param>
        /// <returns>True when each feature of the set is on. False for <see cref="KitFeatures.None"/>.</returns>
        public bool IsEnabled(KitFeatures features)
            => features != KitFeatures.None && (EnabledFeatures & features) == features;

        /// <summary>
        /// Tells whether the game turned on every diagnostic of a set.
        /// </summary>
        /// <param name="diagnostics">One diagnostic or several.</param>
        /// <returns>True when each diagnostic of the set is on. False for <see cref="KitDiagnostics.None"/>.</returns>
        public bool IsEnabled(KitDiagnostics diagnostics) =>
            diagnostics != KitDiagnostics.None && (Diagnostics & diagnostics) == diagnostics;
    }
}
