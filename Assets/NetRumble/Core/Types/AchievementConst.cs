// Ported from Godot NetRumble achievement_tracker.gd.
#nullable enable

namespace NetRumble.Core
{
    /// <summary>
    /// Targets for the counting achievements, from <c>scripts/services/achievement_tracker.gd</c>.
    /// </summary>
    /// <remarks>
    /// These are the numbers that the published achievement descriptions promise, so they
    /// are not tuning values. The achievement tracker in the Unity layer reads them here.
    /// </remarks>
    public static class AchievementConst
    {
        public const int AsteroidTarget = 250;

        public const int KillTarget = 100;

        /// <summary>
        /// "Full House" asks for a populated match, so a match only counts with this many
        /// human players. Without the floor a practice match against bots would satisfy it.
        /// </summary>
        public const int FullHouseMinHumans = 3;

        /// <summary>A win needs someone to beat. Bots count here.</summary>
        public const int WinMinPlayers = 2;
    }
}
