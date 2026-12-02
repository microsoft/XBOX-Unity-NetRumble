// Adds the four-sided pieces of the plain shapes to the mesh of a UI graphic.
#nullable enable

using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Shapes
{
    /// <summary>Adds four-sided pieces of one colour to the mesh of a UI graphic.</summary>
    internal static class ShapeMesh
    {
        /// <summary>Adds a rectangle.</summary>
        public static void AddRectangle(VertexHelper mesh, Rect area, Color32 colour)
            => AddPiece(
                mesh,
                new Vector2(area.xMin, area.yMin),
                new Vector2(area.xMin, area.yMax),
                new Vector2(area.xMax, area.yMax),
                new Vector2(area.xMax, area.yMin),
                colour);

        /// <summary>Adds the piece of a ring between two angles, in radians.</summary>
        public static void AddRingPiece(
            VertexHelper mesh,
            Vector2 centre,
            float innerRadius,
            float outerRadius,
            float fromAngle,
            float toAngle,
            Color32 colour)
        {
            var from = new Vector2(Mathf.Cos(fromAngle), Mathf.Sin(fromAngle));
            var to = new Vector2(Mathf.Cos(toAngle), Mathf.Sin(toAngle));
            AddPiece(
                mesh,
                centre + (from * innerRadius),
                centre + (from * outerRadius),
                centre + (to * outerRadius),
                centre + (to * innerRadius),
                colour);
        }

        /// <summary>Adds a straight stroke of a width from one point to another, with square ends.</summary>
        public static void AddStroke(VertexHelper mesh, Vector2 from, Vector2 to, float width, Color32 colour)
        {
            var along = to - from;

            if (along.sqrMagnitude <= 0f)
            {
                return;
            }

            var side = new Vector2(-along.y, along.x).normalized * (width * 0.5f);
            AddPiece(mesh, from - side, from + side, to + side, to - side, colour);
        }

        /// <summary>Adds a piece with four corners in order around its edge.</summary>
        private static void AddPiece(
            VertexHelper mesh,
            Vector2 first,
            Vector2 second,
            Vector2 third,
            Vector2 fourth,
            Color32 colour)
        {
            var start = mesh.currentVertCount;
            mesh.AddVert(first, colour, Vector4.zero);
            mesh.AddVert(second, colour, Vector4.zero);
            mesh.AddVert(third, colour, Vector4.zero);
            mesh.AddVert(fourth, colour, Vector4.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start + 2, start + 3, start);
        }
    }
}
