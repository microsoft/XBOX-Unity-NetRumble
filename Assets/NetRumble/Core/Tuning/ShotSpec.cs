// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Tuning/ShotSpec.cs at ff49202 (MIT).
#nullable enable

using System;

namespace NetRumble.Core.Tuning
{
    /// <summary>
    /// The shot-affecting half of a <see cref="WeaponDefinition"/>, resolved by the authority
    /// and replicated verbatim with every projectile spawn.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Ported from Godot's <c>WeaponDefinition.to_shot_spec()</c>.
    /// Clients never look a weapon up: they are told, per shot, exactly what the authority
    /// built. That keeps the two sides in step even when a client runs a build whose weapon
    /// table has been retuned.
    /// </para>
    /// <para>
    /// Every field is attacker-controlled on receipt. <see cref="Sanitized"/> is the single
    /// place that is enforced.
    /// </para>
    /// </remarks>
    public readonly struct ShotSpec : IEquatable<ShotSpec>
    {
        /// <summary>Upper bound on every multiplier, and on the derived body values.</summary>
        /// <remarks>
        /// The largest scale in the shipped table is the railgun's 5x speed, so this leaves
        /// headroom for retuning while still bounding what a hostile peer can ask for.
        /// </remarks>
        public const float MaxScale = 16.0f;

        /// <summary>Upper bound on pierce and bounce counts.</summary>
        /// <remarks>
        /// Bounces are the dangerous one: each reflection keeps a shot alive that would
        /// otherwise have been retired. The table's maximum is the railgun's 8 pierce.
        /// </remarks>
        public const int MaxHits = 32;

        /// <summary>
        /// The smallest a multiplicative scale may be. Not zero: a zero scale makes a
        /// projectile that is alive, replicated and inert, which is harder to recognise as
        /// wrong than one that is simply out of range.
        /// </summary>
        public const float MinScale = 0.01f;

        public ShotSpec(
            float damageScale,
            float speedScale,
            float rangeScale,
            float radiusScale,
            float splashRadius,
            int pierce,
            int bounces,
            float homingRate,
            float spriteScale,
            float lightRadius,
            float lightEnergy,
            RgbaColor shotColor)
        {
            DamageScale = damageScale;
            SpeedScale = speedScale;
            RangeScale = rangeScale;
            RadiusScale = radiusScale;
            SplashRadius = splashRadius;
            Pierce = pierce;
            Bounces = bounces;
            HomingRate = homingRate;
            SpriteScale = spriteScale;
            LightRadius = lightRadius;
            LightEnergy = lightEnergy;
            ShotColor = shotColor;
        }

        /// <summary>
        /// The spec of a shot that no weapon fired, such as a mine laid with the deploy
        /// button. Godot clears a pooled body to these values, which is why such a shot casts
        /// no light.
        /// </summary>
        public static ShotSpec Default { get; } = new ShotSpec(
            1.0f, 1.0f, 1.0f, 1.0f, -1.0f, 0, 0, 0.0f, 1.0f, 0.0f, 1.0f, new RgbaColor(0, 0, 0, 0));

        public float DamageScale { get; }

        public float SpeedScale { get; }

        public float RangeScale { get; }

        public float RadiusScale { get; }

        public float SplashRadius { get; }

        public int Pierce { get; }

        public int Bounces { get; }

        public float HomingRate { get; }

        public float SpriteScale { get; }

        public float LightRadius { get; }

        public float LightEnergy { get; }

        public RgbaColor ShotColor { get; }

        public static bool operator ==(ShotSpec left, ShotSpec right) => left.Equals(right);

        public static bool operator !=(ShotSpec left, ShotSpec right) => !left.Equals(right);

        /// <summary>
        /// A copy with the firing ship's buffs folded in, so they ride the spawn message and
        /// clients build identical shots.
        /// </summary>
        public ShotSpec WithOwnerBuffs(float damageMultiplier, int extraBounces) => new ShotSpec(
            DamageScale * damageMultiplier,
            SpeedScale,
            RangeScale,
            RadiusScale,
            SplashRadius,
            Pierce,
            Bounces + extraBounces,
            HomingRate,
            SpriteScale,
            LightRadius,
            LightEnergy,
            ShotColor);

        /// <summary>
        /// Returns a copy with every field forced into a range the simulation can survive.
        /// </summary>
        /// <remarks>
        /// Non-finite values matter most: a NaN scale propagates into the body's position and
        /// poisons every snapshot built from it. They are replaced with the default rather
        /// than rejected, because dropping the spawn would desynchronise the pools.
        /// </remarks>
        public ShotSpec Sanitized() => new ShotSpec(
            Scale(DamageScale, 1.0f),
            Scale(SpeedScale, 1.0f),
            Scale(RangeScale, 1.0f),
            Scale(RadiusScale, 1.0f),
            float.IsFinite(SplashRadius) ? Math.Clamp(SplashRadius, -1.0f, 4096.0f) : -1.0f,
            Math.Clamp(Pierce, 0, MaxHits),
            Math.Clamp(Bounces, 0, MaxHits),
            NonNegative(HomingRate, 0.0f),
            Scale(SpriteScale, 1.0f),
            float.IsFinite(LightRadius) ? Math.Clamp(LightRadius, 0.0f, 4096.0f) : 0.0f,
            NonNegative(LightEnergy, 1.0f),
            ShotColor);

        public bool Equals(ShotSpec other)
            => DamageScale.Equals(other.DamageScale)
                && SpeedScale.Equals(other.SpeedScale)
                && RangeScale.Equals(other.RangeScale)
                && RadiusScale.Equals(other.RadiusScale)
                && SplashRadius.Equals(other.SplashRadius)
                && Pierce == other.Pierce
                && Bounces == other.Bounces
                && HomingRate.Equals(other.HomingRate)
                && SpriteScale.Equals(other.SpriteScale)
                && LightRadius.Equals(other.LightRadius)
                && LightEnergy.Equals(other.LightEnergy)
                && ShotColor.Equals(other.ShotColor);

        public override bool Equals(object? obj) => obj is ShotSpec other && Equals(other);

        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(DamageScale);
            hash.Add(SpeedScale);
            hash.Add(RangeScale);
            hash.Add(RadiusScale);
            hash.Add(SplashRadius);
            hash.Add(Pierce);
            hash.Add(Bounces);
            hash.Add(HomingRate);
            hash.Add(SpriteScale);
            hash.Add(LightRadius);
            hash.Add(LightEnergy);
            hash.Add(ShotColor);
            return hash.ToHashCode();
        }

        /// <summary>Clamps a multiplier that must stay strictly positive to remain meaningful.</summary>
        private static float Scale(float value, float fallback)
            => float.IsFinite(value) ? Math.Clamp(value, MinScale, MaxScale) : fallback;

        /// <summary>
        /// Clamps a value for which zero is a legitimate answer - a homing rate of zero is a
        /// shot that does not steer, and a light energy of zero is one that does not glow.
        /// </summary>
        private static float NonNegative(float value, float fallback)
            => float.IsFinite(value) ? Math.Clamp(value, 0.0f, MaxScale) : fallback;
    }
}
