// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Tuning/WeaponDefinition.cs at ff49202 (MIT).
// Ported from Godot NetRumble weapon_definition.gd.
#nullable enable

namespace NetRumble.Core.Tuning
{
    /// <summary>
    /// Everything the simulation needs to know about one of the twenty weapons. Ported from
    /// <c>scripts/gameplay/tuning/weapon_definition.gd</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each weapon is data: how many shots, how they are arranged, and a set of multipliers
    /// applied to the pooled projectile that carries them. <c>World.CreateProjectiles</c> is
    /// a single generic routine that reads this definition for every trigger pull.
    /// </para>
    /// <para>
    /// The multipliers are relative to the projectile's own tuning rather than absolute, so
    /// retuning <see cref="TuningLibrary.Laser"/> still moves every laser-derived weapon.
    /// The defaults below are the Godot script defaults; <see cref="WeaponLibrary"/> sets
    /// only what each Godot table entry sets. Instances are immutable.
    /// </para>
    /// </remarks>
    public sealed class WeaponDefinition
    {
        public WeaponType WeaponType { get; init; } = WeaponType.Laser;

        public string DisplayName { get; init; } = "LASER";

        /// <summary>
        /// Which pool the shots are drawn from. Pools are finite and sized per player, which
        /// is why the high shot-count weapons also have short ranges.
        /// </summary>
        public ProjectileType ProjectileType { get; init; } = ProjectileType.Laser;

        // --- Volley -------------------------------------------------------------

        /// <summary>Number of projectiles per trigger pull.</summary>
        public int ShotCount { get; init; } = 1;

        /// <summary>
        /// Total arc the volley is fanned across, in radians, centred on the aim direction.
        /// </summary>
        public float Spread { get; init; } = 0.0f;

        /// <summary>
        /// Extra random angle applied per shot, in radians. This is what makes a scatter gun
        /// read as a cloud rather than as a rigid fan.
        /// </summary>
        public float SpreadJitter { get; init; } = 0.0f;

        /// <summary>
        /// Perpendicular spacing between shots, in pixels. Used by the wing-mounted weapons
        /// so their shots travel parallel rather than diverging.
        /// </summary>
        public float LateralSpacing { get; init; } = 0.0f;

        /// <summary>Distance ahead of the ship the volley is spawned at.</summary>
        public float MuzzleOffset { get; init; } = 0.0f;

        // --- Timing -------------------------------------------------------------

        /// <summary>Seconds between volleys.</summary>
        public float FireRate { get; init; } = 0.15f;

        /// <summary>
        /// How many volleys the pickup is good for before the ship falls back to the plain
        /// laser. -1 means unlimited.
        /// </summary>
        public int Ammo { get; init; } = -1;

        // --- Shot multipliers ---------------------------------------------------

        public float DamageScale { get; init; } = 1.0f;

        public float SpeedScale { get; init; } = 1.0f;

        /// <summary>Scales the projectile's lifetime, which is what determines its range.</summary>
        public float RangeScale { get; init; } = 1.0f;

        public float RadiusScale { get; init; } = 1.0f;

        /// <summary>
        /// Splash radius in pixels. -1 inherits the projectile tuning's own value, and 0
        /// disables the explosion outright.
        /// </summary>
        public float SplashRadius { get; init; } = -1.0f;

        /// <summary>
        /// Extra bodies the shot passes through before dying. 0 is the normal "dies on first
        /// contact" behaviour.
        /// </summary>
        public int Pierce { get; init; } = 0;

        /// <summary>Times the shot reflects off the barrier instead of dying against it.</summary>
        public int Bounces { get; init; } = 0;

        /// <summary>
        /// Turn rate in radians per second used to steer towards the nearest enemy. 0 is
        /// dumb fire.
        /// </summary>
        public float HomingRate { get; init; } = 0.0f;

        // --- Presentation -------------------------------------------------------

        /// <summary>
        /// Tint applied to the shot. A zero alpha means "use the firing player's colour".
        /// </summary>
        public RgbaColor ShotColor { get; init; } = new RgbaColor(0, 0, 0, 0);

        /// <summary>Multiplies the sprite scale authored for the projectile.</summary>
        public float SpriteScale { get; init; } = 1.0f;

        /// <summary>
        /// Radius of the light each shot casts onto ships and asteroids. 0 leaves the light
        /// switched off.
        /// </summary>
        public float LightRadius { get; init; } = 90.0f;

        /// <summary>Brightness of that light.</summary>
        public float LightEnergy { get; init; } = 1.0f;

        /// <summary>
        /// Packs the shot-affecting fields into the spec that rides the projectile spawn
        /// message, as Godot's <c>to_shot_spec</c> does.
        /// </summary>
        public ShotSpec ToShotSpec() => new ShotSpec(
            DamageScale,
            SpeedScale,
            RangeScale,
            RadiusScale,
            SplashRadius,
            Pierce,
            Bounces,
            HomingRate,
            SpriteScale,
            LightRadius,
            LightEnergy,
            ShotColor);
    }
}
