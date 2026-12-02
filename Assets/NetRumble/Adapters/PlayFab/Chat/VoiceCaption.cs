using System;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Chat
{
    /// <summary>
    /// A phrase of a remote player's voice that Party transcribed for captions,
    /// with the speaker's authenticated identity.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="Speaker"/> is the PlayFab entity that Party authenticated for the speaker's chat control.
    /// </para>
    /// <para>
    /// The chat gives it to <see cref="ICaptionListener.OnCaptionReceived"/>. Use it only during that call.
    /// Copy the text into a buffer that you own with <see cref="CopyTo"/>.
    /// Party masks profanity by default, and the chat never turns the masking off.
    /// The text comes from a player's voice: never put it in rich text, and clean it before you log it.
    /// </para>
    /// </remarks>
    public readonly struct VoiceCaption
    {
        /// <summary>
        /// The largest number of characters in a caption. The chat drops a longer phrase.
        /// </summary>
        /// <remarks>
        /// It is Party's limit, <c>c_maxChatTranscriptionMessageStringLength</c> in the GDK header <c>Party.h</c>.
        /// A buffer of this size takes the text of each caption.
        /// </remarks>
        public const int MaxLength = 1023;

        private readonly string _text;

        internal VoiceCaption(
            in EntityId speaker,
            XboxUserId speakerXboxUserId,
            bool isFinal,
            CaptionSource source,
            string text)
        {
            Speaker = speaker;
            SpeakerXboxUserId = speakerXboxUserId;
            IsFinal = isFinal;
            Source = source;
            _text = text;
        }

        /// <summary>
        /// Gets the PlayFab entity that Party authenticated for the speaker.
        /// </summary>
        public EntityId Speaker { get; }

        /// <summary>
        /// Gets the speaker's Xbox user ID when the PlayFab adapter confirmed the speaker's claim, or the default
        /// value.
        /// </summary>
        public XboxUserId SpeakerXboxUserId { get; }

        /// <summary>
        /// Gets a value that is true for a final phrase, and false for a hypothesis phrase.
        /// </summary>
        /// <remarks>
        /// A hypothesis is a snapshot of a phrase that the speaker has not finished.
        /// The next hypothesis or the final phrase of the same speaker replaces it. Party applies capitals,
        /// punctuation, numerals and the profanity mask to a final phrase (<c>PartyVoiceChatTranscriptionPhraseType</c>
        /// in the GDK header <c>Party.h</c>). The header does not say so for a hypothesis.
        /// </remarks>
        public bool IsFinal { get; }

        /// <summary>
        /// Gets the kind of audio that Party transcribed.
        /// </summary>
        public CaptionSource Source { get; }

        /// <summary>
        /// Gets the number of characters of the text.
        /// </summary>
        public int Length
        {
            [HotPath]
            get => _text is null ? 0 : _text.Length;
        }

        /// <summary>
        /// Copies the text into a buffer that the caller owns.
        /// </summary>
        /// <param name="destination">The buffer. It needs room for <see cref="Length"/> characters.</param>
        /// <param name="charsWritten">The number of characters copied.</param>
        /// <returns>
        /// Success, or <see cref="KitErrorCode.BufferTooSmall"/> when the buffer is too small. Then nothing is copied.
        /// </returns>
        [HotPath]
        public KitResult CopyTo(Span<char> destination, out int charsWritten) =>
            PlayerText.CopyTo(_text.AsSpan(), destination, out charsWritten);
    }
}
