// The dialog "Could Not Save": a save write failed, and the changes stay in the game. One OK, in failure colours.
// Ported from Godot NetRumble main.gd and dialog_box.gd.
#nullable enable

using System;
using NetRumble.Text;

namespace NetRumble.Screens.Dialogs
{
    /// <summary>
    /// The dialog "Could Not Save", which <see cref="SaveFailureNotice"/>
    /// opens after a write of the player's saves failed.
    /// </summary>
    /// <remarks>
    /// It has Godot's words and Godot's look of an error: the title bar has the colours of a failure,
    /// and OK is the only button. Godot puts the reason of the failure before the words; this dialog leaves it out,
    /// so the detail of a failure stays in the log, as for every failure that reaches a screen.
    /// </remarks>
    internal sealed class SaveFailedDialog : DialogScreen<DialogAnswer>
    {
        /// <param name="closed">Runs when the player has closed the dialog, after it has left the stack.</param>
        public SaveFailedDialog(Action<DialogAnswer> closed)
            : base(closed)
        {
        }

        protected override string Title => Text.Words(TextId.SaveFailedTitle);

        protected override string Message => Text.Words(TextId.SaveFailed);

        protected override bool ReportsFailure => true;

        protected override DialogAnswer BackAnswer => DialogAnswer.Accept;

        protected override (string Words, DialogAnswer Answer)[] Buttons
            => new[] { (Text.Words(TextId.Ok), DialogAnswer.Accept) };
    }
}
