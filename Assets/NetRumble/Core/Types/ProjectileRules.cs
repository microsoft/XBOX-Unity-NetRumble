// The projectile rules: the projectiles per player, where a new mine appears and how hard an explosion pushes.
// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Types/NRConst.cs at ff49202 (MIT).
// Ported from Godot NetRumble nr_const.gd.
#nullable enable

namespace NetRumble.Core
{
    /// <summary>
    /// How many projectiles each player can have in the world, where a new mine appears,
    /// and how hard an explosion pushes.
    /// </summary>
    /// <remarks>
    /// The stats of each weapon and projectile are data, in <see cref="Tuning.WeaponLibrary"/>
    /// and <see cref="Tuning.TuningLibrary"/>.
    /// </remarks>
    public static class ProjectileRules
    {
        /// <summary>
        /// How many laser shots each player can have in the world at once. Sized for the worst
        /// case across all twenty weapons: the volley weapons put eight or twelve shots in the
        /// air per trigger pull, and a fully-wound vulcan keeps roughly fifty of its own alive
        /// at once. Running the pool dry is silent, so it is sized conservatively.
        /// </summary>
        public const int MaxLasersPerPlayer = 140;

        /// <summary>How many mines each player can have in the world at once.</summary>
        public const int MaxMinesPerPlayer = 8;

        /// <summary>How many rockets each player can have in the world at once.</summary>
        public const int MaxRocketsPerPlayer = 10;

        /// <summary>The gap between a ship and a mine that it lays, edge to edge, in pixels.</summary>
        public const float MineSpawnDistancePixels = 8.0f;

        /// <summary>
        /// How hard an explosion pushes: the speed, in pixels per second, that each point of
        /// damage adds to the body that it hits.
        /// </summary>
        public const float SpeedDamageRatio = 0.5f;
    }
}
