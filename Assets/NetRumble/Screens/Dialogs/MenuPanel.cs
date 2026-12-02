// The panel of a menu screen: a slab of a fixed size in the middle of the design frame, with a title bar and a border.
// Ported from MonoGame NetRumble UI/Screen.cs:118-131 (the insets of the rows), :184-188 (the panel in the middle) and
// :209-219 (the panel box, and the 80-px title bar box with the title).
#nullable enable

using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Dialogs
{
    /// <summary>
    /// The panel of a menu screen, such as the match history or the controls: a slab of a fixed size in the middle of
    /// the screen, a title bar with the title, and a border. The screen puts its rows in the area that it returns.
    /// </summary>
    internal static class MenuPanel
    {
        private const float TitleBarHeight = 80f;
        private const float BorderWidth = 2f;
        private const float RowsSideInset = 40f;
        private const float RowsTopInset = 110f;
        private const float RowsBottomInset = 40f;

        /// <summary>
        /// Builds the panel, <paramref name="size"/> design pixels, in the middle of <paramref name="root"/>, with
        /// <paramref name="title"/> in its title bar.
        /// </summary>
        /// <returns>The area of the rows, inside the margins of the panel.</returns>
        public static RectTransform Open(RectTransform root, ScreenText text, string title, Vector2 size)
            => Open(root, text, title, size, ScreenColours.ScreenPanel);

        public static RectTransform Open(RectTransform root, ScreenText text, string title, Vector2 size, Color colour)
        {
            var panel = ScreenShapes.Child(root, "Panel");
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0.5f);
            panel.anchoredPosition = Vector2.zero;
            panel.sizeDelta = size;

            var fill = panel.gameObject.AddComponent<Image>();
            fill.color = colour;
            fill.raycastTarget = false;
            ScreenShapes.Frame(panel, "Border", BorderWidth, ScreenColours.PanelBorder);

            var bar = PopupPanel.TitleBar(panel, TitleBarHeight, ScreenColours.TitleBar, ScreenColours.Accent);
            bar.anchorMin = new Vector2(0f, 1f);
            bar.anchorMax = Vector2.one;
            bar.pivot = new Vector2(0.5f, 1f);
            bar.anchoredPosition = Vector2.zero;
            bar.sizeDelta = new Vector2(0f, TitleBarHeight);
            text.Label(bar, "Title", title, TextStyles.ScreenTitle);

            var rows = ScreenShapes.Area(panel, "Rows");
            rows.offsetMin = new Vector2(RowsSideInset, RowsBottomInset);
            rows.offsetMax = new Vector2(-RowsSideInset, -RowsTopInset);
            return rows;
        }
    }
}
