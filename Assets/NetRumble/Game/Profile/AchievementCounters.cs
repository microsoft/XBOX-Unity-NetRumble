// The lifetime counters of the achievements of one player, as one value: what the save stats.json keeps.
// Ported from Godot NetRumble achievement_tracker.gd.
#nullable enable

namespace NetRumble.Game.Profile
{
    /// <summary>
    /// The lifetime counters of the achievements of one player, as one value: what the save <c>stats.json</c> keeps.
    /// </summary>
    /// <remarks>
    /// Six counters are counts. <see cref="WeaponsFired"/>, <see cref="BuffsCollected"/> and
    /// <see cref="ModesCompleted"/> are sets, with one bit for each value of <c>WeaponType</c>,
    /// <c>BuffType</c> and <c>GameModeType</c>, as in Godot NetRumble. The default value has no count and no bit.
    /// <see cref="AchievementTracker.Load"/> keeps no negative count and no bit outside its enumeration.
    /// </remarks>
    public readonly struct AchievementCounters
    {
        /// <summary>The matches that the player finished, Practice too.</summary>
        public long MatchesCompleted { get; init; }

        /// <summary>The matches that the player won: first place, with 2 or more players.</summary>
        public long Wins { get; init; }

        /// <summary>The wins with no death of the player in the match.</summary>
        public long FlawlessWins { get; init; }

        /// <summary>The enemy ships that the player destroyed.</summary>
        public long Kills { get; init; }

        /// <summary>The times that the player's ship was destroyed.</summary>
        public long Deaths { get; init; }

        /// <summary>The asteroids that the player's shots broke.</summary>
        public long AsteroidsDestroyed { get; init; }

        /// <summary>The weapon types that the player fired: one bit for each value of <c>WeaponType</c>.</summary>
        public long WeaponsFired { get; init; }

        /// <summary>The buff types that the player collected: one bit for each value of <c>BuffType</c>.</summary>
        public long BuffsCollected { get; init; }

        /// <summary>
        /// The game modes in which the player finished a match with 3 or more human players: one bit for each value of
        /// <c>GameModeType</c>.
        /// </summary>
        public long ModesCompleted { get; init; }

        /// <summary>True when no counter holds a count or a bit, as for a player who has not played yet.</summary>
        public bool IsZero
            => MatchesCompleted == 0
                && Wins == 0
                && FlawlessWins == 0
                && Kills == 0
                && Deaths == 0
                && AsteroidsDestroyed == 0
                && WeaponsFired == 0
                && BuffsCollected == 0
                && ModesCompleted == 0;
    }
}
