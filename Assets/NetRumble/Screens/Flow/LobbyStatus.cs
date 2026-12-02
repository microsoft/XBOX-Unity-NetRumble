// What the lobby's status line says: one value for each lobby state, which the lobby screen words from the strings.
// Ported from Godot NetRumble lobby_screen.gd.
#nullable enable

namespace NetRumble.Screens.Flow
{
    /// <summary>What the status line of the lobby says.</summary>
    /// <remarks>
    /// <para>
    /// The play flow gives the status as a value, and the lobby screen words it from the string
    /// table. Practice uses the first two values. A hosted match and a join use the values up to
    /// <see cref="CountingDown"/>, and a later round of Quick Match uses some of them too. The
    /// values from <see cref="GroupOpening"/> on are the steps of a Quick Match group, as Godot
    /// NetRumble's lobby names them.
    /// </para>
    /// <para>Zero is not a status, so an unset value never reads as one.</para>
    /// </remarks>
    public enum LobbyStatus : byte
    {
        /// <summary>The local player is not ready yet.</summary>
        PressReady = 1,

        /// <summary>Practice: the local player is ready, so the match starts.</summary>
        StartingPractice = 2,

        /// <summary>A hosted match has fewer than two players.</summary>
        WaitingForPlayers = 3,

        /// <summary>Not every player of a hosted match is ready yet.</summary>
        WaitingForReady = 4,

        /// <summary>Every player of a hosted match is ready, so the match starts.</summary>
        StartingMatch = 5,

        /// <summary>The host closes the match to new players before the match starts.</summary>
        Closing = 6,

        /// <summary>The host opens the match to new players again.</summary>
        Reopening = 7,

        /// <summary>The match takes no new players.</summary>
        Closed = 8,

        /// <summary>The host could not start the match. Ready tries again.</summary>
        StartFailed = 9,

        /// <summary>The match starts after a countdown of whole seconds.</summary>
        CountingDown = 10,

        /// <summary>Quick Match: the group's lobby and its network open.</summary>
        GroupOpening = 11,

        /// <summary>Quick Match: a player who joined the group waits for the owner's state.</summary>
        GroupJoining = 12,

        /// <summary>Quick Match: the local player is not ready, and the group searches once everyone is.</summary>
        PressReadyToSearch = 13,

        /// <summary>
        /// Quick Match: the group is full, so it starts a private match without a search once everyone is ready.
        /// </summary>
        GroupFull = 14,

        /// <summary>Quick Match: the last search ended, and Ready searches again.</summary>
        SearchEnded = 15,

        /// <summary>Quick Match: the last private start ended, and Ready searches for a match.</summary>
        PrivateNotStarted = 16,

        /// <summary>Quick Match: the local player is ready, and the group waits for its other players.</summary>
        WaitingForGroup = 17,

        /// <summary>Quick Match: the group gets ready for its search.</summary>
        Freezing = 18,

        /// <summary>Quick Match: the search starts.</summary>
        StartingSearch = 19,

        /// <summary>
        /// Quick Match: the group searches. The lobby names the fewest and the most players of a match.
        /// </summary>
        Searching = 20,

        /// <summary>Quick Match: the owner cancels the search.</summary>
        CancellingSearch = 21,

        /// <summary>Quick Match: the service has not answered the cancel yet, and the player can leave.</summary>
        StillCancellingSearch = 22,

        /// <summary>Quick Match: the group gathers again after a stop.</summary>
        ReturningToGroup = 23,

        /// <summary>Quick Match: the group could not gather again. Ready tries again, and Back leaves.</summary>
        GroupNotReopened = 24,

        /// <summary>Quick Match: the full group starts its private match.</summary>
        StartingPrivateMatch = 25,

        /// <summary>Quick Match: the search found a match, and the players move into it.</summary>
        MatchFound = 26,

        /// <summary>Quick Match: the player leaves the group.</summary>
        LeavingGroup = 27,

        /// <summary>Quick Match: the cleanup of the group failed, so online play needs a restart of the game.</summary>
        CleanupFailed = 28,

        /// <summary>
        /// Quick Match: a later round waits for the host of the play session to come back to the lobby.
        /// </summary>
        WaitingForHost = 29,
    }
}
