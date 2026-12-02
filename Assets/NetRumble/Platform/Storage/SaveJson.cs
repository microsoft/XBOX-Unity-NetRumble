// Reads JSON text strictly into plain values, and writes JSON strings, for the formats of the saves.
#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NetRumble.Platform.Storage
{
    /// <summary>
    /// A small, strict JSON reader, and a writer of JSON strings, for the formats of the saves: the
    /// record of the XBOX saves, which keeps the game's JSON inside it, and the game's own payloads,
    /// such as the match history. The checks of a payload need its values and their types.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The reader follows the JSON grammar of RFC 8259. It gives plain values: null, a bool, a
    /// double for each number, a string, a list for an array, and a dictionary from name to value
    /// for an object. A name that comes twice in one object keeps its last value, as in Godot's
    /// reader.
    /// </para>
    /// <para>
    /// It refuses all other text: text after the value, a control character in a string, an escape
    /// that JSON does not have, half of a surrogate pair, a number with leading zeros, and arrays
    /// or objects deeper than 64 levels. Godot's reader takes some of that text, but neither game
    /// writes it, so the difference only makes a damaged file fail.
    /// </para>
    /// <para>
    /// Every number is a double, as in Godot's reader. So a whole number is a double without a
    /// fraction, below 2^63 in size, as Godot checks it.
    /// </para>
    /// </remarks>
    public static class SaveJson
    {
        private const int MaxDepth = 64;

        // The size limit of a whole number in Godot's check: 2^63.
        private const double IntegerLimit = 9223372036854775807.0;

        /// <summary>Reads a whole JSON text. False when the text is not JSON.</summary>
        /// <param name="text">The text.</param>
        /// <param name="value">The value of the text, or null when the method returns false.</param>
        public static bool TryParse(string text, out object? value)
        {
            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            return new Reader(text).TryReadDocument(out value);
        }

        /// <summary>True for a number that is not infinite and not NaN.</summary>
        public static bool IsNumber(object? value) => value is double number && IsFinite(number);

        /// <summary>True for a number without a fraction, below 2^63 in size.</summary>
        public static bool IsInteger(object? value)
            => value is double number
                && IsFinite(number)
                && Math.Floor(number) == number
                && Math.Abs(number) < IntegerLimit;

        /// <summary>
        /// Writes <paramref name="text"/> as a JSON string: in quotes, with an escape for the quote,
        /// the backslash and each control character.
        /// </summary>
        public static void AppendString(StringBuilder builder, string text)
        {
            if (builder is null)
            {
                throw new ArgumentNullException(nameof(builder));
            }

            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            builder.Append('"');

            foreach (var character in text)
            {
                switch (character)
                {
                    case '"':
                        builder.Append("\\\"");
                        break;
                    case '\\':
                        builder.Append("\\\\");
                        break;
                    case '\b':
                        builder.Append("\\b");
                        break;
                    case '\f':
                        builder.Append("\\f");
                        break;
                    case '\n':
                        builder.Append("\\n");
                        break;
                    case '\r':
                        builder.Append("\\r");
                        break;
                    case '\t':
                        builder.Append("\\t");
                        break;
                    default:
                        if (character < ' ')
                        {
                            builder.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            builder.Append(character);
                        }

                        break;
                }
            }

            builder.Append('"');
        }

        private static bool IsFinite(double number) => !double.IsNaN(number) && !double.IsInfinity(number);

        /// <summary>One pass over one JSON text.</summary>
        private sealed class Reader
        {
            private readonly string _text;
            private int _index;

            public Reader(string text) => _text = text;

            public bool TryReadDocument(out object? value)
            {
                SkipWhitespace();

                if (!TryReadValue(0, out value))
                {
                    value = null;
                    return false;
                }

                SkipWhitespace();

                if (_index != _text.Length)
                {
                    value = null;
                    return false;
                }

                return true;
            }

            private bool TryReadValue(int depth, out object? value)
            {
                value = null;

                if (_index >= _text.Length)
                {
                    return false;
                }

                switch (_text[_index])
                {
                    case '{':
                        return TryReadObject(depth + 1, out value);
                    case '[':
                        return TryReadArray(depth + 1, out value);
                    case '"':
                    {
                        var read = TryReadString(out var text);
                        value = text;
                        return read;
                    }

                    case 't':
                        value = true;
                        return TryReadWord("true");
                    case 'f':
                        value = false;
                        return TryReadWord("false");
                    case 'n':
                        return TryReadWord("null");
                    default:
                        return TryReadNumber(out value);
                }
            }

            private bool TryReadObject(int depth, out object? value)
            {
                value = null;

                if (depth > MaxDepth)
                {
                    return false;
                }

                var members = new Dictionary<string, object?>(StringComparer.Ordinal);
                _index++;
                SkipWhitespace();

                if (TrySkip('}'))
                {
                    value = members;
                    return true;
                }

                while (true)
                {
                    if (!Peek('"') || !TryReadString(out var name))
                    {
                        return false;
                    }

                    SkipWhitespace();

                    if (!TrySkip(':'))
                    {
                        return false;
                    }

                    SkipWhitespace();

                    if (!TryReadValue(depth, out var member))
                    {
                        return false;
                    }

                    members[name] = member;
                    SkipWhitespace();

                    if (TrySkip('}'))
                    {
                        value = members;
                        return true;
                    }

                    if (!TrySkip(','))
                    {
                        return false;
                    }

                    SkipWhitespace();
                }
            }

            private bool TryReadArray(int depth, out object? value)
            {
                value = null;

                if (depth > MaxDepth)
                {
                    return false;
                }

                var items = new List<object?>();
                _index++;
                SkipWhitespace();

                if (TrySkip(']'))
                {
                    value = items;
                    return true;
                }

                while (true)
                {
                    if (!TryReadValue(depth, out var item))
                    {
                        return false;
                    }

                    items.Add(item);
                    SkipWhitespace();

                    if (TrySkip(']'))
                    {
                        value = items;
                        return true;
                    }

                    if (!TrySkip(','))
                    {
                        return false;
                    }

                    SkipWhitespace();
                }
            }

            private bool TryReadString(out string text)
            {
                text = string.Empty;
                var builder = new StringBuilder();
                _index++;

                while (_index < _text.Length)
                {
                    var character = _text[_index++];

                    if (character == '"')
                    {
                        text = builder.ToString();
                        return true;
                    }

                    // JSON writes each control character as an escape.
                    if (character < ' ')
                    {
                        return false;
                    }

                    if (character != '\\')
                    {
                        builder.Append(character);
                        continue;
                    }

                    if (!TryReadEscape(builder))
                    {
                        return false;
                    }
                }

                return false;
            }

            private bool TryReadEscape(StringBuilder builder)
            {
                if (_index >= _text.Length)
                {
                    return false;
                }

                var escape = _text[_index++];

                switch (escape)
                {
                    case '"':
                    case '\\':
                    case '/':
                        builder.Append(escape);
                        return true;
                    case 'b':
                        builder.Append('\b');
                        return true;
                    case 'f':
                        builder.Append('\f');
                        return true;
                    case 'n':
                        builder.Append('\n');
                        return true;
                    case 'r':
                        builder.Append('\r');
                        return true;
                    case 't':
                        builder.Append('\t');
                        return true;
                    case 'u':
                        return TryReadUnicodeEscape(builder);
                    default:
                        return false;
                }
            }

            /// <summary>
            /// Reads the four hexadecimal digits of a \u escape, and the second escape of a surrogate pair.
            /// </summary>
            private bool TryReadUnicodeEscape(StringBuilder builder)
            {
                if (!TryReadHex(out var unit))
                {
                    return false;
                }

                if (char.IsLowSurrogate(unit))
                {
                    return false;
                }

                if (!char.IsHighSurrogate(unit))
                {
                    builder.Append(unit);
                    return true;
                }

                // The first half of a surrogate pair comes only with its second half, as a second escape.
                if (!TrySkip('\\') || !TrySkip('u') || !TryReadHex(out var second) || !char.IsLowSurrogate(second))
                {
                    return false;
                }

                builder.Append(unit).Append(second);
                return true;
            }

            private bool TryReadHex(out char unit)
            {
                unit = '\0';

                if (_text.Length - _index < 4)
                {
                    return false;
                }

                var code = 0;

                for (var offset = 0; offset < 4; offset++)
                {
                    var digit = HexValue(_text[_index + offset]);

                    if (digit < 0)
                    {
                        return false;
                    }

                    code = (code << 4) | digit;
                }

                _index += 4;
                unit = (char)code;
                return true;
            }

            /// <summary>
            /// Reads a number with the grammar of JSON: a sign,
            /// an integer part without leading zeros, a fraction, an exponent.
            /// </summary>
            private bool TryReadNumber(out object? value)
            {
                value = null;
                var start = _index;
                TrySkip('-');
                var first = _index < _text.Length ? _text[_index] : '\0';

                // JSON has no leading zeros: a zero stands alone before the fraction.
                if (first == '0')
                {
                    _index++;
                }
                else if (first >= '1' && first <= '9')
                {
                    SkipDigits();
                }
                else
                {
                    return false;
                }

                if (TrySkip('.') && !SkipDigits())
                {
                    return false;
                }

                if ((TrySkip('e') || TrySkip('E')) && !SkipExponent())
                {
                    return false;
                }

                var number = _text.Substring(start, _index - start);

                // A number too large for a double reads as infinite,
                // or fails here, and a payload check then fails either way.
                if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
                {
                    return false;
                }

                value = parsed;
                return true;
            }

            private bool SkipExponent()
            {
                if (!TrySkip('+'))
                {
                    TrySkip('-');
                }

                return SkipDigits();
            }

            /// <summary>Skips the digits that come next. True when there was at least one.</summary>
            private bool SkipDigits()
            {
                var start = _index;

                while (_index < _text.Length && _text[_index] >= '0' && _text[_index] <= '9')
                {
                    _index++;
                }

                return _index > start;
            }

            private bool TryReadWord(string word)
            {
                if (_text.Length - _index < word.Length
                    || string.CompareOrdinal(_text, _index, word, 0, word.Length) != 0)
                {
                    return false;
                }

                _index += word.Length;
                return true;
            }

            private void SkipWhitespace()
            {
                while (_index < _text.Length)
                {
                    var character = _text[_index];

                    if (character != ' ' && character != '\t' && character != '\n' && character != '\r')
                    {
                        return;
                    }

                    _index++;
                }
            }

            private bool Peek(char character) => _index < _text.Length && _text[_index] == character;

            private bool TrySkip(char character)
            {
                if (!Peek(character))
                {
                    return false;
                }

                _index++;
                return true;
            }

            private static int HexValue(char character)
            {
                if (character >= '0' && character <= '9')
                {
                    return character - '0';
                }

                if (character >= 'a' && character <= 'f')
                {
                    return character - 'a' + 10;
                }

                if (character >= 'A' && character <= 'F')
                {
                    return character - 'A' + 10;
                }

                return -1;
            }
        }
    }
}
