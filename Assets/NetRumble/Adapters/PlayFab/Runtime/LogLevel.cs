namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// How much the PlayFab adapter logs. Each level also writes every level above it in this list.
    /// </summary>
    public enum LogLevel
    {
        /// <summary>
        /// Writes nothing.
        /// </summary>
        Off = 0,

        /// <summary>
        /// Writes failures that stop a feature from working.
        /// </summary>
        Error = 1,

        /// <summary>
        /// Writes problems that the PlayFab adapter could handle, for example a timed out operation.
        /// </summary>
        Warning = 2,

        /// <summary>
        /// Writes important changes, for example a state change of a feature.
        /// </summary>
        Info = 3,

        /// <summary>
        /// Writes details for diagnosis.
        /// </summary>
        Verbose = 4,
    }
}
