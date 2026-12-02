// How often the host sends world snapshots and the match clock, and how often a client sends its input.
// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Types/NRConst.cs at ff49202 (MIT).
// Ported from Godot NetRumble nr_const.gd.
#nullable enable

namespace NetRumble.Core
{
    /// <summary>
    /// How many times per second the host and the clients send their regular messages.
    /// </summary>
    public static class NetworkRates
    {
        /// <summary>Host broadcasts an authoritative world snapshot at this rate.</summary>
        public const float WorldSnapshotsPerSecond = 30.0f;

        /// <summary>
        /// Host broadcasts the authoritative match clock at this rate so client HUD timers
        /// stay locked to it.
        /// </summary>
        public const float MatchClockBroadcastsPerSecond = 2.0f;

        /// <summary>
        /// Clients push their input to the host at this rate, matched to the simulation rate
        /// so the host has a fresh sample for every step.
        /// </summary>
        public const float InputSendsPerSecond = 60.0f;
    }
}
