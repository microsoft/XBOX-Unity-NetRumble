// The peer ids of the host and of the practice bots, and the most practice bots that a match can have.
// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Types/NRConst.cs at ff49202 (MIT).
// Ported from Godot NetRumble nr_const.gd and net_manager.gd.
#nullable enable

using NetRumble.Platform.Networking;

namespace NetRumble.Core
{
    /// <summary>
    /// The peer ids of the host and of the practice bots, and the most practice bots that a
    /// match can have.
    /// </summary>
    public static class MatchPeers
    {
        /// <summary>Peer id of the host. The transport contract owns the value.</summary>
        public const int HostPeerId = MatchTransport.HostPeerId;

        /// <summary>
        /// Ceiling on AI opponents in a practice match. The lobby roster has eight slots, one
        /// of which is the local player.
        /// </summary>
        public const int MaxPracticeBots = 7;

        /// <summary>
        /// Practice bots are given peer ids counting down from here.
        /// </summary>
        /// <remarks>
        /// Real peer ids are always positive, so a negative id can never collide with one,
        /// and anything that looks a bot up by peer id works with no second code path.
        /// </remarks>
        public const int BotPeerIdBase = -1000;
    }
}
