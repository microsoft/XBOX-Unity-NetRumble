// The wait for the system keyboard's window over a text entry, until the player closes it and lets go of the buttons.
// Ported from Godot NetRumble nr_join_code_entry.gd and nr_chat_entry.gd,
// and from MonoGame NetRumble ChatEntry.cs.
#nullable enable

using System;
using NetRumble.Platform;
using NetRumble.Screens.Dialogs;
using NetRumble.Text;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The wait for the platform's window of the system keyboard, over the entry of a text:
    /// a popup with the title of the entry and a note that the player types in the window.
    /// It opens the window, and gives the entry the window's answer.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The window has the player's input until the player closes it, so the wait has no control with the focus.
    /// Back is the window's own key while the window is in front of the game.
    /// While the game's own window has the focus, no window of the platform is in front of it,
    /// and Back gives the wait up: the wait closes, the entry shows again with the focus on its line,
    /// and the window's late answer goes nowhere. One Back closes one popup, as on every screen of the stack.
    /// </para>
    /// <para>
    /// The answer goes to the entry once the player has let go of Submit and Back, so the press that closed the window
    /// does not also press a control of the entry. The wait opens the window when it shows, and it gives the request
    /// back when it closes with no answer, also when the stack closes it with its entry, such as at the end of a match.
    /// So a late answer never reaches an entry that has closed, as Godot NetRumble resumes its wait only
    /// while its entry still exists, and MonoGame NetRumble drops a result that comes after its entry closed.
    /// </para>
    /// </remarks>
    internal sealed class SystemKeyboardScreen : Screen
    {
        private readonly SystemKeyboard _keyboard;
        private readonly TextEntryRequest _request;
        private readonly Action<TextEntryResult> _closed;
        private RequestId _open;
        private TextEntryResult? _answer;

        /// <param name="keyboard">The system keyboard of the screens, which opens the window.</param>
        /// <param name="request">What the window asks the player for.</param>
        /// <param name="closed">Gets the window's answer, after the wait has left the stack.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="request"/> is not set.</exception>
        public SystemKeyboardScreen(
            SystemKeyboard keyboard,
            in TextEntryRequest request,
            Action<TextEntryResult> closed)
        {
            if (request.Title is null)
            {
                throw new ArgumentException("The request is not set.", nameof(request));
            }

            _keyboard = keyboard ?? throw new ArgumentNullException(nameof(keyboard));
            _request = request;
            _closed = closed ?? throw new ArgumentNullException(nameof(closed));
        }

        public override bool IsPopup => true;

        public override bool CanOpenOptions => false;

        protected override Selectable? FirstFocus => null;

        protected override void Build(RectTransform root)
        {
            DialogPanel.Build(root, Text, _request.Title, Text.Words(TextId.SystemKeyboardWait));

            // The answer comes from the platform's update,
            // never inside this call, so the handler can follow the request.
            _open = _keyboard.Show(_request);
            _keyboard.WindowClosed += OnWindowClosed;
        }

        protected override void OnFrame(float deltaSeconds)
        {
            if (_answer is not { } answer || _keyboard.HoldsPress)
            {
                return;
            }

            // The wait leaves the stack before the entry gets the answer, as a dialog does.
            Close();
            _closed(answer);
        }

        protected override void OnBack()
        {
            if (_answer is null && _keyboard.GameHasFocus)
            {
                Close();
            }
        }

        protected override void OnClosed()
        {
            _keyboard.WindowClosed -= OnWindowClosed;
            _keyboard.Abandon(_open);
        }

        // The answer of this wait's window, from the platform's update. The wait acts on it in its own frame.
        private void OnWindowClosed(RequestId request, TextEntryResult result)
        {
            if (request == _open)
            {
                _answer = result;
            }
        }
    }
}
