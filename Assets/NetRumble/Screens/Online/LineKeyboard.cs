// The system keyboard of one line of an entry: it opens the platform's window and puts its text into the line.
// Ported from Godot NetRumble nr_join_code_entry.gd and nr_chat_entry.gd,
// and from MonoGame NetRumble JoinCodeEntry.cs and ChatEntry.cs.
#nullable enable

using System;
using NetRumble.Platform;
using TMPro;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The system keyboard of one line of an entry, such as the line of a join code or of a chat message: the wait
    /// for the platform's window of the line, and the window's text, which goes into the line as typed text does.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The window starts with the text of the line, under the title of the entry,
    /// and asks for at most the characters of the line. Its text goes into the line through the line's
    /// own rules (<see cref="TextEntryRules.Filter"/>): each character as if the player typed it,
    /// and no more characters than the line takes. So the entry's own checks follow, as for typed text.
    /// A window that the player closed with no text, or that could not open, leaves the line as it was.
    /// </para>
    /// <para>
    /// The entry puts the text into the line in its own frame (<see cref="TakeClosed"/>), after the stack has
    /// given the focus back to the line, never inside the frame of the wait. Use it on the main thread only.
    /// </para>
    /// </remarks>
    internal sealed class LineKeyboard
    {
        private readonly SystemKeyboard _keyboard;
        private readonly TMP_InputField _field;
        private readonly TextEntryRules _rules;
        private readonly string _title;
        private readonly TextEntryScope _scope;
        private TextEntryResult? _closed;

        /// <param name="keyboard">The system keyboard of the screens.</param>
        /// <param name="field">The line.</param>
        /// <param name="rules">The rules of the line, which its typed text follows.</param>
        /// <param name="title">The title of the entry, which the window shows too.</param>
        /// <param name="scope">The kind of text of the line.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ArgumentException">The rules are not set.</exception>
        internal LineKeyboard(
            SystemKeyboard keyboard,
            TMP_InputField field,
            TextEntryRules rules,
            string title,
            TextEntryScope scope)
        {
            if (rules.Keep is null)
            {
                throw new ArgumentException("The rules are not set.", nameof(rules));
            }

            _keyboard = keyboard ?? throw new ArgumentNullException(nameof(keyboard));
            _field = field != null ? field : throw new ArgumentNullException(nameof(field));
            _rules = rules;
            _title = title ?? throw new ArgumentNullException(nameof(title));
            _scope = scope;
            OpensFirst = keyboard.OpensWithLine;
        }

        /// <summary>
        /// True from the build of the entry until the entry is first covered, when the line opens the window
        /// with the entry: the player's last press came from a gamepad, and the platform has the window.
        /// </summary>
        public bool OpensFirst { get; private set; }

        /// <summary>
        /// True when the press of Submit in this frame came from a gamepad,
        /// and the platform has the window: the line opens it, in place of the button of the entry.
        /// </summary>
        public bool TakesSubmit => _keyboard.OpensOnSubmit;

        /// <summary>The entry is covered, so the chance to open the window with the entry has passed.</summary>
        public void Covered() => OpensFirst = false;

        /// <summary>
        /// The wait for the window of the line, with the text of the line in the window:
        /// a popup that the entry shows over itself.
        /// </summary>
        public Screen Wait()
            => _keyboard.Wait(new TextEntryRequest(_title, _field.text, _rules.CharacterLimit, _scope), OnClosed);

        /// <summary>
        /// Puts the text of the window that closed into the line, through the line's rules, as if the player typed it.
        /// False when no window closed since the last call. Call it from the entry's frame.
        /// </summary>
        public bool TakeClosed()
        {
            if (_closed is not { } closed)
            {
                return false;
            }

            _closed = null;

            if (closed.HasText)
            {
                _field.text = _rules.Filter(closed.Text);
            }

            return true;
        }

        // The wait closed with the window's answer. The entry takes it in its own next frame.
        private void OnClosed(TextEntryResult result) => _closed = result;
    }
}
