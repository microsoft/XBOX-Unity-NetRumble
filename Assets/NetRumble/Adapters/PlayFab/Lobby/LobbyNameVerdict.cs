namespace NetRumble.Adapters.PlayFab.Lobby
{
    /// <summary>
    /// The answer of the game's lobby name check.
    /// </summary>
    /// <remarks>
    /// The default value is <see cref="NotChecked"/>,
    /// so a check that gives no answer keeps the name unsent and unshown.
    /// </remarks>
    public enum LobbyNameVerdict
    {
        /// <summary>
        /// The game has not checked the name yet. The PlayFab adapter does not send or show it. A retry may help later.
        /// </summary>
        NotChecked = 0,

        /// <summary>
        /// The game allows the name. The PlayFab adapter may send it or show it.
        /// </summary>
        Allowed = 1,

        /// <summary>
        /// The game refuses the name. The PlayFab adapter does not send or show it.
        /// </summary>
        Refused = 2,
    }
}
