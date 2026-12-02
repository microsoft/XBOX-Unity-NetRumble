using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Chat
{
    /// <summary>
    /// The listener of the <see cref="PlayerChat"/>. Add it once with <see cref="PlayerChat.Listeners"/>.
    /// </summary>
    /// <remarks>
    /// The chat calls it on the main thread, during the pump. The data of a call is valid only during the call.
    /// The listener must not throw. It may call the chat, for example to send a text.
    /// </remarks>
    public interface IPlayerChatListener
    {
        /// <summary>
        /// Called when the local player received a typed text that the game's text check accepted.
        /// </summary>
        /// <param name="text">The text and its sender's authenticated identity. Copy what you keep.</param>
        /// <remarks>
        /// The chat gives only a text from a player whom the chat rules allow text with,
        /// at the time of the call. A text from a player who left,
        /// or whose text the rules stopped while the check ran, never reaches the listener.
        /// </remarks>
        [HotPath]
        void OnTextReceived(in ChatText text);
    }
}
