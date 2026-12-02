// How the barrier around the world looks: the scale of its sprites, the spin of its corner caps and its wall depth.
// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Types/NRConst.cs at ff49202 (MIT).
// Ported from Godot NetRumble nr_const.gd and barrier.gd.
#nullable enable

namespace NetRumble.Core
{
    /// <summary>
    /// How the barrier around the world looks.
    /// </summary>
    /// <remarks>
    /// The Unity layer draws the barrier. The values live here so that they have one home.
    /// </remarks>
    public static class BarrierArt
    {
        /// <summary>Uniform scale applied to the barrier wall and end-cap sprites.</summary>
        public const float BarrierSpriteScale = 1.65f;

        /// <summary>
        /// How fast the barrier's corner caps spin, in radians per second. The caps stop when
        /// the simulation stops.
        /// </summary>
        public const float BarrierRotationRadiansPerSecond = 0.5f;

        /// <summary>
        /// How far the Godot wall colliders reach outside the play area, in pixels. The
        /// circle physics keeps each body's centre inside the walls instead, so it needs no
        /// thickness. The value stays with the barrier's other values, so that it matches
        /// Godot.
        /// </summary>
        public const float WallThicknessPixels = 400.0f;
    }
}
