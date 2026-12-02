namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// The checked pool sizes of the settings.
    /// </summary>
    /// <remarks>
    /// Each size is from 1 to <see cref="SlotAllocator.MaxCapacity"/>.
    /// The PlayFab adapter makes each pool at start-up, and a full pool never grows by itself.
    /// </remarks>
    public readonly struct KitPoolSizes
    {
        internal KitPoolSizes(int operations, int listeners, int logMessages)
        {
            Operations = operations;
            Listeners = listeners;
            LogMessages = logMessages;
        }

        /// <summary>
        /// Gets the largest number of live operations of a feature that has no
        /// settings type of its own, and of the SDK tasks that the feature waits for.
        /// </summary>
        /// <remarks>
        /// The sign-in uses it. Party chat, the leaderboards and the lobbies take their
        /// sizes from their own settings types, <see cref="Chat.PlayerChatSettings"/>,
        /// <see cref="Leaderboards.LeaderboardsSettings"/> and <see cref="Lobby.LobbySettings"/>.
        /// </remarks>
        public int Operations { get; }

        /// <summary>
        /// Gets the largest number of listeners that the game can add to a
        /// listener registry of a feature that has no settings type of its own.
        /// </summary>
        /// <remarks>
        /// No feature of this version uses it. Party chat and the lobbies take their listener capacities from
        /// <see cref="Chat.PlayerChatSettings"/> and <see cref="Lobby.LobbySettings"/>.
        /// </remarks>
        public int Listeners { get; }

        /// <summary>
        /// Gets the largest number of log messages that the PlayFab adapter keeps between two writes to the Unity
        /// console.
        /// </summary>
        public int LogMessages { get; }
    }
}
