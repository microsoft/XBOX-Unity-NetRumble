// The entry of a chat message in a match: a popup with one line of at most 100 characters, Send and Cancel.
// Ported from Godot NetRumble nr_chat_entry.gd, nr_chat_entry.tscn
// and gameplay_screen.gd.
#nullable enable

using System;
using NetRumble.Core.Online;
using NetRumble.Platform;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Focus;
using NetRumble.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The entry of a chat message over a match: "Chat Message", one line of at most 100 characters, Send and Cancel.
    /// Send sends the text, and Cancel and Back close the entry. The match runs on under it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// As in Godot, Send with an empty line closes the entry, and Enter in the line presses Send.
    /// The entry stays open while its text goes, so a second press sends nothing more,
    /// and it closes once the chat service took the text. A text that did not go keeps the entry open with its text,
    /// and "Message Not Sent" says why over it, so the player can change the text and send it again.
    /// </para>
    /// <para>
    /// A player of a gamepad types the message in the platform's system keyboard (<see cref="SystemKeyboard"/>):
    /// its window opens with the entry when the player's last press came from a gamepad,
    /// and again at A on the line, while no send runs. Its text goes into the line through the line's rules,
    /// and the focus goes down to Send, as in Godot's entry; Send then checks and sends the text as a typed text.
    /// </para>
    /// <para>
    /// The chat owns the deadline of a send, so the entry has none. The entry shows the words of
    /// a send's end in its own frame, never inside a call of the chat. A send that a suspend,
    /// a sign-out or a quit ended shows no words. The end of the match closes the entry with the match screen.
    /// </para>
    /// </remarks>
    internal sealed class ChatEntryScreen : Screen
    {
        /// <summary>The height of the line of the message, in design pixels.</summary>
        private const float MessageLineHeight = 48f;

        private readonly SessionChat _chat;
        private readonly SystemKeyboard _systemKeyboard;
        private TMP_InputField? _field;
        private Selectable? _send;
        private LineKeyboard? _keyboard;
        private bool _sending;
        private ChatSendEnd? _sendEnd;

        /// <param name="chat">The chat of the session, which sends the text.</param>
        /// <param name="keyboard">The system keyboard, for a player of a gamepad.</param>
        public ChatEntryScreen(SessionChat chat, SystemKeyboard keyboard)
        {
            _chat = chat ?? throw new ArgumentNullException(nameof(chat));
            _systemKeyboard = keyboard ?? throw new ArgumentNullException(nameof(keyboard));
        }

        public override bool IsPopup => true;

        protected override Selectable? FirstFocus => _field;

        /// <summary>The text in the line.</summary>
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

        /// <summary>True from Send until the entry has acted on the end of the send, in its next frame.</summary>
        internal bool IsSending => _sending || _sendEnd is not null;

        protected override void Build(RectTransform root)
        {
            var title = Text.Words(TextId.ChatMessage);
            var body = DialogPanel.BuildEmpty(root, Text, title);
            var rules = new TextEntryRules(
                MatchChat.MaxTextLength,
                KeepCharacter,
                Text.Words(TextId.ChatPlaceholder),
                MessageLineHeight);
            var field = TextEntryField.Build(body, Text, rules);
            field.onSubmit.AddListener(_ => RunCommand(SendLine));

            var buttons = MenuList.Horizontal(body, this);
            var send = buttons.AddButton(TextId.Send, Send);
            buttons.AddButton(TextId.Cancel, Close);
            buttons.LinkAbove(field);
            TextEntryField.LinkDown(field, send.Control);
            _field = field;
            _send = send.Control;
            _keyboard = _systemKeyboard.ForLine(field, rules, title, TextEntryScope.Chat);
            _chat.SendEnded += OnSendEnded;
        }

        protected override void OnFrame(float deltaSeconds)
        {
            if (_sendEnd is not { } end)
            {
                FollowKeyboard();
                return;
            }

            _sendEnd = null;

            if (end.WasSent)
            {
                Close();
                return;
            }

            if (Text.TryWords(end, out _))
            {
                Stack.Push(ChatNotice.NotSent(end));
            }
        }

        protected override void OnCovered() => _keyboard?.Covered();

        protected override void OnClosed() => _chat.SendEnded -= OnSendEnded;

        // A player's text keeps every character but the control characters, which a line never shows.
        private static char KeepCharacter(char added) => char.IsControl(added) ? '\0' : added;

        // Enter in the line presses Send. A on a gamepad opens the system
        // keyboard instead, while the platform has one and no send runs.
        private void SendLine()
        {
            if (!_sending && _keyboard is { TakesSubmit: true } keyboard)
            {
                Stack.Push(keyboard.Wait());
                return;
            }

            Send();
        }

        // The window of the system keyboard closed, with its text in the line: the focus goes down to Send,
        // as in Godot's entry. Or the window opens with the entry, for a player of a gamepad, while no send runs.
        private void FollowKeyboard()
        {
            if (_keyboard is null)
            {
                return;
            }

            if (_keyboard.TakeClosed())
            {
                _send?.Select();
                return;
            }

            if (_keyboard.OpensFirst && !_sending)
            {
                Stack.Push(_keyboard.Wait());
            }
        }

        /// <summary>
        /// The press of Send: sends the text in the line, or closes the entry when the line is empty.
        /// </summary>
        internal void Send()
        {
            if (_sending || _field == null)
            {
                return;
            }

            var text = _field.text.Trim();

            if (text.Length == 0)
            {
                Close();
                return;
            }

            // The entry waits for the end before the send starts, so it also takes an end that comes at once.
            _sending = true;

            if (!_chat.TrySend(text, out var refusal))
            {
                _sending = false;

                if (Text.TryWords(refusal, out _))
                {
                    Stack.Push(ChatNotice.NotSent(refusal));
                }
            }
        }

        // The end of this entry's send. The entry acts on it in its next frame.
        private void OnSendEnded(ChatSendEnd end)
        {
            if (!_sending)
            {
                return;
            }

            _sending = false;
            _sendEnd = end;
        }
    }
}
