// Writes and reads the texts of Quick Match's lobby properties in one exact form: whole numbers and small JSON texts.
// Ported from Godot NetRumble party_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    /// <summary>
    /// Writes and reads the texts of Quick Match's lobby properties in one exact form: whole
    /// numbers, and small JSON texts of tokens, whole numbers and player keys.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The writer makes the text that Godot NetRumble's JSON writer makes for the same values: the
    /// names of each object in alphabetical order, and no spaces. Each text value is a token
    /// (<see cref="LobbyProperty.IsToken"/>), so no character needs an escape.
    /// </para>
    /// <para>
    /// The reader takes exactly the text that the writer makes, and nothing else: no spaces, no
    /// escapes, no other order of names or keys, and no sign or leading zero in a number. Other
    /// players write these properties, so a text in any other form is not trusted.
    /// </para>
    /// </remarks>
    internal static class CanonicalText
    {
        // The digits of int.MaxValue.
        private const int MaxCountDigits = 10;

        /// <summary>The text of a whole number that is zero or more.</summary>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is negative.</exception>
        public static string Count(int value)
        {
            if (value < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), "A count is zero or more.");
            }

            return value.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Reads a whole text that <see cref="Count"/> wrote.</summary>
        public static bool TryParseCount(string? text, out int value)
        {
            var index = 0;
            if (text is not null && TryReadCount(text, ref index, out value) && index == text.Length)
            {
                return true;
            }

            value = 0;
            return false;
        }

        /// <summary>
        /// Copies <paramref name="keys"/> into a new array, in the order of
        /// <see cref="PlayerKey.CompareTo"/>, so that every device writes the same text.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="keys"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// A key is <see cref="PlayerKey.None"/>, a key appears twice, or there are more than
        /// <paramref name="maxCount"/> keys.
        /// </exception>
        public static PlayerKey[] SortedKeys(IReadOnlyList<PlayerKey> keys, int maxCount, string parameterName)
        {
            if (keys is null)
            {
                throw new ArgumentNullException(parameterName);
            }

            if (keys.Count > maxCount)
            {
                throw new ArgumentException("The list holds more players than it can.", parameterName);
            }

            var sorted = new PlayerKey[keys.Count];
            for (var index = 0; index < sorted.Length; index++)
            {
                if (keys[index].IsNone)
                {
                    throw new ArgumentException("Each entry of the list is a player.", parameterName);
                }

                sorted[index] = keys[index];
            }

            Array.Sort(sorted);
            for (var index = 1; index < sorted.Length; index++)
            {
                if (sorted[index - 1] == sorted[index])
                {
                    throw new ArgumentException("Each player is in the list once.", parameterName);
                }
            }

            return sorted;
        }

        /// <summary>Writes a token as a JSON text value.</summary>
        public static void AppendToken(StringBuilder text, string token) => text.Append('"').Append(token).Append('"');

        /// <summary>
        /// Writes player keys as a JSON array of objects with an <c>id</c> and a <c>type</c>, in the
        /// order given. Give the keys of <see cref="SortedKeys"/>.
        /// </summary>
        public static void AppendPlayerKeys(StringBuilder text, ReadOnlySpan<PlayerKey> keys)
        {
            text.Append('[');
            for (var index = 0; index < keys.Length; index++)
            {
                if (index > 0)
                {
                    text.Append(',');
                }

                text.Append("{\"id\":");
                AppendToken(text, keys[index].Id);
                text.Append(",\"type\":");
                AppendToken(text, keys[index].Type);
                text.Append('}');
            }

            text.Append(']');
        }

        /// <summary>The JSON array of <see cref="AppendPlayerKeys"/> as a whole text.</summary>
        public static string PlayerKeys(ReadOnlySpan<PlayerKey> keys)
        {
            var text = new StringBuilder(2 + (keys.Length * 48));
            AppendPlayerKeys(text, keys);
            return text.ToString();
        }

        /// <summary>
        /// Reads a whole text that <see cref="PlayerKeys"/> wrote, with at most <paramref name="maxCount"/> keys.
        /// </summary>
        public static bool TryReadPlayerKeys(string? text, int maxCount, out PlayerKey[] keys)
        {
            var index = 0;
            if (text is not null && TryReadPlayerKeys(text, ref index, maxCount, out keys) && index == text.Length)
            {
                return true;
            }

            keys = Array.Empty<PlayerKey>();
            return false;
        }

        /// <summary>
        /// Reads the JSON array of <see cref="AppendPlayerKeys"/> at <paramref name="index"/>, and
        /// moves the index past it. The keys must be in the order of <see cref="PlayerKey.CompareTo"/>,
        /// each one once.
        /// </summary>
        public static bool TryReadPlayerKeys(string text, ref int index, int maxCount, out PlayerKey[] keys)
        {
            keys = Array.Empty<PlayerKey>();
            if (!Expect(text, ref index, "["))
            {
                return false;
            }

            if (Expect(text, ref index, "]"))
            {
                return true;
            }

            var read = new List<PlayerKey>();
            while (true)
            {
                if (read.Count == maxCount
                    || !Expect(text, ref index, "{\"id\":")
                    || !TryReadToken(text, ref index, out var id)
                    || !Expect(text, ref index, ",\"type\":")
                    || !TryReadToken(text, ref index, out var type)
                    || !Expect(text, ref index, "}"))
                {
                    return false;
                }

                var key = new PlayerKey(type, id);
                if (read.Count > 0 && read[read.Count - 1].CompareTo(key) >= 0)
                {
                    return false;
                }

                read.Add(key);
                if (Expect(text, ref index, "]"))
                {
                    keys = read.ToArray();
                    return true;
                }

                if (!Expect(text, ref index, ","))
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// Moves <paramref name="index"/> past <paramref name="literal"/> when the text has it there.
        /// </summary>
        public static bool Expect(string text, ref int index, string literal)
        {
            if (text.Length - index < literal.Length)
            {
                return false;
            }

            for (var offset = 0; offset < literal.Length; offset++)
            {
                if (text[index + offset] != literal[offset])
                {
                    return false;
                }
            }

            index += literal.Length;
            return true;
        }

        /// <summary>Reads a JSON text value that is a token, and moves the index past it.</summary>
        public static bool TryReadToken(string text, ref int index, out string token)
        {
            token = string.Empty;
            if (index >= text.Length || text[index] != '"')
            {
                return false;
            }

            var start = index + 1;
            var end = text.IndexOf('"', start);
            if (end < 0 || end - start > LobbyProperty.MaxTokenLength)
            {
                return false;
            }

            var candidate = text.Substring(start, end - start);
            if (!LobbyProperty.IsToken(candidate))
            {
                return false;
            }

            token = candidate;
            index = end + 1;
            return true;
        }

        /// <summary>
        /// Reads a whole number that is zero or more, with no sign and no leading zero, and moves the
        /// index past it.
        /// </summary>
        public static bool TryReadCount(string text, ref int index, out int value)
        {
            value = 0;
            var start = index;
            long total = 0;
            while (index < text.Length && text[index] >= '0' && text[index] <= '9')
            {
                if (index - start == MaxCountDigits)
                {
                    return false;
                }

                total = (total * 10) + (text[index] - '0');
                index++;
            }

            var digits = index - start;
            if (digits == 0 || (digits > 1 && text[start] == '0') || total > int.MaxValue)
            {
                return false;
            }

            value = (int)total;
            return true;
        }
    }
}
