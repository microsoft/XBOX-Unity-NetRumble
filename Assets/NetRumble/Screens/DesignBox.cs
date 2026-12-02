// A box in the 1920 by 1080 design frame, by its edges from the left and from the top, as Godot's offsets give them.
#nullable enable

using UnityEngine;

namespace NetRumble.Screens
{
    /// <summary>
    /// A box in the 1920 by 1080 design frame, by its edges from
    /// the left and from the top, as Godot's offsets give them.
    /// </summary>
    /// <remarks>
    /// A screen keeps its layout as a list of boxes, so each box reads as the Godot node that it
    /// ports. The box stays in the middle of the screen's root, which fills the canvas.
    /// </remarks>
    internal readonly struct DesignBox
    {
        public DesignBox(float left, float top, float right, float bottom)
        {
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
        }

        public float Left { get; }

        public float Top { get; }

        public float Right { get; }

        public float Bottom { get; }

        /// <summary>Places a rectangle on this box. The rectangle's parent fills the canvas.</summary>
        public void Place(RectTransform rectangle)
            => ScreenShapes.PlaceInDesignFrame(rectangle, Left, Top, Right, Bottom);
    }
}
