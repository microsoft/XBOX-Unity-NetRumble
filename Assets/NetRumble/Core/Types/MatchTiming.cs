// The waits of a match, for loading, for the countdown and for a respawn, and the fixed simulation rate.
// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Types/NRConst.cs at ff49202 (MIT).
// Ported from Godot NetRumble nr_const.gd and project.godot.
#nullable enable

namespace NetRumble.Core
{
    /// <summary>
    /// How long a match waits before each of its steps, and how often its simulation steps.
    /// </summary>
    public static class MatchTiming
    {
        /// <summary>Grace period for every player to finish loading before the match proceeds.</summary>
        public const float SimulationDelayPlayersLoadingSeconds = 60.0f;

        /// <summary>Single countdown after the world is laid out and before the match goes live.</summary>
        public const float SimulationDelayStartingSeconds = 5.0f;

        /// <summary>How long a destroyed ship waits before it respawns.</summary>
        public const float ShipRespawnDelaySeconds = 5.0f;

        /// <summary>
        /// The fixed simulation rate. Godot's <c>project.godot</c> sets no physics rate, so
        /// its default of 60 applies. The Unity layer sets its fixed
        /// time step from this value and passes it to <see cref="MatchDirector.Tick"/>.
        /// </summary>
        public const int SimulationTicksPerSecond = 60;
    }
}
