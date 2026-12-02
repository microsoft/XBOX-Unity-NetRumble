// The name of a binding's control, with XBOX controller names for an absent gamepad, in XBOX Terminology List forms.
#nullable enable

using System;
using System.Collections.Generic;
using UnityEngine.InputSystem;

namespace NetRumble.Game.Input
{
    /// <summary>
    /// The name of the control of a binding, such as "Space" or "X", for the screens:
    /// with the XBOX controller's names for a gamepad that is not connected, in the forms of the XBOX Terminology List.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A binding whose control is on a connected device takes that device's name of the control.
    /// A gamepad binding takes its name from the Input System's generic gamepad when no gamepad is connected,
    /// and the generic gamepad calls two buttons Start and Select. The XBOX controller calls them Menu and View, so
    /// such a binding takes the XBOX controller's name of its control. The other controls have the same names on both.
    /// </para>
    /// <para>
    /// A gamepad's name then takes the form of the XBOX Terminology List, in its section "Controller hardware", where
    /// the Input System's short name differs: the list's entries "Menu button" and "View button" in place of Menu and
    /// View, and its entry "D-pad", with a small p, in place of D-Pad in the names of the D-pad's directions and axes.
    /// The list allows the short names A, B, X, Y, LB, RB, LT, RT, LS and RS, which stay. A gamepad of another
    /// make has no button that the Input System calls Menu or View, so only the names of its D-pad change.
    /// </para>
    /// <para>
    /// A platform whose Input System has no XBOX controller keeps the generic names.
    /// A test run's review of the terms reads the two tables of the list's
    /// forms from the build's source, so each of their entries stays on one line.
    /// </para>
    /// </remarks>
    internal static class ControlNames
    {
        // The layout that names a gamepad binding with no connected gamepad, and the Input System's XBOX controller.
        private const string GenericGamepadLayout = "Gamepad";
        private const string XboxControllerLayout = "XInputController";

        // Short names, with no device and no interaction, as the prompts and the options show them.
        private const InputBinding.DisplayStringOptions BindingOptions =
            InputBinding.DisplayStringOptions.DontIncludeInteractions;

        private const InputControlPath.HumanReadableStringOptions PathOptions =
            InputControlPath.HumanReadableStringOptions.OmitDevice
                | InputControlPath.HumanReadableStringOptions.UseShortNames;

        // The list's names of a gamepad's controls whose Input System short names differ, by the whole name.
        private static readonly Dictionary<string, string> ListNames =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["Menu"] = "Menu button",
                ["View"] = "View button",
            };

        // The list's forms of the start of a name, such as a direction of the D-pad:
        // D-Pad Up, or D-Pad/Up with no gamepad.
        private static readonly Dictionary<string, string> ListNameStarts =
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["D-Pad"] = "D-pad",
            };

        /// <summary>
        /// The name of the control of binding <paramref name="bindingIndex"/> of <paramref name="action"/>.
        /// </summary>
        public static string Of(InputAction action, int bindingIndex)
        {
            if (action is null)
            {
                throw new ArgumentNullException(nameof(action));
            }

            var name =
                action.GetBindingDisplayString(bindingIndex, out var deviceLayout, out var controlPath, BindingOptions);

            if (!IsGamepad(deviceLayout))
            {
                return name;
            }

            var gamepadName = IsGenericGamepad(deviceLayout)
                && !string.IsNullOrEmpty(controlPath)
                && HasXboxController()
                ? InputControlPath.ToHumanReadableString($"<{XboxControllerLayout}>/{controlPath}", PathOptions)
                : name;
            return InListForm(gamepadName);
        }

        // A gamepad's name of a control in the form of the XBOX Terminology List.
        private static string InListForm(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return name;
            }

            if (ListNames.TryGetValue(name, out var listName))
            {
                return listName;
            }

            foreach (var start in ListNameStarts)
            {
                if (name.StartsWith(start.Key, StringComparison.Ordinal))
                {
                    return start.Value + name.Substring(start.Key.Length);
                }
            }

            return name;
        }

        // The generic gamepad itself, or a device layout based on it, such as the XBOX controller's.
        private static bool IsGamepad(string? deviceLayout)
            => IsGenericGamepad(deviceLayout)
                || (!string.IsNullOrEmpty(deviceLayout)
                    && InputSystem.IsFirstLayoutBasedOnSecond(deviceLayout, GenericGamepadLayout));

        private static bool IsGenericGamepad(string? deviceLayout)
            => string.Equals(deviceLayout, GenericGamepadLayout, StringComparison.OrdinalIgnoreCase);

        private static bool HasXboxController()
            => InputSystem.IsFirstLayoutBasedOnSecond(XboxControllerLayout, GenericGamepadLayout);
    }
}
