// Ported from Godot NetRumble aim_reticle.gd.
#nullable enable

namespace NetRumble.Core
{
    /// <summary>
    /// The mouse aiming reticle's look, from <c>scripts/gameplay/aim_reticle.gd</c>.
    /// </summary>
    /// <remarks>
    /// The reticle is drawn rather than textured, so these values are its whole design. The
    /// Unity layer draws it; the values live here so that they have one home.
    /// </remarks>
    public static class AimReticleConst
    {
        /// <summary>Ring radius in world units.</summary>
        public const float Radius = 17.0f;

        /// <summary>Length of each of the four ticks outside the ring.</summary>
        public const float TickLength = 7.0f;

        /// <summary>How far the ticks sit outside the ring.</summary>
        public const float TickGap = 4.0f;

        public const float LineWidth = 2.0f;

        public const float CenterDotRadius = 1.75f;

        public static readonly RgbaColor IdleColor = RgbaColor.FromFloat(0.72f, 0.78f, 1.0f, 0.72f);

        public static readonly RgbaColor FiringColor = RgbaColor.FromFloat(1.0f, 0.45f, 0.35f, 0.95f);

        /// <summary>
        /// How far the ring contracts while the fire button is held, as a fraction of <see cref="Radius"/>.
        /// </summary>
        public const float FiringScale = 0.82f;

        /// <summary>How quickly the ring converges on its firing or idle size, per second.</summary>
        public const float ScaleSmoothing = 18.0f;

        /// <summary>Degrees per second the tick ring rotates while firing.</summary>
        public const float FiringSpin = 90.0f;
    }
}
