// Ported from Godot NetRumble project.godot.
#nullable enable

namespace NetRumble.Game.Gameplay
{
    /// <summary>
    /// The design resolution, in world units. One world unit is one design pixel.
    /// </summary>
    /// <remarks>
    /// The match camera always shows at least this area. A window of another shape shows
    /// more world along one axis, as Godot's <c>canvas_items</c> stretch with the
    /// <c>expand</c> aspect does.
    /// </remarks>
    public static class DesignView
    {
        public const int Width = 1920;

        public const int Height = 1080;
    }
}
