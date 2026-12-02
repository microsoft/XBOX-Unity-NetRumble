// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Tuning/ShipTuning.cs at ff49202 (MIT).
#nullable enable

namespace NetRumble.Core.Tuning
{
    /// <summary>
    /// Designer-tunable ship stats, ported from <c>scripts/gameplay/tuning/ship_tuning.gd</c>.
    /// </summary>
    /// <remarks>
    /// Instances are immutable. <see cref="TuningLibrary.Ship"/> holds the values of
    /// <c>assets/tuning/ship_tuning.tres</c>.
    /// </remarks>
    public sealed class ShipTuning
    {
        // Movement

        /// <summary>Acceleration applied per second while the stick is fully deflected.</summary>
        public float SpeedMax { get; init; }

        public float VelocityMax { get; init; }

        /// <summary>Fraction of current velocity shed per second.</summary>
        public float VelocityDecayRate { get; init; }

        public float RotationPerSecond { get; init; }

        /// <summary>Below this angular error the ship stops correcting its heading.</summary>
        public float AngleThreshold { get; init; }

        /// <summary>Squared speed above which the thruster sprite appears.</summary>
        public float ThrusterVelocityThresholdSquared { get; init; }

        // Durability

        public float HealthMax { get; init; }

        public float ShieldMax { get; init; }

        public float ShieldRechargeRate { get; init; }

        public float ShieldRechargeDelay { get; init; }

        public float InvulnerableTimerMax { get; init; }

        public float Mass { get; init; }

        public float Radius { get; init; }

        /// <summary>Ships shrink slightly once their shield is down.</summary>
        public float RadiusNoShield { get; init; }

        // Weapons

        /// <summary>
        /// Unused, as in Godot: the fire rate comes from the weapon.
        /// </summary>
        public float WeaponFireRate { get; init; }

        /// <inheritdoc cref="WeaponFireRate"/>
        public float FireRateTripleLaser { get; init; }

        /// <inheritdoc cref="WeaponFireRate"/>
        public float FireRateRocket { get; init; }

        /// <summary>Squared stick deflection required to count as "firing".</summary>
        public float FireThresholdSquared { get; init; }

        public float MineDeployRate { get; init; }

        // Presentation

        public float ShieldAlphaMax { get; init; }

        public float TextureDimension { get; init; }

        public float ShieldTextureDimension { get; init; }

        public float ThrusterTextureDimension { get; init; }

        /// <summary>Collision radius for the ship's current shield value.</summary>
        /// <remarks>
        /// As in Godot, any shield at all keeps the ship at its full radius.
        /// The shrink happens only once the shield is fully depleted.
        /// </remarks>
        public float RadiusFor(float shield) => shield > 0.0f ? Radius : RadiusNoShield;
    }
}
