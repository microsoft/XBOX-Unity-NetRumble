// Makes the words of a text: its entry from the string table, with each placeholder filled.
#nullable enable

using System;
using System.Globalization;
using System.Text;

namespace NetRumble.Text
{
    /// <summary>
    /// Makes the words of a text: its entry from <see cref="EnglishText"/>, with each
    /// placeholder, such as <c>{player}</c>, filled from a <see cref="TextArgument"/>.
    /// </summary>
    public static class TextFormatter
    {
        /// <summary>The words of <paramref name="id"/>, with its placeholders filled.</summary>
        /// <param name="culture">The culture that writes the numbers of the text.</param>
        /// <param name="arguments">A value for each placeholder of the text.</param>
        /// <exception cref="ArgumentException">A placeholder of the text has no value.</exception>
        public static string Format(TextId id, CultureInfo culture, params TextArgument[] arguments)
        {
            if (culture is null)
            {
                throw new ArgumentNullException(nameof(culture));
            }

            if (arguments is null)
            {
                throw new ArgumentNullException(nameof(arguments));
            }

            var entry = EnglishText.For(id);
            var open = entry.IndexOf('{');

            // Most texts have no placeholder, so they need no copy.
            if (open < 0)
            {
                return entry;
            }

            var words = new StringBuilder(entry.Length + 32);
            var copied = 0;

            // One pass from left to right, so a value that holds braces, such as a player's
            // name, is never read as a placeholder.
            while (open >= 0)
            {
                var close = entry.IndexOf('}', open + 1);

                if (close < 0)
                {
                    throw new FormatException($"The text {id} has a brace that is not closed.");
                }

                words.Append(entry, copied, open - copied);
                words.Append(ValueOf(id, entry, open + 1, close - open - 1, arguments).Render(culture));
                copied = close + 1;
                open = entry.IndexOf('{', copied);
            }

            return words.Append(entry, copied, entry.Length - copied).ToString();
        }

        /// <summary>The argument whose name is the placeholder at <paramref name="nameStart"/> in the entry.</summary>
        private static TextArgument ValueOf(
            TextId id,
            string entry,
            int nameStart,
            int nameLength,
            TextArgument[] arguments)
        {
            foreach (var argument in arguments)
            {
                if (argument.Name.Length == nameLength
                    && string.CompareOrdinal(entry, nameStart, argument.Name, 0, nameLength) == 0)
                {
                    return argument;
                }
            }

            throw new ArgumentException(
                $"The text {id} needs a value for {{{entry.Substring(nameStart, nameLength)}}}.",
                nameof(arguments));
        }
    }
}
