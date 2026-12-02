namespace NetRumble.Adapters.PlayFab.Leaderboards
{
    /// <summary>
    /// The states of the <see cref="PlayerLeaderboards"/>.
    /// </summary>
    /// <remarks>
    /// The state moves only forward: from <see cref="Running"/> to <see cref="ShuttingDown"/>,
    /// then to <see cref="ShutDown"/>. While it runs, each submit and each read is an operation of its own.
    /// </remarks>
    public enum LeaderboardsState
    {
        /// <summary>
        /// The leaderboards take commands. Each command needs a signed-in player.
        /// </summary>
        Running = 0,

        /// <summary>
        /// The leaderboards shut down. They refuse new commands, and they wait for the PlayFab calls that they started.
        /// </summary>
        ShuttingDown = 1,

        /// <summary>
        /// The leaderboards have shut down. The state does not change any more.
        /// After a forced shutdown, <see cref="PlayerLeaderboards.IsShutDown"/>
        /// becomes true when every PlayFab call that they started has ended.
        /// </summary>
        ShutDown = 2,
    }
}
