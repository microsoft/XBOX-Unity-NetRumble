// A dialog that asks the player a question or tells the player something, with one or two buttons.
// Ported from Godot NetRumble dialog_box.gd.
#nullable enable

using System;

namespace NetRumble.Screens.Dialogs
{
    /// <summary>The answer of a <see cref="DialogBox"/>.</summary>
    /// <remarks>Zero is not an answer, so an unset value never reads as one.</remarks>
    public enum DialogAnswer : byte
    {
        /// <summary>The first button, such as OK.</summary>
        Accept = 1,

        /// <summary>The second button, such as Cancel.</summary>
        Cancel = 2,
    }

    /// <summary>What a <see cref="DialogBox"/> says: its title, its message, and the words of its buttons.</summary>
    /// <remarks>Each one comes from the string table, through <see cref="ScreenText"/>.</remarks>
    public sealed class DialogWords
    {
        /// <param name="accept">The words of the first button.</param>
        /// <param name="cancel">The words of the second button, or null for a dialog with one button.</param>
        public DialogWords(string title, string message, string accept, string? cancel = null)
        {
            Title = title ?? throw new ArgumentNullException(nameof(title));
            Message = message ?? throw new ArgumentNullException(nameof(message));
            Accept = accept ?? throw new ArgumentNullException(nameof(accept));
            Cancel = cancel;
        }

        public string Title { get; }

        public string Message { get; }

        public string Accept { get; }

        /// <summary>The words of the second button, or null when the dialog has one button.</summary>
        public string? Cancel { get; }
    }

    /// <summary>A dialog with a title, a message, and one or two buttons.</summary>
    /// <remarks>
    /// With two buttons, Back gives <see cref="DialogAnswer.Cancel"/>. With one button, Back
    /// gives <see cref="DialogAnswer.Accept"/>, the only answer.
    /// </remarks>
    public sealed class DialogBox : DialogScreen<DialogAnswer>
    {
        private readonly DialogWords _words;

        /// <param name="answered">Gets the player's answer, after the dialog has left the stack.</param>
        public DialogBox(DialogWords words, Action<DialogAnswer> answered)
            : base(answered)
        {
            _words = words ?? throw new ArgumentNullException(nameof(words));
        }

        protected override string Title => _words.Title;

        protected override string Message => _words.Message;

        protected override DialogAnswer BackAnswer => _words.Cancel is null ? DialogAnswer.Accept : DialogAnswer.Cancel;

        protected override (string Words, DialogAnswer Answer)[] Buttons => _words.Cancel is null
            ? new[] { (_words.Accept, DialogAnswer.Accept) }
            : new[] { (_words.Accept, DialogAnswer.Accept), (_words.Cancel, DialogAnswer.Cancel) };
    }
}
