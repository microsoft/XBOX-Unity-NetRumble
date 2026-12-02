namespace NetRumble.Adapters.PlayFab.Chat
{
    /// <summary>
    /// The voice state of a remote player for the local player, for a talking indicator.
    /// </summary>
    /// <remarks>
    /// Party gives the values (<c>PartyChatControlChatIndicator</c> in the GDK header <c>Party.h</c>).
    /// They change often, so read them each frame that you show them.
    /// </remarks>
    public enum ChatIndicator
    {
        /// <summary>
        /// The local player has no chat control, or Party could not give the state.
        /// </summary>
        Unknown = 0,

        /// <summary>
        /// The player is not talking.
        /// </summary>
        Silent = 1,

        /// <summary>
        /// The player is talking.
        /// </summary>
        Talking = 2,

        /// <summary>
        /// The chat permissions do not let the player's voice reach the local player,
        /// for example because the chat rules deny voice.
        /// </summary>
        VoiceOff = 3,

        /// <summary>
        /// The local chat control muted the player's voice: the local player muted the player, or the chat rules did.
        /// </summary>
        Muted = 4,

        /// <summary>
        /// The player has no microphone.
        /// </summary>
        NoInput = 5,

        /// <summary>
        /// The player has a microphone, and the player muted it.
        /// </summary>
        RemoteMuted = 6,
    }
}
