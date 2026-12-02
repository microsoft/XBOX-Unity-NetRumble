namespace NetRumble.Adapters.PlayFab.Networking
{
    /// <summary>
    /// The states of the <see cref="PartyOwner"/>.
    /// </summary>
    public enum PartyOwnerState
    {
        /// <summary>
        /// No local player. PlayFab Party is not initialized.
        /// </summary>
        NoLocalPlayer = 0,

        /// <summary>
        /// The PlayFab adapter adds the local player: Party has the local user, and Party creates its chat control.
        /// </summary>
        AddingLocalPlayer = 1,

        /// <summary>
        /// The local player is ready: Party has the local user and its chat control.
        /// </summary>
        LocalPlayerReady = 2,

        /// <summary>
        /// The PlayFab adapter removes the local player. Then it cleans Party up.
        /// </summary>
        RemovingLocalPlayer = 3,

        /// <summary>
        /// The Party owner shuts down.
        /// </summary>
        ShuttingDown = 4,

        /// <summary>
        /// The Party owner has shut down, and Party is cleaned up. The state does not change any more.
        /// </summary>
        /// <remarks>
        /// <see cref="PartyOwner.IsShutDown"/> becomes true later when
        /// a privacy call of Unity's GDK package can still call back.
        /// </remarks>
        ShutDown = 5,
    }
}
