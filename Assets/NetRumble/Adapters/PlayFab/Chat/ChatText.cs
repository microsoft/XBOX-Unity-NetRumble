using System;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Chat
{
    /// <summary>
    /// A typed text that the local player received from a remote player, with the sender's authenticated identity.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="Sender"/> is the PlayFab entity that Party authenticated for the sender's chat control.
    /// The text never states its own sender, so no player can send a text in the name of another player.
    /// </para>
    /// <para>
    /// The chat gives it to <see cref="IPlayerChatListener.OnTextReceived"/> after the game's text check accepted
    /// the text. Use it only during that call. Copy the text into a buffer that you own with <see cref="CopyTo"/>.
    /// The text is text from a player: never put it in rich text, and clean it before you log it.
    /// </para>
    /// </remarks>
    public readonly struct ChatText
    {
        private readonly string _text;

        internal ChatText(in EntityId sender, XboxUserId senderXboxUserId, string text)
        {
            Sender = sender;
            SenderXboxUserId = senderXboxUserId;
            _text = text;
        }

        /// <summary>
        /// Gets the PlayFab entity that Party authenticated for the sender.
        /// </summary>
        public EntityId Sender { get; }

        /// <summary>
        /// Gets the sender's Xbox user ID when the PlayFab adapter confirmed the sender's claim, or the default value.
        /// </summary>
        public XboxUserId SenderXboxUserId { get; }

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
