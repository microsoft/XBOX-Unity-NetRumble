// Makes raw detail from a service safe to write into one log line.
#nullable enable

using System.Globalization;

namespace NetRumble.Platform
{
    /// <summary>Makes raw detail from a service safe to write into one log line.</summary>
    /// <remarks>
    /// Raw detail can hold text that a service or another player wrote. A line break in it
    /// could start a false log line, so the detail loses its control characters before it
    /// reaches the log.
    /// </remarks>
    internal static class LogText
    {
        /// <summary>
        /// Returns <paramref name="text"/> with each control character, line separator and
        /// paragraph separator replaced by a space.
        /// </summary>
        public static string WithoutControlCharacters(string text)
        {
            // Most detail is clean, so the text comes back as it is, without a copy.
            char[]? cleaned = null;

            for (var index = 0; index < text.Length; index++)
            {
                if (BreaksLogLine(text[index]))
                {
                    cleaned ??= text.ToCharArray();
                    cleaned[index] = ' ';
                }
            }

            return cleaned is null ? text : new string(cleaned);
        }

        private static bool BreaksLogLine(char character)
        {
            if (char.IsControl(character))
            {
                return true;
            }

            var category = char.GetUnicodeCategory(character);
            return category == UnicodeCategory.LineSeparator || category == UnicodeCategory.ParagraphSeparator;
        }
    }
}
