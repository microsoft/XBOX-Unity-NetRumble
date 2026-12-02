namespace NetRumble.Adapters.PlayFab.Lobby
{
    /// <summary>
    /// The states of one lobby of <see cref="PlayerLobbies"/>.
    /// </summary>
    /// <remarks>
    /// A lobby moves from <see cref="Creating"/> or <see cref="Joining"/> to <see cref="Joined"/>,
    /// then to <see cref="Leaving"/>, and it ends with <see cref="None"/>. A lobby can also end from each state, for
    /// example when its connection is lost. <see cref="ILobbyListener.OnLobbyEnded"/> tells the game why a lobby ended.
    /// </remarks>
    public enum LobbyState
    {
        /// <summary>
        /// No lobby. The handle is not valid, or its lobby has ended.
        /// </summary>
        None = 0,

        /// <summary>
        /// PlayFab creates the lobby and adds the local player to it.
        /// </summary>
        Creating = 1,

        /// <summary>
        /// The PlayFab adapter finds the lobby of a join code, or PlayFab adds the local player to a lobby.
        /// </summary>
        Joining = 2,

        /// <summary>
        /// The local player is a member of the lobby. Its information and properties are ready.
        /// </summary>
        Joined = 3,

        /// <summary>
        /// The local player leaves the lobby. The PlayFab adapter also leaves a lobby
        /// in this state when the game canceled its creation or its join.
        /// </summary>
        Leaving = 4,
    }
}
