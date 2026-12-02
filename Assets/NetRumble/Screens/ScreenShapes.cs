// Plain shapes for the screens: empty areas, fills of one colour, and frames, until the menu art comes.
#nullable enable

using NetRumble.Game.Gameplay;
using NetRumble.Screens.Shapes;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens
{
    /// <summary>Makes the plain shapes of the screens under a parent object.</summary>
    /// <remarks>
    /// Each shape is a new child object. A fill and a frame take no pointer input, so the pointer
    /// reaches the controls under them.
    /// </remarks>
    internal static class ScreenShapes
    {
        /// <summary>A new child object with a rectangle and nothing else.</summary>
        public static RectTransform Child(RectTransform parent, string name)
        {
            var child = new GameObject(name, typeof(RectTransform));
            var rectangle = (RectTransform)child.transform;
            rectangle.SetParent(parent, false);
            return rectangle;
        }

        /// <summary>A new empty child that fills its parent.</summary>
        public static RectTransform Area(RectTransform parent, string name)
        {
            var area = Child(parent, name);
            FillParent(area);
            return area;
        }

        /// <summary>A new child of one colour that fills its parent.</summary>
        public static void Fill(RectTransform parent, string name, Color colour)
        {
            var fill = Area(parent, name).gameObject.AddComponent<Image>();
            fill.color = colour;
            fill.raycastTarget = false;
        }

        /// <summary>
        /// A new frame just inside the edge of its parent. A layout group of the parent does
        /// not place it, so it can sit on a panel that lays out its other children.
        /// </summary>
        /// <param name="width">The width of the frame, in design pixels.</param>
        public static void Frame(RectTransform parent, string name, float width, Color colour)
        {
            var area = Area(parent, name);
            area.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;

            var frame = area.gameObject.AddComponent<OutlineGraphic>();
            frame.SetWidth(width);
            frame.color = colour;
            frame.raycastTarget = false;
        }

        /// <summary>Makes a rectangle fill its parent.</summary>
        public static void FillParent(RectTransform rectangle)
        {
            rectangle.anchorMin = Vector2.zero;
            rectangle.anchorMax = Vector2.one;
            rectangle.pivot = new Vector2(0.5f, 0.5f);
            rectangle.offsetMin = Vector2.zero;
            rectangle.offsetMax = Vector2.zero;
        }

        /// <summary>
        /// Places a rectangle by its edges in the 1920 by 1080 design frame, measured from the
        /// left and from the top, as Godot's offsets give them. The design frame stays in the
        /// middle of its parent, which fills the canvas, so a window of another shape shows more
        /// space at its sides.
        /// </summary>
        public static void PlaceInDesignFrame(RectTransform rectangle, float left, float top, float right, float bottom)
        {
            rectangle.anchorMin = new Vector2(0.5f, 0.5f);
            rectangle.anchorMax = new Vector2(0.5f, 0.5f);
            rectangle.pivot = new Vector2(0.5f, 0.5f);
            rectangle.sizeDelta = new Vector2(right - left, bottom - top);
            rectangle.anchoredPosition = new Vector2(
                ((left + right) * 0.5f) - (DesignView.Width * 0.5f),
                (DesignView.Height * 0.5f) - ((top + bottom) * 0.5f));
        }

        /// <summary>
        /// Places a label of one line by its edges in the design frame, as <see cref="PlaceInDesignFrame"/> does,
        /// and makes it at least as high as its own line (<see cref="LineHeight"/>).
        /// The label keeps its top edge, and grows down to its line. Set the label's words, font and size first.
        /// </summary>
        public static void PlaceLineInDesignFrame(TMP_Text label, float left, float top, float right, float bottom)
        {
            var lineBottom = top + LineHeight(label);
            PlaceInDesignFrame(label.rectTransform, left, top, right, Mathf.Max(bottom, lineBottom));
        }

        /// <summary>
        /// Places a label of one line inside its parent, as <see cref="PlaceInParent"/> does,
        /// and makes it at least as high as its own line (<see cref="LineHeight"/>).
        /// The label keeps the middle of its frame, and grows up and down to its line,
        /// so the words of a row stay in the middle of the row. Set the label's words, font and size first.
        /// </summary>
        public static void PlaceLineInParent(TMP_Text label, float left, float top, float width, float height)
        {
            var labelHeight = Mathf.Max(height, LineHeight(label));
            PlaceInParent(label.rectTransform, left, top - ((labelHeight - height) * 0.5f), width, labelHeight);
        }

        /// <summary>
        /// Places a rectangle inside its parent by its top left corner and its size, in design
        /// pixels measured from the parent's top left corner, as Godot's offsets of a child give them.
        /// </summary>
        public static void PlaceInParent(RectTransform rectangle, float left, float top, float width, float height)
        {
            rectangle.anchorMin = new Vector2(0f, 1f);
            rectangle.anchorMax = new Vector2(0f, 1f);
            rectangle.pivot = new Vector2(0f, 1f);
            rectangle.sizeDelta = new Vector2(width, height);
            rectangle.anchoredPosition = new Vector2(left, -top);
        }

        /// <summary>
        /// The height of a label's own line, with one design pixel to spare. TextMeshPro draws nothing of a label that
        /// cuts its words, with an ellipsis or without one, when the label's first line is higher than the label. A
        /// frame from Godot can be lower than a line, because the minimum text size makes some of Godot's texts larger.
        /// </summary>
        internal static float LineHeight(TMP_Text label) => label.GetPreferredValues(label.text).y + 1f;
    }
}
