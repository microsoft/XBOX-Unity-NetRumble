namespace NetRumble.Adapters.PlayFab.Chat
{
    /// <summary>
    /// The states of the <see cref="PlayerChat"/>.
    /// </summary>
    public enum PlayerChatState
    {
        /// <summary>
        /// The Party owner has no ready local player, so the local player has no chat control. The chat waits.
        /// </summary>
        NoChatControl = 0,

        /// <summary>
        /// The local player has a chat control. The chat sends and receives typed text,
        /// and it connects the chat control to each Party network that the local player joins.
        /// </summary>
        Ready = 1,

        /// <summary>
        /// The chat has shut down. The state does not change any more.
        /// </summary>
        ShutDown = 2,
    }
}
