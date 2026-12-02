// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Tuning/PowerUpDefinition.cs at ff49202 (MIT).
// Ported from Godot NetRumble power_up_definition.gd.
#nullable enable

namespace NetRumble.Core.Tuning
{
    /// <summary>
    /// Describes one collectible pickup. Ported from
    /// <c>scripts/gameplay/tuning/power_up_definition.gd</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Pickups come in three flavours - weapons, timed buffs and instant restores - so the
    /// definition carries a <see cref="Kind"/> that says which of the payload fields is
    /// meaningful.
    /// </para>
    /// <para>
    /// The project ships three power-up textures for thirty-two pickups. Every definition
    /// picks one as its silhouette and supplies a <see cref="Tint"/> and a short
    /// <see cref="Label"/>, which the Unity layer draws over the sprite.
    /// </para>
    /// <para>
    /// The defaults below are the Godot script defaults; <see cref="PickupLibrary"/> sets
    /// only what the Godot helpers set. Instances are immutable.
    /// </para>
    /// </remarks>
    public sealed class PowerUpDefinition
    {
        public PowerUpType PowerUpType { get; init; } = PowerUpType.DoubleLaser;

        public PickupKind Kind { get; init; } = PickupKind.Weapon;

        public string DisplayName { get; init; } = string.Empty;

        /// <summary>Key into the Unity layer's texture registry.</summary>
        public string Texture { get; init; } = string.Empty;

        // --- Payload ------------------------------------------------------------

        /// <summary>Meaningful when <see cref="Kind"/> is <see cref="PickupKind.Weapon"/>.</summary>
        public WeaponType WeaponGranted { get; init; } = WeaponType.DoubleLaser;

        /// <summary>Meaningful when <see cref="Kind"/> is <see cref="PickupKind.Buff"/>.</summary>
        public BuffType BuffGranted { get; init; } = BuffType.RapidFire;

        public float BuffDuration { get; init; } = 12.0f;

        /// <summary>
        /// Meaningful when <see cref="Kind"/> is <see cref="PickupKind.Restore"/>. Applied on
        /// top of the collector's current values and clamped to their maxima by the ship.
        /// </summary>
        public float RestoreHealth { get; init; } = 0.0f;

        public float RestoreShield { get; init; } = 0.0f;

        /// <summary>Relative likelihood of this pickup being chosen when a drop spawns.</summary>
        public float SpawnWeight { get; init; } = 1.0f;

        // --- Body ---------------------------------------------------------------

        public float Radius { get; init; } = 20.0f;

        // --- Presentation -------------------------------------------------------

        /// <summary>Sprite tint, and the colour of the light the pickup casts.</summary>
        public RgbaColor Tint { get; init; } = RgbaColor.White;

        /// <summary>
        /// Two or three characters drawn across the pickup so it is identifiable without
        /// dedicated art.
        /// </summary>
        public string Label { get; init; } = string.Empty;

        public float RotationSpeed { get; init; } = 2.0f;

        public float PulseAmplitude { get; init; } = 0.1f;

        public float PulseRate { get; init; } = 0.1f;

        public float LightRadius { get; init; } = 110.0f;
    }
}
