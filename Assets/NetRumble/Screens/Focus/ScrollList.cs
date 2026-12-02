// A vertical list that scrolls: it keeps the selected row in view, and one step of the mouse wheel moves it by one row.
#nullable enable

using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Focus
{
    /// <summary>
    /// A vertical list that scrolls. Its rows go under <see cref="Content"/>, for example in a
    /// <see cref="MenuList"/>.
    /// </summary>
    /// <remarks>
    /// The list keeps the selected row in view (<see cref="ScrollToFocus"/>). It does not clip:
    /// a row out of view hides (<see cref="WholeRowCulling"/>), as in MonoGame. The mouse wheel
    /// moves it anywhere over the list, by one row for each step of the wheel, and the list stops
    /// at its ends.
    /// </remarks>
    internal sealed class ScrollList
    {
        private const float ScrollbarWidth = 16f;
        private const float ScrollbarGap = 8f;

        private ScrollList(RectTransform content) => Content = content;

        /// <summary>The parent of the rows. It grows with them.</summary>
        public RectTransform Content { get; }

        /// <summary>A new scroll list that fills <paramref name="parent"/>.</summary>
        public static ScrollList Create(RectTransform parent, string name)
        {
            var area = ScreenShapes.Area(parent, name);
            var scroll = area.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = false;

            // The UI module gives one unit for each step of the wheel.
            scroll.scrollSensitivity = MenuList.RowPitch;

            var viewport = ScreenShapes.Area(area, "Viewport");
            viewport.pivot = new Vector2(0f, 1f);

            // Clear, but it catches the pointer, so the wheel moves the list in the gaps between rows too.
            var wheelArea = viewport.gameObject.AddComponent<Image>();
            wheelArea.color = Color.clear;

            var content = ScreenShapes.Child(viewport, "Content");
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = Vector2.zero;

            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll.viewport = viewport;
            scroll.content = content;
            scroll.verticalScrollbar = MakeScrollbar(area);
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.AutoHideAndExpandViewport;
            scroll.verticalScrollbarSpacing = ScrollbarGap;
            viewport.gameObject.AddComponent<WholeRowCulling>().Watch(viewport, content);
            area.gameObject.AddComponent<ScrollToFocus>();
            return new ScrollList(content);
        }

        private static Scrollbar MakeScrollbar(RectTransform parent)
        {
            var area = ScreenShapes.Child(parent, "Vertical Scrollbar");
            area.anchorMin = new Vector2(1f, 0f);
            area.anchorMax = Vector2.one;
            area.pivot = new Vector2(1f, 0.5f);
            area.sizeDelta = new Vector2(ScrollbarWidth, 0f);
            area.anchoredPosition = Vector2.zero;
            area.gameObject.AddComponent<Image>().color = ScreenColours.HudBarBackground;

            var handle = ScreenShapes.Area(area, "Handle");
            handle.offsetMin = new Vector2(2f, 0f);
            handle.offsetMax = new Vector2(-2f, 0f);
            var handleColour = handle.gameObject.AddComponent<Image>();
            handleColour.color = ScreenColours.Text;

            var scrollbar = area.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.handleRect = handle;
            scrollbar.targetGraphic = handleColour;
            scrollbar.transition = Selectable.Transition.None;
            scrollbar.navigation = new Navigation { mode = Navigation.Mode.None };
            return scrollbar;
        }
    }
}
