// The size of the world, the asteroids that it starts with and can hold, and the search for a free spawn point.
// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Types/NRConst.cs at ff49202 (MIT).
// Ported from Godot NetRumble nr_const.gd and world.gd.
#nullable enable

namespace NetRumble.Core
{
    /// <summary>
    /// The size of the world, its asteroid field, and how the world finds a free place for a
    /// new body.
    /// </summary>
    /// <remarks>
    /// The host lays out the world with these values. Its layout message tells the clients
    /// the result.
    /// </remarks>
    public static class WorldLayout
    {
        /// <summary>The width of the world, in pixels.</summary>
        public const int WorldWidthPixels = 2400;

        /// <summary>The height of the world, in pixels.</summary>
        public const int WorldHeightPixels = 2400;

        /// <summary>
        /// Asteroids the world seeds itself with. Rocks break apart, so every one of these
        /// is a seed that multiplies.
        /// </summary>
        public const int AsteroidCount = 12;

        /// <summary>
        /// Hard ceiling on live asteroids. Splits past the cap destroy the rock without
        /// fragments.
        /// </summary>
        public const int MaxAsteroids = 96;

        /// <summary>Clearance kept around a spawn point, on top of the body's radius, in pixels.</summary>
        public const float SpawnPointPaddingPixels = 100.0f;

        /// <summary>
        /// How many random points the world checks for a free place to spawn a body. When
        /// none is free, the body spawns at one more random point.
        /// </summary>
        public const int FindSpawnPointAttempts = 25;
    }
}
