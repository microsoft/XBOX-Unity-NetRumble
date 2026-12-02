// The system keyboard as text entries use it: when a line opens the platform's window, for gamepad players.
// Ported from Godot NetRumble nr_system_keyboard.gd, nr_join_code_entry.gd and nr_chat_entry.gd,
// and from MonoGame NetRumble SystemKeyboard.cs.
#nullable enable

using System;
using NetRumble.Game.Input;
using NetRumble.Platform;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The system keyboard as the entries of a text use it: the platform's own window
    /// where a player who plays with a gamepad types a join code or a chat message.
    /// It says when a line opens the window, and it makes the wait for the window.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A gamepad has no keys to type with. So the line of an entry opens the platform's window at once when
    /// the player's last press came from a gamepad, as MonoGame NetRumble opens it on every device of the GDK,
    /// PC too, and as Godot NetRumble opens it on a console; and A on the line opens it again, as in Godot.
    /// The keyboard and the mouse type into the line as before, and Enter in the line presses the entry's button.
    /// While the platform has no window, such as in a build without the GDK,
    /// A on the line presses the entry's button too.
    /// </para>
    /// <para>
    /// The window's text goes into the line through the line's own rules,
    /// as typed text does (<see cref="LineKeyboard"/>), so it passes the same checks after it:
    /// the form of a join code, or the checks of the chat before a message goes.
    /// </para>
    /// <para>The start-up makes it once, with the parts of online play. Use it on the main thread only.</para>
    /// </remarks>
    public sealed class SystemKeyboard
    {
        private readonly ISystemKeyboard _platform;
        private readonly GameInputActions.MenuActions _menu;

        /// <param name="platform">The platform's system keyboard of the signed-in player.</param>
        /// <param name="menu">The Menu actions: the device of the player's last press,
        /// and the presses of Submit and Back.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public SystemKeyboard(ISystemKeyboard platform, GameInputActions.MenuActions menu)
        {
            _platform = platform ?? throw new ArgumentNullException(nameof(platform));
            _menu = menu ?? throw new ArgumentNullException(nameof(menu));
        }

        /// <summary>A window of the platform closed, or it could not open. Raised from the platform's update.</summary>
        internal event Action<RequestId, TextEntryResult>? WindowClosed
        {
            add => _platform.Closed += value;
            remove => _platform.Closed -= value;
        }

        /// <summary>
        /// True when a line that shows now opens the window at once:
        /// the player's last press came from a gamepad, and the platform has the window.
        /// </summary>
        internal bool OpensWithLine => _menu.LastPressDevice == ControlDevice.Gamepad && _platform.IsAvailable;

        /// <summary>
        /// True when the press of Submit in this frame came from a gamepad, and the platform has the window:
        /// a line then opens the window, in place of the button of its entry.
        /// </summary>
        internal bool OpensOnSubmit
            => _menu.Submit.WasPressedThisFrame()
                && _menu.Submit.activeControl?.device is Gamepad
                && _platform.IsAvailable;

        /// <summary>
        /// True while the player holds Submit or Back. The press that closed the platform's window can reach the game
        /// once the game has the focus again, so the wait gives the entry the answer only after the player lets go.
        /// </summary>
        internal bool HoldsPress => _menu.Submit.IsPressed() || _menu.Back.IsPressed();

        /// <summary>
        /// True while the game's own window has the focus, so no window of the platform is in front of it.
        /// A press of Back then is the game's, not the platform window's.
        /// </summary>
        internal bool GameHasFocus => Application.isFocused;

        /// <summary>
        /// The system keyboard of one line of an entry:
        /// the line, its rules, the title of the entry and the kind of text.
        /// </summary>
        internal LineKeyboard ForLine(TMP_InputField field, TextEntryRules rules, string title, TextEntryScope scope)
            => new LineKeyboard(this, field, rules, title, scope);

        /// <summary>
        /// The wait for the window of <paramref name="request"/>:
        /// a popup that opens the window, and gives <paramref name="closed"/> its answer.
        /// </summary>
        internal Screen Wait(in TextEntryRequest request, Action<TextEntryResult> closed)
            => new SystemKeyboardScreen(this, request, closed);

        /// <summary>
        /// Opens the platform's window for <paramref name="request"/>.
        /// The answer comes through <see cref="WindowClosed"/>.
        /// </summary>
        internal RequestId Show(in TextEntryRequest request) => _platform.Show(request);

        /// <summary>
        /// Gives back a request whose answer nobody waits for any more:
        /// the window stays the player's, and its answer goes nowhere.
        /// </summary>
        internal void Abandon(RequestId request) => _platform.Abandon(request);
    }
}
