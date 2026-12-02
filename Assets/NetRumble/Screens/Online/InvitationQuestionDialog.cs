// The "Join Match" question before a pending invitation ends the player's current play, with OK and Cancel.
// Ported from Godot NetRumble invite_router.gd and MonoGame
// NetRumble InviteRouter.cs.
#nullable enable

using System;
using NetRumble.Screens.Dialogs;
using NetRumble.Text;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The question before a pending invitation ends the player's current play, with the words of Godot and MonoGame:
    /// "Join Match", "Leave the current match and join your friend's match?", with OK and Cancel. Back gives Cancel.
    /// </summary>
    /// <remarks>
    /// OK passes on the player's join, and Cancel the player's stay, after the dialog has left the stack.
    /// When the question closes itself, the screens of invitations take the dialog off the stack with no answer.
    /// </remarks>
    internal sealed class InvitationQuestionDialog : DialogScreen<DialogAnswer>
    {
        /// <param name="question">The question that the dialog shows, which gets the player's answer.</param>
        /// <param name="answered">Runs after each answer,
        /// once the dialog has left the stack, before the question gets it.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public InvitationQuestionDialog(InvitationQuestion question, Action answered)
            : base(Answering(question, answered))
        {
        }

        protected override string Title => Text.Words(TextId.JoinMatch);

        protected override string Message => Text.Words(TextId.InviteLeaveQuestion);

        protected override DialogAnswer BackAnswer => DialogAnswer.Cancel;

        protected override (string Words, DialogAnswer Answer)[] Buttons
            => new[] { (Text.Words(TextId.Ok), DialogAnswer.Accept), (Text.Words(TextId.Cancel), DialogAnswer.Cancel) };

        private static Action<DialogAnswer> Answering(InvitationQuestion question, Action answered)
        {
            if (question is null)
            {
                throw new ArgumentNullException(nameof(question));
            }

            if (answered is null)
            {
                throw new ArgumentNullException(nameof(answered));
            }

            return answer =>
            {
                answered();

                if (answer == DialogAnswer.Accept)
                {
                    question.Join();
                }
                else
                {
                    question.Stay();
                }
            };
        }
    }
}
