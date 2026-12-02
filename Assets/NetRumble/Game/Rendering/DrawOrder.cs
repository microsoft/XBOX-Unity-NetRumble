// Ported from Godot NetRumble barrier.tscn, ship.tscn, power_up.tscn, aim_reticle.gd and gameplay_screen.gd.
#nullable enable

namespace NetRumble.Game.Rendering
{
    /// <summary>
    /// The sorting order of every world renderer. A higher value draws on top.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Godot sorted by <c>z_index</c> first and by tree order second. These values keep
    /// that order: the barrier at z -10, the contrails at -2, the thrusters at -1, the
    /// field and the effects at 0, the ship overlays and the pickup labels at 1, and the
    /// shields at 2. The particle manager joined the world container after the world, so
    /// effects draw above every body at z 0 and below the overlays.
    /// </para>
    /// <para>
    /// Every world material uses the transparent queue, so Unity sorts the renderers by
    /// these values alone.
    /// </para>
    /// </remarks>
    internal static class DrawOrder
    {
        public const int Starfield = -100;

        public const int BarrierWalls = -50;

        public const int BarrierCaps = -49;

        public const int Contrails = -20;

        public const int Thrusters = -10;

        public const int Asteroids = 0;

        public const int PowerUps = 1;

        public const int Mines = 2;

        /// <summary>The rocket smoke draws behind the rockets, as in Godot.</summary>
        public const int RocketTrails = 3;

        public const int Shots = 4;

        /// <summary>
        /// Ship hulls draw above the field, because Godot added the asteroids to the tree
        /// before the ships (MonoGame <c>MatchRenderer.cs</c>).
        /// </summary>
        public const int ShipBases = 5;

        /// <summary>The additive particles. Their order between each other does not matter.</summary>
        public const int Glow = 6;

        /// <summary>Godot's Debris emitter comes before its Smoke emitter in <c>ship_destruction.tscn</c>.</summary>
        public const int Debris = 7;

        public const int Smoke = 8;

        public const int ShipOverlays = 10;

        public const int PowerUpLabels = 10;

        public const int ShipShields = 11;

        public const int Reticle = 100;

        public const int ScreenFlash = 200;
    }
}
