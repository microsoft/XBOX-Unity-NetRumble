using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Chat
{
    /// <summary>
    /// The listener of the captions of the <see cref="PlayerChat"/>.
    /// Add it once with <see cref="PlayerChat.CaptionListeners"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The chat calls it on the main thread, during the pump, while the Party owner reads Party's state changes.
    /// The data of a call is valid only during the call.
    /// </para>
    /// <para>
    /// The chat calls it only while <see cref="PlayerChat.CaptionMode"/> asks for captions and the game allows chat,
    /// and only for a remote player whom the local player may hear: the chat rules allow voice with the player,
    /// and the local player did not mute the player.
    /// </para>
    /// <para>
    /// The listener must not throw. It may call the chat, for example to turn the captions off.
    /// </para>
    /// </remarks>
    public interface ICaptionListener
    {
        /// <summary>
        /// Called when Party transcribed a phrase of a remote player's voice.
        /// </summary>
        /// <param name="caption">The phrase and its speaker's authenticated identity. Copy what you keep.</param>
        [HotPath]
        void OnCaptionReceived(in VoiceCaption caption);

        /// <summary>
        /// Called when Party could not transcribe a phrase of a remote player's voice.
        /// </summary>
        /// <param name="speaker">The PlayFab entity that Party authenticated for the speaker.</param>
        /// <remarks>
        /// Party recommends that a game tells the player when captions fail
        /// (<c>PartyVoiceChatTranscriptionReceivedStateChange</c> in the GDK header <c>Party.h</c>).
        /// </remarks>
        [HotPath]
        void OnCaptionFailed(in EntityId speaker);
    }
}
