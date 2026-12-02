// How Party delivers one message of the PlayFab adapter's Party network: guaranteed or best effort, in order or in any
// order.

namespace NetRumble.Adapters.PlayFab.Networking
{
    /// <summary>
    /// How Party delivers a message to each target.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Party sends every message through its relay server. Guaranteed delivery sends a lost packet again.
    /// When a message with guaranteed delivery still cannot reach a device,
    /// Party disconnects that device from the network (the GDK header <c>Party.h</c>, <c>SendMessage</c>).
    /// Party may deliver a best-effort message as guaranteed, but never a guaranteed message as best effort.
    /// </para>
    /// <para>
    /// Sequential delivery keeps the order of the messages from one sender to one target. A best-effort sequential
    /// message that arrives after a newer one is dropped, so the target never sees an older message after a newer one.
    /// </para>
    /// </remarks>
    public enum PartyMessageDelivery
    {
        /// <summary>
        /// Best effort, in any order. The message may be lost. For one-time effects that carry all their data.
        /// </summary>
        Unreliable = 0,

        /// <summary>
        /// Best effort, in order. The message may be lost, and it never arrives after a newer message from
        /// the same sender. For a stream that the next message replaces, such as input or a world snapshot.
        /// </summary>
        UnreliableSequenced = 1,

        /// <summary>
        /// Guaranteed, in any order. The message arrives once, or Party disconnects the target from the network.
        /// </summary>
        Reliable = 2,

        /// <summary>
        /// Guaranteed and in order. The message arrives once, in the order in which
        /// the sender sent it, or Party disconnects the target from the network.
        /// For state that no later message can rebuild, such as a score or the start of a match.
        /// </summary>
        ReliableSequenced = 3,
    }
}
