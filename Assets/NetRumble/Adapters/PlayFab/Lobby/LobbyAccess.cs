namespace NetRumble.Adapters.PlayFab.Lobby
{
    /// <summary>
    /// Who can find and join a lobby.
    /// </summary>
    public enum LobbyAccess
    {
        /// <summary>
        /// Every player can find the lobby in a search and join it.
        /// </summary>
        Public = 0,

        /// <summary>
        /// Only friends of the lobby's members can find the lobby in a search and join it.
        /// </summary>
        /// <remarks>
        /// PlayFab counts only a friendship in both directions.
        /// </remarks>
        Friends = 1,

        /// <summary>
        /// No search finds the lobby. A player joins it only with
        /// its connection string, for example from an invitation.
        /// </summary>
        Private = 2,
    }
}
