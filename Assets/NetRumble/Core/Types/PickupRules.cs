// The pickup rules: how often pickups drop, how many may wait on the field, and the size of their pool.
// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Types/NRConst.cs at ff49202 (MIT).
// Ported from Godot NetRumble nr_const.gd.
#nullable enable

using System;

namespace NetRumble.Core
{
    /// <summary>
    /// How often pickups drop, how many may wait on the field at once, and the size of the
    /// pickup pool.
    /// </summary>
    /// <remarks>
    /// The Power-Up Frequency setting, from 0 to 1, sets both the drop interval and the cap.
    /// The pickups themselves are data, in <see cref="Tuning.PickupLibrary"/>.
    /// </remarks>
    public static class PickupRules
    {
        /// <summary>
        /// Seconds between drops at the extremes of the Power-Up Frequency setting, from a
        /// sparse drop a minute to a deliberately chaotic one every five seconds.
        /// </summary>
        public const float PowerUpSpawnTimerMinSeconds = 5.0f;

        /// <inheritdoc cref="PowerUpSpawnTimerMinSeconds"/>
        public const float PowerUpSpawnTimerMaxSeconds = 60.0f;

        /// <summary>
        /// How many pickups may be live simultaneously, at those same extremes. The cap
        /// moves with the drop rate because the two describe the same thing from opposite
        /// ends.
        /// </summary>
        public const int MaxActivePowerUpsMin = 2;

        /// <inheritdoc cref="MaxActivePowerUpsMin"/>
        public const int MaxActivePowerUpsMax = 20;

        /// <summary>
        /// Size of the pickup pool. Comfortably above <see cref="MaxActivePowerUpsMax"/> so
        /// a collection and a spawn landing in the same frame always have a free body.
        /// </summary>
        public const int PowerUpPoolSize = 24;

        /// <summary>
        /// Seconds between drops for a normalised (0..1) Power-Up Frequency setting. The
        /// setting reads as "frequency", so 1.0 is the <em>shortest</em> interval.
        /// </summary>
        /// <remarks>Godot computes the interval the same way.</remarks>
        public static float PowerUpSpawnIntervalSeconds(float frequency)
            => CoreMath.Lerp(
                PowerUpSpawnTimerMaxSeconds,
                PowerUpSpawnTimerMinSeconds,
                Math.Clamp(frequency, 0.0f, 1.0f));

        /// <summary>
        /// How many pickups may be uncollected at once for a normalised (0..1) setting. Rounds
        /// half away from zero, as Godot's <c>roundi</c> does.
        /// </summary>
        /// <remarks>Godot computes the count the same way.</remarks>
        public static int MaxActivePowerUps(float frequency)
            => (int)MathF.Round(
                CoreMath.Lerp(MaxActivePowerUpsMin, MaxActivePowerUpsMax, Math.Clamp(frequency, 0.0f, 1.0f)),
                MidpointRounding.AwayFromZero);
    }
}
