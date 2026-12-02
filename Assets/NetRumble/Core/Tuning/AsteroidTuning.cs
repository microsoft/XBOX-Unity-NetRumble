// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Tuning/AsteroidTuning.cs at ff49202 (MIT).
#nullable enable

using System;
using System.Collections.Generic;

namespace NetRumble.Core.Tuning
{
    /// <summary>
    /// Designer-tunable asteroid stats, shared by every asteroid size. Ported from
    /// <c>scripts/gameplay/tuning/asteroid_tuning.gd</c>.
    /// </summary>
    /// <remarks>
    /// Instances are immutable. <see cref="TuningLibrary.Asteroid"/> holds the values of
    /// <c>assets/tuning/asteroid_tuning.tres</c>.
    /// </remarks>
    public sealed class AsteroidTuning
    {
        // Movement

        public float VelocityInitialMin { get; init; }

        public float VelocityInitialMax { get; init; }

        /// <summary>Unused, as in Godot.</summary>
        public float VelocityMinThreshold { get; init; }

        public float VelocityDecayRate { get; init; }

        public float VelocityMassRatioToRotationScalar { get; init; }

        // Size

        /// <summary>Radius of the <see cref="AsteroidSize.Tiny"/> tier.</summary>
        /// <remarks>
        /// Each tier is roughly 1.6x the one below it, which keeps a split visibly a step
        /// down without the fragments shrinking to specks after two generations.
        /// </remarks>
        public float RadiusTiny { get; init; }

        public float RadiusSmall { get; init; }

        public float RadiusMedium { get; init; }

        public float RadiusLarge { get; init; }

        public float RadiusHuge { get; init; }

        /// <summary>Health and mass are both derived from the radius.</summary>
        public float RadiusHealthRatio { get; init; }

        public float RadiusMassRatio { get; init; }

        // Splitting

        /// <summary>
        /// Fragments a destroyed asteroid breaks into. The tier below is spawned, so a
        /// <see cref="AsteroidSize.Huge"/> rock ultimately yields <c>SplitCount^4</c> tiny
        /// fragments.
        /// </summary>
        public int SplitCount { get; init; }

        /// <summary>
        /// Fragments are pushed apart from the parent's centre at this speed, on top of
        /// whatever momentum the parent had.
        /// </summary>
        public float SplitSpeedMin { get; init; }

        public float SplitSpeedMax { get; init; }

        /// <summary>
        /// How far out fragments start from the parent's centre, as a fraction of the
        /// child's radius. Below 1.0 they begin overlapping and the solver blows them apart.
        /// </summary>
        public float SplitSpawnSpread { get; init; }

        /// <summary>
        /// Randomness added to each fragment's launch angle, in radians, so a split does not
        /// look like a mechanical rosette.
        /// </summary>
        public float SplitAngleJitter { get; init; }

        // Damage

        public float MomentumDamageScalar { get; init; }

        // Presentation

        /// <summary>
        /// Radius, in texels, of the rock painted inside the asteroid textures. The sprite
        /// is scaled from this so the drawn rock matches the collision circle.
        /// </summary>
        public float TextureRadius { get; init; }

        /// <summary>Texture registry keys, indexed by asteroid variation.</summary>
        public IReadOnlyList<string> Textures { get; init; } = Array.Empty<string>();

        /// <summary>Radius for an asteroid size, falling back to the smallest tier.</summary>
        public float RadiusFor(AsteroidSize size) => size switch
        {
            AsteroidSize.Small => RadiusSmall,
            AsteroidSize.Medium => RadiusMedium,
            AsteroidSize.Large => RadiusLarge,
            AsteroidSize.Huge => RadiusHuge,
            _ => RadiusTiny,
        };

        /// <summary>
        /// The tier a destroyed asteroid of <paramref name="size"/> breaks into, or
        /// <c>null</c> when it is the terminal tier and simply disappears.
        /// </summary>
        public static AsteroidSize? SplitSizeFor(AsteroidSize size)
            => size <= AsteroidSize.Tiny ? null : size - 1;

        /// <summary>
        /// Texture key for a variation index, wrapping so any value is safe. Uses Godot
        /// <c>posmod</c> semantics, so a negative variation cannot index out of bounds.
        /// </summary>
        public string TextureFor(int variation)
        {
            if (Textures.Count == 0)
            {
                return string.Empty;
            }

            var index = ((variation % Textures.Count) + Textures.Count) % Textures.Count;
            return Textures[index];
        }
    }
}
