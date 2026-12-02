namespace NetRumble.Adapters.PlayFab.Chat
{
    /// <summary>
    /// The kind of audio that Party transcribed for a <see cref="VoiceCaption"/>.
    /// </summary>
    /// <remarks>
    /// Party gives the values (<c>PartyAudioSourceType</c> in the GDK
    /// header <c>Party.h</c>). A game can show the two kinds differently.
    /// </remarks>
    public enum CaptionSource
    {
        /// <summary>
        /// Party gave a kind that this version does not know.
        /// </summary>
        Unknown = 0,

        /// <summary>
        /// The voice that the microphone of the speaker captured.
        /// </summary>
        Microphone = 1,

        /// <summary>
        /// Speech that Party made from the text of the speaker, for a speaker who uses text-to-speech in voice chat.
        /// </summary>
        TextToSpeech = 2,
    }
}
