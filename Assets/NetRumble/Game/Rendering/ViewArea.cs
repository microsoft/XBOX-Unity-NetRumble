#nullable enable

using UnityEngine;
using CoreVector2 = System.Numerics.Vector2;

namespace NetRumble.Game.Rendering
{
    /// <summary>The part of the world that the camera shows, in core space.</summary>
    internal readonly struct ViewArea
    {
        public ViewArea(CoreVector2 centre, float halfWidth, float halfHeight)
        {
            Centre = centre;
            HalfWidth = halfWidth;
            HalfHeight = halfHeight;
        }

        public CoreVector2 Centre { get; }

        public float HalfWidth { get; }

        public float HalfHeight { get; }

        /// <summary>The same area in Unity's space.</summary>
        public Rect ToUnityRect()
        {
            var centre = CoreSpace.ToUnity(Centre);
            return new Rect(centre.x - HalfWidth, centre.y - HalfHeight, HalfWidth * 2.0f, HalfHeight * 2.0f);
        }
    }
}
