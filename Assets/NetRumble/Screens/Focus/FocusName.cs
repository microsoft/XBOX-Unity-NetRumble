// The fixed name of a control that can take the focus, for the outcome line of the focus: never the control's words.
#nullable enable

using System;
using NetRumble.Text;

namespace NetRumble.Screens.Focus
{
    /// <summary>
    /// The fixed name of a control that can take the focus, which the outcome line of the focus gives: a name of the
    /// code, such as the key of the control's words in the string table or the answer of a dialog's button, or the
    /// control's place in a list, such as the third row. Never the control's words, which can hold a player's name.
    /// </summary>
    /// <remarks>
    /// The default value names no control: nothing has the focus.
    /// <see cref="Unnamed"/> is a control that has the focus but no fixed name.
    /// </remarks>
    public readonly struct FocusName
    {
        private FocusName(string? code, string? place, int number, bool unnamed)
        {
            Code = code;
            Place = place;
            Number = number;
            IsUnnamed = unnamed;
        }

        /// <summary>A control with the focus that has no fixed name.</summary>
        public static FocusName Unnamed { get; } = new FocusName(null, null, 0, unnamed: true);

        /// <summary>
        /// A name of the code, such as <c>SignIn</c> or <c>Accept</c>, or null for a place or for no name.
        /// </summary>
        public string? Code { get; }

        /// <summary>
        /// The kind of a place in a list, such as <c>row</c> or <c>slot</c>,
        /// or null for a name of the code or for no name.
        /// </summary>
        public string? Place { get; }

        /// <summary>The number of the place in its list, from 1.</summary>
        public int Number { get; }

        /// <summary>True for a control that has the focus but no fixed name.</summary>
        public bool IsUnnamed { get; }

        /// <summary>
        /// The control whose words are <paramref name="words"/> of the string table, named by the key.
        /// </summary>
        public static FocusName Of(TextId words) => new FocusName(words.ToString(), null, 0, unnamed: false);

        /// <summary>A control named by a name of the code, such as the answer of a dialog's button.</summary>
        /// <exception cref="ArgumentException"><paramref name="code"/> is empty.</exception>
        public static FocusName Named(string code)
        {
            if (string.IsNullOrEmpty(code))
            {
                throw new ArgumentException("A control needs a name of the code.", nameof(code));
            }

            return new FocusName(code, null, 0, unnamed: false);
        }

        /// <summary>The control at place <paramref name="number"/> of a list, such as row 3 or slot 2.</summary>
        /// <param name="place">The kind of place: a word of lowercase letters, such as <c>row</c>.</param>
        /// <param name="number">The number of the place, from 1.</param>
        /// <exception cref="ArgumentException"><paramref name="place"/> is empty.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="number"/> is less than 1.</exception>
        public static FocusName At(string place, int number)
        {
            if (string.IsNullOrEmpty(place))
            {
                throw new ArgumentException("A place in a list needs its kind, such as row.", nameof(place));
            }

            if (number < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(number), number, "The places of a list count from 1.");
            }

            return new FocusName(null, place, number, unnamed: false);
        }
    }
}
