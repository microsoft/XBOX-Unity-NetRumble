// Keeps the focus on a control of the top screen, so a keyboard or a gamepad never loses it.
// Ported from Godot NetRumble screen.gd.
#nullable enable

using System.Collections.Generic;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NetRumble.Screens.Focus
{
    /// <summary>Keeps the selection of the event system on a control of the top screen.</summary>
    /// <remarks>
    /// <para>
    /// A keyboard or a gamepad moves only from the selected control. A selection that is gone,
    /// hidden, turned off, or on a screen that is not on top leaves them nothing to move from.
    /// So once a frame the keeper checks the selection. When it is not good, the keeper selects
    /// the top screen's last good control, or else its first control.
    /// </para>
    /// <para>
    /// A control can take the focus when it is active, turned on, takes input, and takes part
    /// in navigation. A control that navigation skips takes only the pointer.
    /// </para>
    /// </remarks>
    internal sealed class FocusKeeper
    {
        // Filled and emptied in each search, so the check of each frame makes no garbage.
        private readonly List<Selectable> _controls = new List<Selectable>();

        /// <summary>Checks the selection, and moves it back to the top screen when it is not good.</summary>
        public void Keep(ScreenEntry top)
        {
            var events = EventSystem.current;

            if (events == null || events.alreadySelecting)
            {
                return;
            }

            var selected = SelectedControl(events);

            if (selected != null && IsGoodTarget(top, selected))
            {
                top.RememberFocus(selected);
                return;
            }

            Select(events, ReturnTarget(top));
        }

        /// <summary>Remembers the selected control of a screen that another screen is about to cover.</summary>
        public void Remember(ScreenEntry screen)
        {
            var events = EventSystem.current;

            if (events == null)
            {
                return;
            }

            var selected = SelectedControl(events);

            if (selected != null && IsGoodTarget(screen, selected))
            {
                screen.RememberFocus(selected);
            }
        }

        /// <summary>Gives the focus to a screen that has just opened: to its first control.</summary>
        public void FocusFirst(ScreenEntry screen) => Select(EventSystem.current, FirstTarget(screen));

        /// <summary>
        /// Gives the focus back to a screen that is on top again: to the control that had it, such
        /// as the button that opened a dialog, or else to the screen's first control.
        /// </summary>
        public void FocusBack(ScreenEntry screen) => Select(EventSystem.current, ReturnTarget(screen));

        /// <summary>True when the control can take the focus from a keyboard or a gamepad.</summary>
        private static bool CanTakeFocus(Selectable control)
            => control != null
               && control.isActiveAndEnabled
               && control.IsInteractable()
               && control.navigation.mode != Navigation.Mode.None;

        private static bool IsGoodTarget(ScreenEntry screen, Selectable control)
            => CanTakeFocus(control) && control.transform.IsChildOf(screen.Root);

        private static Selectable? SelectedControl(EventSystem events)
        {
            var selected = events.currentSelectedGameObject;
            return selected != null ? selected.GetComponent<Selectable>() : null;
        }

        private static void Select(EventSystem? events, Selectable? target)
        {
            if (events == null || events.alreadySelecting)
            {
                return;
            }

            events.SetSelectedGameObject(target != null ? target.gameObject : null);
        }

        private Selectable? ReturnTarget(ScreenEntry screen)
        {
            var last = screen.LastFocus;
            return last != null && IsGoodTarget(screen, last) ? last : FirstTarget(screen);
        }

        private Selectable? FirstTarget(ScreenEntry screen)
        {
            var first = screen.Screen.FirstFocusTarget;

            if (first != null && IsGoodTarget(screen, first))
            {
                return first;
            }

            // The named control can be gone, for example after the screen built its rows again.
            Selectable? found = null;
            screen.Root.GetComponentsInChildren(_controls);

            foreach (var control in _controls)
            {
                if (CanTakeFocus(control))
                {
                    found = control;
                    break;
                }
            }

            _controls.Clear();
            return found;
        }
    }
}
