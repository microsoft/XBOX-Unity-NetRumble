// One message that arrived in the PlayFab adapter's Party network: its authenticated sender, its delivery and its
// bytes.

using System;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Networking
{
    /// <summary>
    /// One message that the local player received in the <see cref="PartyNetwork"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The network reads each message from Party's buffer while it processes Party's state changes,
    /// and it copies the message once into a buffer that it reuses for every message.
    /// So the bytes are valid only during <see cref="IPartyMessageReceiver.TryReceive"/>.
    /// This is a ref struct, so the compiler stops code that keeps it after the call. Copy the bytes that you keep.
    /// </para>
    /// <para>
    /// The bytes come from another player. Check their length and their content before you use them.
    /// </para>
    /// </remarks>
    public readonly ref struct PartyMessage
    {
        internal PartyMessage(in NetworkPlayer sender, PartyMessageDelivery delivery, ReadOnlySpan<byte> bytes)
        {
            Sender = sender;
            Delivery = delivery;
            Bytes = bytes;
        }

        /// <summary>
        /// Gets the sender: the PlayFab entity that Party authenticated
        /// for the sender's endpoint, and the sender's peer ID.
        /// </summary>
        public NetworkPlayer Sender { get; }

        /// <summary>
        /// Gets how Party delivered the message.
        /// </summary>
        /// <remarks>
        /// Party may deliver a best-effort message as guaranteed, but never a guaranteed message as best effort
        /// (the GDK header <c>Party.h</c>, <c>PartyMessageReceivedOptions</c>).
        /// </remarks>
        public PartyMessageDelivery Delivery { get; }

        /// <summary>
        /// Gets the bytes of the message, as the sender gave them to
        /// <see cref="PartyNetwork.SendTo"/> or <see cref="PartyNetwork.SendToAll"/>.
        /// </summary>
        public ReadOnlySpan<byte> Bytes { get; }

        /// <summary>
        /// Gets a value that is true when Party delivered the message as guaranteed.
        /// </summary>
        /// <remarks>
        /// When the receiver refuses a guaranteed message, the PlayFab adapter leaves
        /// the network (<see cref="NetworkEndReason.ReliableMessageRefused"/>).
        /// </remarks>
        public bool IsReliable
        {
            [HotPath]
            get => Delivery == PartyMessageDelivery.Reliable || Delivery == PartyMessageDelivery.ReliableSequenced;
        }
    }
}
