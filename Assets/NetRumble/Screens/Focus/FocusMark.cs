// Shows MonoGame NetRumble's focus look on a control: a 2-px accent border, and the words in the accent colour.
// MonoGame NetRumble UI/Widgets/Button.cs:68-93 and UI/Widgets/Spinner.cs:179-199 (Box border width 2, UiTheme.cs:153).
// Ported from Godot NetRumble nr_focus_ring.gd.
#nullable enable

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NetRumble.Screens.Focus
{
    /// <summary>Shows the focus look on its control while the control has the focus.</summary>
    /// <remarks>
    /// <para>
    /// The border draws over the control's own art, because it is the last child of the control.
    /// It takes no pointer input. The words of the control are accent while it has the focus,
    /// white otherwise, and grey while it is turned off, as MonoGame's button colours its text.
    /// </para>
    /// <para>The look changes when the event system selects and deselects its control.</para>
    /// </remarks>
    [DisallowMultipleComponent]
    internal sealed class FocusMark : MonoBehaviour, ISelectHandler, IDeselectHandler
    {
        private const float BorderWidth = 2f;

        private RectTransform? _border;
        private Selectable? _control;
        private Graphic[] _words = System.Array.Empty<Graphic>();

        /// <summary>
        /// Adds the focus look to a control, which colours <paramref name="words"/>, its words and arrows,
        /// by the state of the control. Call it after the control has made its own children.
        /// </summary>
        public static FocusMark Attach(RectTransform control, params Graphic[] words)
            => Add(control, words, bordered: true);

        /// <summary>
        /// Adds the focus look of a bare row, which colours <paramref name="words"/> by the state
        /// of the control and draws no border, as MonoGame's unboxed buttons do (Button.cs:79-102).
        /// Call it after the control has made its own children.
        /// </summary>
        public static FocusMark AttachBare(RectTransform control, params Graphic[] words)
            => Add(control, words, bordered: false);

        public void OnSelect(BaseEventData eventData) => Show(true);

        public void OnDeselect(BaseEventData eventData) => Show(false);

        /// <summary>
        /// Shows the look that fits the control now. A control that had the focus when it was
        /// turned off got no deselect, so the code that turns a control on or off calls this.
        /// </summary>
        public void Refresh()
        {
            var events = EventSystem.current;
            Show(events != null && events.currentSelectedGameObject == gameObject);
        }

        private static FocusMark Add(RectTransform control, Graphic[] words, bool bordered)
        {
            var existing = control.GetComponent<FocusMark>();

            if (existing != null)
            {
                return existing;
            }

            var focusMark = control.gameObject.AddComponent<FocusMark>();
            focusMark.Build(control, words, bordered);
            return focusMark;
        }

        private void Build(RectTransform control, Graphic[] words, bool bordered)
        {
            if (bordered)
            {
                var border = ScreenShapes.Area(control, "Focus Border");
                border.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                ScreenShapes.Frame(border, "Frame", BorderWidth, ScreenColours.Accent);
                _border = border;
            }

            _control = control.GetComponent<Selectable>();
            _words = words;
            Refresh();
        }

        private void Show(bool focused)
        {
            var enabled = _control == null || _control.IsInteractable();
            var lit = focused && enabled;

            if (_border != null)
            {
                // Last again, in case the control added children after the border.
                _border.SetAsLastSibling();
                _border.gameObject.SetActive(lit);
            }

            var colour = !enabled ? ScreenColours.DisabledText : lit ? ScreenColours.Accent : ScreenColours.Text;

            foreach (var words in _words)
            {
                words.color = colour;
            }
        }
    }
}