// A lobby control, such as a ship tab: a button with a plain background, the focus mark, and a press through the lobby.
// Ported from Godot NetRumble lobby_screen.gd and nr_focus_ring.gd.
#nullable enable

using System;
using NetRumble.Screens.Focus;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Lobby
{
    /// <summary>
    /// Makes and links the controls of the lobby: the ship tabs,
    /// the colour tabs and the buttons that pick the number of bots.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A control shows the focus with the focus mark, which draws over its art, and the pointer gives
    /// it the focus, as the rows of a menu list do. The lobby sets the colour of a control's
    /// background: the control has no look of its own for the focus or the pointer.
    /// </para>
    /// <para>
    /// A press goes through the lobby (<see cref="LobbyScreen.RunControl"/>), so it does nothing
    /// while the lobby takes no input, and nothing in a frame of the ready key, which is also a key
    /// of Submit. Navigation is explicit, and the lobby links its controls again after each change.
    /// </para>
    /// </remarks>
    internal static class LobbyButton
    {
        /// <summary>
        /// A new button under <paramref name="parent"/>. Its target graphic is its background, which takes the pointer.
        /// </summary>
        /// <param name="focusName">The fixed name of the button for the outcome line of the focus.</param>
        /// <param name="pressed">What the button does when the player presses it.</param>
        public static Button Create(
            RectTransform parent,
            string name,
            FocusName focusName,
            LobbyScreen owner,
            Action pressed)
        {
            if (owner is null)
            {
                throw new ArgumentNullException(nameof(owner));
            }

            if (pressed is null)
            {
                throw new ArgumentNullException(nameof(pressed));
            }

            var area = ScreenShapes.Child(parent, name);

            var background = area.gameObject.AddComponent<Image>();
            background.color = ScreenColours.Tab;

            var button = area.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.Explicit };
            button.onClick.AddListener(() => owner.RunControl(pressed));

            SelectOnHover.Attach(button, owner);
            FocusNameTag.Attach(button, focusName);
            return button;
        }

        /// <summary>The background of a button that <see cref="Create"/> made.</summary>
        public static Image Background(Button button) => (Image)button.targetGraphic;

        /// <summary>
        /// Adds the focus mark. Call it after the button has made its own children, so that the mark draws over them.
        /// </summary>
        public static void MarkFocus(Button button) => FocusMark.Attach((RectTransform)button.transform);

        /// <summary>
        /// Links a control to its neighbours. A null neighbour means that the focus does not move that way.
        /// </summary>
        public static void Link(
            Selectable control,
            Selectable? up,
            Selectable? down,
            Selectable? left,
            Selectable? right)
            => control.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = up,
                selectOnDown = down,
                selectOnLeft = left,
                selectOnRight = right,
            };

        /// <summary>True when the control can take the focus: it shows, and it is turned on.</summary>
        public static bool TakesFocus(Selectable control) => control.isActiveAndEnabled && control.IsInteractable();
    }
}
