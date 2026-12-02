// Ported from Godot NetRumble net_manager.gd.
#nullable enable

namespace NetRumble.Platform.Networking
{
    /// <summary>
    /// The fixed values that both NetRumble and the transport adapter must agree on.
    /// </summary>
    public static class MatchTransport
    {
        /// <summary>The peer id of the player who hosts the match network.</summary>
        public const int HostPeerId = 1;

        /// <summary>
        /// The largest message NetRumble sends, header included. The transport delivers every
        /// message up to this size whole, or fails the send loudly; it never cuts one or drops
        /// one without a word. The largest normal message, a world snapshot with every
        /// asteroid, needs about 3,000 bytes.
        /// </summary>
        public const int MaxMessageBytes = 16384;
    }
}
