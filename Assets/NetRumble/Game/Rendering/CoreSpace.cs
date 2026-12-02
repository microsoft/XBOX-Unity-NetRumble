#nullable enable

using NetRumble.Core;
using UnityEngine;
using CoreVector2 = System.Numerics.Vector2;

namespace NetRumble.Game.Rendering
{
    /// <summary>
    /// Converts positions, rotations and colours from the game core to Unity.
    /// </summary>
    /// <remarks>
    /// The y axis of the core points down, and its rotation increases clockwise from up
    /// (<c>GameObject.cs</c>). The y axis of Unity points up, and its rotation increases
    /// anticlockwise. So each conversion flips y and the sign of the rotation. One Unity
    /// world unit is one design pixel, as one Godot unit is.
    /// </remarks>
    internal static class CoreSpace
    {
        public static Vector3 ToUnity(CoreVector2 position, float z = 0.0f) => new Vector3(position.X, -position.Y, z);

        public static CoreVector2 ToCore(Vector3 position) => new CoreVector2(position.x, -position.y);

        public static Quaternion ToUnityRotation(float coreRadians)
            => Quaternion.Euler(0.0f, 0.0f, -coreRadians * Mathf.Rad2Deg);

        public static Color32 ToColor32(RgbaColor color) => new Color32(color.R, color.G, color.B, color.A);

        public static Color ToColor(RgbaColor color) => ToColor32(color);
    }
}
