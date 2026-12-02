// One failure as the player sees it: a plain message, and what the player can do next.
#nullable enable

using System;
using System.Globalization;

namespace NetRumble.Text
{
    /// <summary>What a player can do after a failure. A dialog shows a button for each choice.</summary>
    /// <remarks>Zero is not a step, so an unset value never reads as one.</remarks>
    public enum NextStep : byte
    {
        /// <summary>Quit the game, because the game cannot fix the failure.</summary>
        Quit = 1,

        /// <summary>Try again, or quit the game.</summary>
        RetryOrQuit = 2,

        /// <summary>Go back to the screen before.</summary>
        Back = 3,

        /// <summary>Try again, or go back to the screen before.</summary>
        RetryOrBack = 4,

        /// <summary>Go back to the main menu.</summary>
        BackToMainMenu = 5,
    }

    /// <summary>One failure as the player sees it: a plain message, and the next step.</summary>
    /// <remarks>
    /// <see cref="FailureMessages"/> makes each one from a failure value. The raw detail of a
    /// failure goes to the log, never into the message.
    /// </remarks>
    public readonly struct FailureMessage
    {
        private readonly TextArgument[]? _arguments;

        internal FailureMessage(TextId text, NextStep nextStep, params TextArgument[] arguments)
        {
            Text = text;
            NextStep = nextStep;
            _arguments = arguments;
        }

        /// <summary>The text of the message.</summary>
        public TextId Text { get; }

        /// <summary>What the player can do next.</summary>
        public NextStep NextStep { get; }

#pragma warning disable CS8524 // A value outside the enumeration is not a step. A missing step still shows as CS8509.
        /// <summary>True when the next step offers to try the failed action again.</summary>
        public bool OffersRetry => NextStep switch
        {
            NextStep.Quit => false,
            NextStep.RetryOrQuit => true,
            NextStep.Back => false,
            NextStep.RetryOrBack => true,
            NextStep.BackToMainMenu => false,
        };
#pragma warning restore CS8524

        /// <summary>The message in words, with its values filled in.</summary>
        /// <param name="culture">The culture that writes the numbers of the message.</param>
        public string Format(CultureInfo culture)
            => TextFormatter.Format(Text, culture, _arguments ?? Array.Empty<TextArgument>());

        /// <summary>The same message, with its values, and another next step.</summary>
        internal FailureMessage WithNextStep(NextStep nextStep)
            => new FailureMessage(Text, nextStep, _arguments ?? Array.Empty<TextArgument>());
    }
}
