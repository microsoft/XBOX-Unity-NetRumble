// One screen on the stack: the root object of its uGUI objects, how it shows, and the control that last had its focus.
#nullable enable

using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens
{
    /// <summary>
    /// One screen on the stack: its root object, how it shows, and the control that last had
    /// its focus.
    /// </summary>
    /// <remarks>
    /// A covered screen hides through the canvas group of its root, not by turning its objects
    /// off, so it keeps its state, such as the place of a scroll list.
    /// </remarks>
    internal sealed class ScreenEntry
    {
        private readonly CanvasGroup _group;

        private ScreenEntry(Screen screen, RectTransform root, CanvasGroup group)
        {
            Screen = screen;
            Root = root;
            _group = group;
        }

        public Screen Screen { get; }

        /// <summary>The root object of the screen. It fills the canvas.</summary>
        public RectTransform Root { get; }

        /// <summary>The control of this screen that last had the focus, or null.</summary>
        public Selectable? LastFocus { get; private set; }

        /// <summary>Makes the root object of a screen under the parent of every screen.</summary>
        public static ScreenEntry Create(Screen screen, RectTransform screenParent)
        {
            var root = ScreenShapes.Area(screenParent, screen.GetType().Name);
            var group = root.gameObject.AddComponent<CanvasGroup>();
            return new ScreenEntry(screen, root, group);
        }

        public void RememberFocus(Selectable control) => LastFocus = control;

        /// <summary>The screen is on top: it shows, and it takes input.</summary>
        public void ShowOnTop() => SetLook(1f, true);

        /// <summary>A popup covers the screen: it stays in view, and it takes no input.</summary>
        public void ShowUnderPopup() => SetLook(1f, false);

        /// <summary>A full screen covers the screen: it hides, and it takes no input.</summary>
        public void Hide() => SetLook(0f, false);

        /// <summary>
        /// Turns the objects of the screen off at once, so nothing can select them or draw them,
        /// and destroys them at the end of the frame.
        /// </summary>
        public void Destroy()
        {
            // Unity has already destroyed the root when the canvas went first, for example when the game quits.
            if (Root == null)
            {
                return;
            }

            Root.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(Root.gameObject);
        }

        private void SetLook(float alpha, bool takesInput)
        {
            if (_group == null)
            {
                return;
            }

            _group.alpha = alpha;
            _group.interactable = takesInput;
            _group.blocksRaycasts = takesInput;
        }
    }
}
