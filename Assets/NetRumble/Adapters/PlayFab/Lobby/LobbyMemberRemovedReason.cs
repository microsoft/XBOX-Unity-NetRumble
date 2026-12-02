namespace NetRumble.Adapters.PlayFab.Lobby
{
    /// <summary>
    /// Why a member left a lobby.
    /// </summary>
    public enum LobbyMemberRemovedReason
    {
        /// <summary>
        /// Another member left the lobby, or the owner removed that member. PlayFab does not say which.
        /// </summary>
        RemoteMemberLeft = 0,

        /// <summary>
        /// The local player left the lobby.
        /// </summary>
        LocalPlayerLeft = 1,

        /// <summary>
        /// The owner of the lobby removed the local player.
        /// </summary>
        LocalPlayerRemoved = 2,
    }
}
