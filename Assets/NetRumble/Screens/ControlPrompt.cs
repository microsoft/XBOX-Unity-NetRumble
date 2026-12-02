// A control's prompt in a hint: a gamepad icon, such as X, on a console or after a gamepad press, else a key: [Space].
// Ported from Godot NetRumble lobby_screen.gd;
// the icons from MonoGame NetRumble UI/ButtonPrompt.cs:109-159.
#nullable enable

using System;
using NetRumble.Game.Input;
using NetRumble.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NetRumble.Screens
{
    /// <summary>
    /// The prompt of an action's control in a hint,
    /// such as "[Space]" for a keyboard player or "X" for a gamepad player.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The prompt names the control that the action is bound to, so it follows a remap. A console names the gamepad
    /// button, as the platform does. A PC names the gamepad button for a player whose last press came from a gamepad,
    /// and the key, in brackets as Godot NetRumble does, for a player of the keyboard and the mouse. Godot NetRumble
    /// names the key on every PC; here a player of the controller sees the names of the controller's buttons, which are
    /// terms of the XBOX Terminology List.
    /// </para>
    /// <para>
    /// The name of the control comes from the Input System, in the list's forms (ControlNames),
    /// not from the string table. The prompt is rich text: a gamepad button that MonoGame NetRumble draws
    /// as an icon shows as that icon, as MonoGame's prompts do, and every other name shows as its words.
    /// </para>
    /// </remarks>
    internal static class ControlPrompt
    {
        /// <summary>
        /// The prompt of the control that <paramref name="action"/> is bound to,
        /// for a player whose last press came from <paramref name="lastPress"/>.
        /// </summary>
        public static string For(InputAction action, ControlDevice lastPress, ScreenText text)
        {
            if (action is null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            return Application.isConsolePlatform || lastPress == ControlDevice.Gamepad
                ? PromptIcons.Prompt(GameInputActions.GamepadControlName(action))
                : PromptIcons.Plain(
                    text.Words(
                        TextId.KeyPrompt,
                        TextArgument.Text("key", GameInputActions.KeyboardControlName(action))));
        }
    }
}
