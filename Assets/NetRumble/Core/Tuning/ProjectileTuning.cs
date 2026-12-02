// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Tuning/ProjectileTuning.cs at ff49202 (MIT).
#nullable enable

namespace NetRumble.Core.Tuning
{
    /// <summary>
    /// Designer-tunable projectile stats, ported from
    /// <c>scripts/gameplay/tuning/projectile_tuning.gd</c>.
    /// </summary>
    /// <remarks>
    /// One instance per projectile body (laser, mine, rocket), matching the Godot layout.
    /// The drift values are mine-only and stay at zero for the others. Instances are
    /// immutable.
    /// </remarks>
    public sealed class ProjectileTuning
    {
        public ProjectileType ProjectileType { get; init; }

        // Body

        /// <summary>
        /// Feeds explosion falloff only: the body itself carries a negligible contact mass.
        /// </summary>
        public float Mass { get; init; }

        public float Radius { get; init; }

        public float Velocity { get; init; }

        public float Health { get; init; }

        /// <summary>Seconds before the projectile expires on its own.</summary>
        public float Duration { get; init; }

        // Damage

        public float DamageAmount { get; init; }

        /// <summary>Zero means a direct hit only, with no area-of-effect falloff.</summary>
        public float DamageRadius { get; init; }

        public bool CanDamageOwner { get; init; }

        // Drift (mine only)

        /// <summary>Fraction of velocity shed per second until the mine anchors.</summary>
        public float DragPerSecond { get; init; }

        /// <summary>Squared speed below which the mine anchors in place.</summary>
        public float MinimumVelocitySquared { get; init; }

        /// <summary>Constant spin, in radians per second.</summary>
        public float RotationSpeed { get; init; }

        // Presentation

        /// <summary>
        /// Key into the Unity layer's texture registry. The Godot resource held a texture;
        /// the engine-free core refers to art by key.
        /// </summary>
        public string Texture { get; init; } = string.Empty;

        /// <summary>
        /// Extra sprite rotation, for art that is not drawn nose-up. The body itself always
        /// faces the direction the projectile travels.
        /// </summary>
        public float SpriteRotation { get; init; }
    }
}
