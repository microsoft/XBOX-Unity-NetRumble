// The notice of a Host Match that did not start: why, and Godot's offer of a practice match offline instead.
// Ported from Godot NetRumble main_menu_screen.gd.
#nullable enable

using System;
using NetRumble.Screens.Dialogs;
using NetRumble.Text;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The notice of a Host Match that did not start, or whose opening failed:
    /// the words of the failure, then the question whether to play a practice match offline instead,
    /// with OK and Cancel. OK starts Practice; Cancel and Back stay at the main menu.
    /// </summary>
    /// <remarks>
    /// Online play needs the services, so a failure of Host Match is a dead end for now,
    /// and Godot offers Practice there rather than leave the player at the menu with nothing to do.
    /// </remarks>
    internal sealed class PracticeOfferNotice : DialogScreen<DialogAnswer>
    {
        private readonly FailureMessage _failure;

        /// <param name="failure">The words of the failure.</param>
        /// <param name="startPractice">Starts Practice, after the notice has left the stack.</param>
        /// <exception cref="ArgumentException">The failure is not set.</exception>
        public PracticeOfferNotice(FailureMessage failure, Action startPractice)
            : base(Answered(startPractice))
        {
            if (failure.NextStep == default)
            {
                throw new ArgumentException("The failure is not set. Make it with FailureMessages.", nameof(failure));
            }

            _failure = failure;
        }

        protected override string Title => Text.Words(TextId.CannotHost);

        protected override string Message
            => Text.Words(TextId.OfferPractice, TextArgument.Text("reason", Text.Words(_failure)));

        protected override bool ReportsFailure => true;

        protected override DialogAnswer BackAnswer => DialogAnswer.Cancel;

        protected override (string Words, DialogAnswer Answer)[] Buttons
            => new[] { (Text.Words(TextId.Ok), DialogAnswer.Accept), (Text.Words(TextId.Cancel), DialogAnswer.Cancel) };

        private static Action<DialogAnswer> Answered(Action startPractice)
        {
            if (startPractice is null)
            {
                throw new ArgumentNullException(nameof(startPractice));
            }

            return answer =>
            {
                if (answer == DialogAnswer.Accept)
                {
                    startPractice();
                }
            };
        }
    }
}
