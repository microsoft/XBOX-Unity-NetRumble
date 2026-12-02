namespace NetRumble.Adapters.PlayFab.Chat
{
    /// <summary>
    /// The voice state of the local player, for a talking indicator.
    /// </summary>
    /// <remarks>
    /// Party gives the values (<c>PartyLocalChatControlChatIndicator</c> in the GDK header <c>Party.h</c>).
    /// They change often, so read them each frame that you show them.
    /// </remarks>
    public enum LocalChatIndicator
    {
        /// <summary>
        /// The local player has no chat control, or Party could not give the state.
        /// </summary>
        Unknown = 0,

        /// <summary>
        /// The local player is not talking.
        /// </summary>
        Silent = 1,

        /// <summary>
        /// The local player is talking, and the microphone captures the voice.
        /// </summary>
        Talking = 2,

        /// <summary>
        /// The microphone is muted, so it captures nothing.
        /// </summary>
        Muted = 3,

        /// <summary>
        /// Party has no microphone for the local player, or the microphone failed to start.
        /// </summary>
        NoInput = 4,
    }
}
