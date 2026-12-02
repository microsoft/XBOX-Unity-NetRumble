// A dialog that reports a failure: a plain message from the string table, and a button for each next step.
#nullable enable

using System;
using NetRumble.Platform;
using NetRumble.Text;

namespace NetRumble.Screens.Dialogs
{
    /// <summary>What the player chose in a <see cref="FailureNotice"/>.</summary>
    /// <remarks>Zero is not a choice, so an unset value never reads as one.</remarks>
    public enum FailureChoice : byte
    {
        /// <summary>Try the failed action again.</summary>
        Retry = 1,

        /// <summary>Quit the game.</summary>
        Quit = 2,

        /// <summary>Go back to the screen before.</summary>
        Back = 3,

        /// <summary>Go back to the main menu.</summary>
        BackToMainMenu = 4,
    }

    /// <summary>A dialog that reports a failure, with a button for each next step of its message.</summary>
    /// <remarks>
    /// <para>
    /// The message comes from <see cref="FailureMessages"/>, so it is plain words from the
    /// string table, and the raw detail of the failure stays in the log. A call that the player
    /// canceled has no message, so it opens no notice.
    /// </para>
    /// <para>
    /// A step with Retry puts Retry first, so Retry gets the focus first. Back chooses the other
    /// part of the step: Quit, Back, or the main menu. A console gives the game no Quit
    /// (<see cref="GameExit"/>), so a console build offers Back in place of Quit.
    /// </para>
    /// </remarks>
    public sealed class FailureNotice : DialogScreen<FailureChoice>
    {
        private readonly TextId _title;
        private readonly FailureMessage _message;

        /// <param name="title">The title, which says what failed, such as a join.</param>
        /// <param name="message">The message and its next step, from <see cref="FailureMessages"/>.</param>
        /// <param name="chosen">Gets the player's choice, after the notice has left the stack.</param>
        /// <exception cref="ArgumentException">The title or the message is not set.</exception>
        public FailureNotice(TextId title, FailureMessage message, Action<FailureChoice> chosen)
            : base(chosen)
        {
            if (title == default)
            {
                throw new ArgumentException("The notice needs a title.", nameof(title));
            }

            if (message.NextStep == default)
            {
                throw new ArgumentException("The message is not set. Make it with FailureMessages.", nameof(message));
            }

            _title = title;
            _message = message;
        }

        protected override string Title => Text.Words(_title);

        protected override string Message => Text.Words(_message);

        protected override bool ReportsFailure => true;

        protected override FailureChoice BackAnswer => LeaveChoice(_message.NextStep);

        protected override (string Words, FailureChoice Answer)[] Buttons
        {
            get
            {
                var leave = LeaveChoice(_message.NextStep);
                var leaveButton = (Text.Words(WordsOf(leave)), leave);

                return _message.OffersRetry
                    ? new[] { (Text.Words(TextId.Retry), FailureChoice.Retry), leaveButton }
                    : new[] { leaveButton };
            }
        }

#pragma warning disable CS8524 // A value outside the enumeration is not a step. A missing step still shows as CS8509.
        /// <summary>The choice that leaves the failure behind: the part of the step that is not Retry.</summary>
        private static FailureChoice LeaveChoice(NextStep step) => step switch
        {
            // A console gives the game no Quit, so the player goes back.
            NextStep.Quit => DevicePlatform.IsConsole ? FailureChoice.Back : FailureChoice.Quit,
            NextStep.RetryOrQuit => DevicePlatform.IsConsole ? FailureChoice.Back : FailureChoice.Quit,
            NextStep.Back => FailureChoice.Back,
            NextStep.RetryOrBack => FailureChoice.Back,
            NextStep.BackToMainMenu => FailureChoice.BackToMainMenu,
        };

        private static TextId WordsOf(FailureChoice choice) => choice switch
        {
            FailureChoice.Retry => TextId.Retry,
            FailureChoice.Quit => TextId.Quit,
            FailureChoice.Back => TextId.Back,
            FailureChoice.BackToMainMenu => TextId.MainMenu,
        };
#pragma warning restore CS8524
    }
}
