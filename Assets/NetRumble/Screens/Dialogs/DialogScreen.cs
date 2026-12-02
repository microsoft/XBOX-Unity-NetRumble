// The base of a dialog: a popup with a title, a message and buttons. It leaves the stack before it reports the answer.
// Ported from Godot NetRumble dialog_box.gd.
#nullable enable

using System;
using NetRumble.Screens.Focus;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Dialogs
{
    /// <summary>
    /// The base of a dialog: a popup with a title, a message and a row of buttons. Each button
    /// gives an answer, and the dialog reports the player's first answer, once.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The dialog leaves the stack before it reports the answer. The code that gets the answer
    /// often opens or replaces screens at once, so a dialog that closed after it could close
    /// the wrong screen.
    /// </para>
    /// <para>
    /// The first button gets the focus first, and Back gives the dialog's back answer, such as
    /// Cancel. When the dialog closes, the screen under it gives the focus back to the control
    /// that had it, such as the button that opened the dialog.
    /// </para>
    /// <para>
    /// The outcome line of the focus names each button by its answer, such as <c>Accept</c>, and never by its words.
    /// </para>
    /// </remarks>
    /// <typeparam name="TAnswer">The answers that the buttons give.</typeparam>
    public abstract class DialogScreen<TAnswer> : Screen
        where TAnswer : struct, Enum
    {
        private readonly Action<TAnswer> _answered;
        private MenuList? _buttons;
        private bool _hasAnswered;

        /// <param name="answered">Gets the player's answer, after the dialog has left the stack.</param>
        protected DialogScreen(Action<TAnswer> answered)
        {
            _answered = answered ?? throw new ArgumentNullException(nameof(answered));
        }

        public sealed override bool IsPopup => true;

        protected sealed override Selectable? FirstFocus => _buttons?.FirstFocus;

        /// <summary>The words of the title.</summary>
        protected abstract string Title { get; }

        /// <summary>The words of the message.</summary>
        protected abstract string Message { get; }

        /// <summary>The answer that Back gives.</summary>
        protected abstract TAnswer BackAnswer { get; }

        /// <summary>The buttons from left to right: the words of each, and the answer that it gives.</summary>
        protected abstract (string Words, TAnswer Answer)[] Buttons { get; }

        /// <summary>True for a dialog that reports a failure. Its title bar has the colours of a failure.</summary>
        protected virtual bool ReportsFailure => false;

        internal sealed override bool OpensWithErrorCue => ReportsFailure;

        protected sealed override void Build(RectTransform root)
        {
            // The look comes from the panel that the notices over the screens share.
            var body = ReportsFailure
                ? DialogPanel.BuildFailure(root, Text, Title, Message)
                : DialogPanel.Build(root, Text, Title, Message);
            var buttons = MenuList.Horizontal(body, this);

            foreach (var (words, answer) in Buttons)
            {
                buttons.AddButton(words, FocusName.Named(answer.ToString()), () => Answer(answer));
            }

            _buttons = buttons;
        }

        protected sealed override void OnBack() => Answer(BackAnswer);

        private void Answer(TAnswer answer)
        {
            if (_hasAnswered)
            {
                return;
            }

            _hasAnswered = true;
            Close();
            _answered(answer);
        }
    }
}
