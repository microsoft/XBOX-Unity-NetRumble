// The shell of a popup: the shade over the screens under it, and a panel in the middle with a title bar and a border.
// Ported from Godot NetRumble dialog_box.tscn, menu_panel.tscn and netrumble.tres.
// The look is MonoGame NetRumble's: UI/ScreenManager.cs:376-388 (the scrim, the panel box and the title bar box) and
// UI/UiTheme.cs:165-171 (a box is a fill with a 2-px border all round).
#nullable enable

using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Dialogs
{
    /// <summary>
    /// The shell of a popup, such as a dialog, a notice over the screens or the game menu: the shade over the screens
    /// under it, and a panel in the middle with a title bar and a border. The popup puts its own content in the panel.
    /// </summary>
    internal static class PopupPanel
    {
        /// <summary>The space between the sides of the panel and its content.</summary>
        public const int SidePadding = 32;

        private const float BorderWidth = 2f;

        /// <summary>
        /// Shades the screens under the popup, and makes the panel in the middle:
        /// <paramref name="width"/> design pixels wide, and as tall as its content. The content stacks from the top.
        /// </summary>
        public static RectTransform Open(RectTransform root, float width)
        {
            ScreenShapes.Fill(root, "Shade", ScreenColours.Shade);
            return Panel(root, width, ScreenColours.PanelFill);
        }

        /// <summary>
        /// Makes the panel of a menu screen over the screens under it, such as the game menu: no shade,
        /// and the panel fill of a menu screen (MonoGame UI/Screen.cs:209-210). Otherwise as <see cref="Open"/>.
        /// </summary>
        public static RectTransform OpenMenu(RectTransform root, float width)
            => Panel(root, width, ScreenColours.ScreenPanel);

        private static RectTransform Panel(RectTransform root, float width, Color colour)
        {
            var panel = ScreenShapes.Child(root, "Panel");
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);

            var fill = panel.gameObject.AddComponent<Image>();
            fill.color = colour;
            fill.raycastTarget = false;

            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var size = panel.gameObject.AddComponent<LayoutElement>();
            size.minWidth = width;
            size.preferredWidth = width;

            var fitter = panel.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return panel;
        }

        /// <summary>
        /// The title bar at the top of the panel: <paramref name="height"/>
        /// design pixels high, in the colour of <paramref name="barColour"/>,
        /// with a 2-px border of <paramref name="lineColour"/> all round. Put the title in it.
        /// </summary>
        public static RectTransform TitleBar(RectTransform panel, float height, Color barColour, Color lineColour)
        {
            var bar = ScreenShapes.Child(panel, "Title Bar");

            var fill = bar.gameObject.AddComponent<Image>();
            fill.color = barColour;
            fill.raycastTarget = false;

            var layout = bar.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(SidePadding, SidePadding, 0, 0);
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            bar.gameObject.AddComponent<LayoutElement>().minHeight = height;

            ScreenShapes.Frame(bar, "Border", BorderWidth, lineColour);
            return bar;
        }

        /// <summary>The border of the panel. Call it after the content, so the border draws over it.</summary>
        public static void Border(RectTransform panel)
            => ScreenShapes.Frame(panel, "Border", BorderWidth, ScreenColours.PanelBorder);
    }
}
