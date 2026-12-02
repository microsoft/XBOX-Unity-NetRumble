namespace NetRumble.Adapters.PlayFab.CloudSaves
{
    /// <summary>
    /// The states of the <see cref="PlayerUserData"/>.
    /// </summary>
    /// <remarks>
    /// The state moves only forward: from <see cref="Running"/> to <see cref="ShuttingDown"/>,
    /// then to <see cref="ShutDown"/>. While it runs, each write and each read is an operation of its own.
    /// </remarks>
    public enum PlayerDataState
    {
        /// <summary>
        /// The player data takes commands. Each command needs a signed-in player.
        /// </summary>
        Running = 0,

        /// <summary>
        /// The player data shuts down. It refuses new commands, and it waits for the PlayFab calls that it started.
        /// </summary>
        ShuttingDown = 1,

        /// <summary>
        /// The player data has shut down. The state does not change any more. After a forced shutdown,
        /// <see cref="PlayerUserData.IsShutDown"/> becomes true when every PlayFab call that it started has ended.
        /// </summary>
        ShutDown = 2,
    }
}