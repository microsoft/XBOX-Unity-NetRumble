namespace NetRumble.Adapters.PlayFab.Lobby
{
    /// <summary>
    /// Why a lobby ended for the local player.
    /// </summary>
    /// <remarks>
    /// <see cref="ILobbyListener.OnLobbyEnded"/> gives this reason once for each lobby handle.
    /// </remarks>
    public enum LobbyEndReason
    {
        /// <summary>
        /// The local player left the lobby.
        /// </summary>
        Left = 0,

        /// <summary>
        /// The creation or the join of the lobby failed. The final result of its operation says why.
        /// </summary>
        Failed = 1,

        /// <summary>
        /// The game canceled the creation or the join, or its deadline passed.
        /// The PlayFab adapter left the lobby when PlayFab made it.
        /// </summary>
        Canceled = 2,

        /// <summary>
        /// The owner of the lobby removed the local player.
        /// </summary>
        Removed = 3,

        /// <summary>
        /// The connection to the lobby ended: the network was lost, or PlayFab deleted the lobby.
        /// Also when the PlayFab SDK threw while it gave the lobby or matchmaking events,
        /// and when the game called <see cref="Matchmaking.PlayerMatchmaking.RestartMultiplayerLibrary"/>
        /// or <see cref="Runtime.KitRuntime.RestartMultiplayerServices"/>:
        /// then the PlayFab adapter stopped the PlayFab Multiplayer library, and the operations that still ran ended
        /// with <see cref="Runtime.KitErrorCode.SdkError"/> or <see cref="Runtime.KitErrorCode.Canceled"/>.
        /// </summary>
        Lost = 4,

        /// <summary>
        /// The player signed out while in the lobby. Then the PlayFab adapter cannot leave the lobby,
        /// because a leave needs the player's entity. So it stopped the PlayFab Multiplayer library,
        /// and the other members saw the player lose the connection.
        /// </summary>
        /// <remarks>
        /// Leave each lobby before the player signs out, so that the other members see a normal leave.
        /// </remarks>
        SignedOut = 5,

        /// <summary>
        /// The platform suspended the game (<see cref="Runtime.KitRuntime.Suspend"/>), so the PlayFab adapter stopped
        /// the PlayFab Multiplayer library without a leave. The other members saw the player lose the connection.
        /// </summary>
        Suspended = 6,
    }
}
