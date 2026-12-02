// The entry of a join code: a popup with the code's five characters, Join and Cancel. Join starts the join of the code.
// Ported from Godot NetRumble nr_join_code_entry.gd,
// nr_join_code_entry.tscn and main_menu_screen.gd.
#nullable enable

using System;
using NetRumble.Core.Online;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Focus;
using NetRumble.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The entry of a join code over the main menu: "Enter Join Code", one line for the code,
    /// Join and Cancel. Join starts the join of the code; Cancel and Back close the entry.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The line takes letters and digits only, in capitals, and at most the length of a join code,
    /// and its hint shows the form of a code. Join acts only once the code has
    /// its full length, as in Godot's entry. Enter in the line presses Join.
    /// </para>
    /// <para>
    /// A player of a gamepad types the code in the platform's system keyboard (<see cref="SystemKeyboard"/>):
    /// its window opens with the entry when the player's last press came from a gamepad,
    /// and again at A on the line. Its text goes into the line through the line's rules,
    /// and then the focus goes down to Join for a whole code, else to Cancel, as in Godot's entry.
    /// </para>
    /// <para>
    /// The progress of the join covers the entry, so the entry takes no new code while its join runs.
    /// When the join fails, the entry shows again with the same code,
    /// and the line has the focus again, so the player can change the code.
    /// </para>
    /// </remarks>
    internal sealed class JoinCodeScreen : Screen
    {
        /// <summary>The height of the line of the code, in design pixels.</summary>
        private const float CodeLineHeight = 56f;

        private readonly OnlineScreens _screens;
        private readonly OnlinePlayParts _parts;
        private readonly PlatformUser _player;
        private TMP_InputField? _field;
        private MenuList? _buttons;
        private MenuRow? _ok;
        private LineKeyboard? _keyboard;

        /// <param name="screens">The screens of Host Match and Join Match,
        /// which show the lobby of a join that opened its session.</param>
        /// <param name="parts">The parts of online play.</param>
        /// <param name="player">The signed-in player.</param>
        public JoinCodeScreen(OnlineScreens screens, OnlinePlayParts parts, PlatformUser player)
        {
            _screens = screens ?? throw new ArgumentNullException(nameof(screens));
            _parts = parts ?? throw new ArgumentNullException(nameof(parts));
            _player = player ?? throw new ArgumentNullException(nameof(player));
        }

        public override bool IsPopup => true;

        protected override Selectable? FirstFocus => _field;

        /// <summary>The code in the line.</summary>
        internal string Line
        {
            get => _field != null ? _field.text : string.Empty;
            set
            {
                if (_field != null)
                {
                    _field.text = value;
                }
            }
        }

        /// <summary>
        /// Starts the join of the code in the line, when the code has its full length.
        /// A failed join's Retry calls it too.
        /// </summary>
        internal void Submit()
        {
            if (_field == null || _field.text.Length < JoinCode.Length)
            {
                return;
            }

            // The line keeps the focus behind the join,
            // so it has the focus again when a failed join shows the entry again.
            _field.Select();
            Stack.Push(OnlineAttemptScreen.ForJoin(_screens, _parts, _player, _field.text, this));
        }

        protected override void Build(RectTransform root)
        {
            var title = Text.Words(TextId.EnterJoinCode);
            var body = DialogPanel.BuildEmpty(root, Text, title);
            var rules = new TextEntryRules(
                JoinCode.Length,
                KeepCodeCharacter,
                Text.Words(TextId.JoinCodePlaceholder),
                CodeLineHeight);
            var field = TextEntryField.Build(body, Text, rules);
            field.onValueChanged.AddListener(_ => ShowOk());
            field.onSubmit.AddListener(_ => RunCommand(SubmitLine));

            var buttons = MenuList.Horizontal(body, this);
            _ok = buttons.AddButton(TextId.Join, Submit);
            buttons.AddButton(TextId.Cancel, Close);
            buttons.LinkAbove(field);
            _buttons = buttons;
            _field = field;
            _keyboard = _parts.Keyboard.ForLine(field, rules, title, TextEntryScope.Alphanumeric);
            ShowOk();
        }

        protected override void OnFrame(float deltaSeconds)
        {
            if (_keyboard is null)
            {
                return;
            }

            // The window of the system keyboard closed, with its text in the line:
            // the focus goes down to Join for a whole code, else to Cancel, as in Godot's entry.
            if (_keyboard.TakeClosed())
            {
                _buttons?.FirstFocus?.Select();
                return;
            }

            if (_keyboard.OpensFirst)
            {
                Stack.Push(_keyboard.Wait());
            }
        }

        protected override void OnCovered() => _keyboard?.Covered();

        // Letters and digits only, in capitals: the characters of the console keyboard that Godot's entry opens.
        // Godot's entry on PC takes any character in capitals, and its join then refuses the code.
        private static char KeepCodeCharacter(char added)
            => added < 128 && char.IsLetterOrDigit(added) ? char.ToUpperInvariant(added) : '\0';

        // Enter in the line presses Join. A on a gamepad opens the system keyboard instead, while the platform has one.
        private void SubmitLine()
        {
            if (_keyboard is { TakesSubmit: true } keyboard)
            {
                Stack.Push(keyboard.Wait());
                return;
            }

            Submit();
        }

        // Join acts only for a whole code. Down from the line goes to the first button that acts.
        private void ShowOk()
        {
            if (_ok is null || _buttons is null || _field == null)
            {
                return;
            }

            if (_field.text.Length < JoinCode.Length)
            {
                _ok.Disable();
            }
            else
            {
                _ok.Enable();
            }

            TextEntryField.LinkDown(_field, _buttons.FirstFocus);
        }
    }
}
