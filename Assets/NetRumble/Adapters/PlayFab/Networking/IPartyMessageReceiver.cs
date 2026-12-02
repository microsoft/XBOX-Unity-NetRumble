// The game's receiver of the PlayFab adapter's Party messages. It takes each message while the pump processes it.

using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Networking
{
    /// <summary>
    /// The game's receiver of the messages that arrive in the <see cref="PartyNetwork"/>.
    /// Give it to <see cref="PartyNetwork.Create"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The network calls it on the main thread, during the pump, once for each message from a remote player.
    /// It never gives the receiver a message of the PlayFab adapter itself, such as the claim of a player's Xbox ID.
    /// </para>
    /// <para>
    /// A game keeps received data in pools of a fixed size. When such a pool is full,
    /// the receiver returns false. The PlayFab adapter then drops a best-effort message, and it counts it in
    /// <see cref="PartyNetwork.DroppedMessageCount"/>. It never drops a reliable message without a word:
    /// it leaves the network with the reason <see cref="NetworkEndReason.ReliableMessageRefused"/>.
    /// </para>
    /// <para>
    /// The receiver must not throw. If it throws, the PlayFab adapter logs the first exception
    /// with its HRESULT and counts the others. It handles the message as refused.
    /// </para>
    /// </remarks>
    public interface IPartyMessageReceiver
    {
        /// <summary>
        /// Takes one message that arrived from a remote player.
        /// </summary>
        /// <param name="message">The message. Its bytes are valid only during the call. Copy what you keep.</param>
        /// <returns>
        /// True when the game took the message. False when the game
        /// cannot take it now, because a fixed pool of the game is full.
        /// </returns>
        /// <remarks>
        /// The receiver may call the network, for example to answer the sender with <see cref="PartyNetwork.SendTo"/>.
        /// </remarks>
        [HotPath]
        bool TryReceive(in PartyMessage message);
    }
}
