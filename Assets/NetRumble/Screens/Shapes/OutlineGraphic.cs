// A frame of a fixed width, drawn just inside the edge of its rectangle.
#nullable enable

using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Shapes
{
    /// <summary>A frame of a fixed width, drawn just inside the edge of its rectangle.</summary>
    /// <remarks>The frame stays inside the rectangle, so it never covers the control next to it.</remarks>
    internal sealed class OutlineGraphic : MaskableGraphic
    {
        private float _width = 1f;

        /// <summary>Sets the width of the frame, in design pixels.</summary>
        public void SetWidth(float width)
        {
            _width = width;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();

            var box = GetPixelAdjustedRect();
            var width = Mathf.Min(_width, box.width * 0.5f, box.height * 0.5f);

            if (width <= 0f)
            {
                return;
            }

            Color32 colour = color;
            var sideHeight = box.height - (2f * width);

            ShapeMesh.AddRectangle(vh, new Rect(box.xMin, box.yMax - width, box.width, width), colour);
            ShapeMesh.AddRectangle(vh, new Rect(box.xMin, box.yMin, box.width, width), colour);
            ShapeMesh.AddRectangle(vh, new Rect(box.xMin, box.yMin + width, width, sideHeight), colour);
            ShapeMesh.AddRectangle(vh, new Rect(box.xMax - width, box.yMin + width, width, sideHeight), colour);
        }
    }
}
