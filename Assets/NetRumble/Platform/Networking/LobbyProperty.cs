#nullable enable

using System;

namespace NetRumble.Platform.Networking
{
    /// <summary>One search property of a lobby: a key and its value.</summary>
    /// <remarks>
    /// NetRumble's game rules choose the keys and the values. The lobby adapter
    /// publishes them as they are, and turns the properties of a search filter into equality
    /// tests. Keys and values are tokens (<see cref="IsToken"/>), so a filter can quote them
    /// without escaping.
    /// </remarks>
    public readonly struct LobbyProperty
    {
        /// <summary>The longest key or value, in characters.</summary>
        public const int MaxTokenLength = 64;

        private readonly string? _key;
        private readonly string? _value;

        /// <exception cref="ArgumentException">The key or the value is not a token.</exception>
        public LobbyProperty(string key, string value)
        {
            if (!IsToken(key))
            {
                throw new ArgumentException("A lobby search key must be a token.", nameof(key));
            }

            if (!IsToken(value))
            {
                throw new ArgumentException("A lobby search value must be a token.", nameof(value));
            }

            _key = key;
            _value = value;
        }

        /// <summary>The search key, such as <c>string_key3</c>.</summary>
        public string Key => _key ?? string.Empty;

        /// <summary>The value.</summary>
        public string Value => _value ?? string.Empty;

        /// <summary>
        /// Whether <paramref name="text"/> is a token: 1 to <see cref="MaxTokenLength"/>
        /// letters, digits and the characters <c>. _ + -</c>. A token needs no escaping in a
        /// search filter or a log line.
        /// </summary>
        public static bool IsToken(string? text)
        {
            if (string.IsNullOrEmpty(text) || text!.Length > MaxTokenLength)
            {
                return false;
            }

            foreach (var character in text)
            {
                if (!IsTokenCharacter(character))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsTokenCharacter(char character)
            => (character >= 'a' && character <= 'z')
                || (character >= 'A' && character <= 'Z')
                || (character >= '0' && character <= '9')
                || character == '.'
                || character == '_'
                || character == '+'
                || character == '-';
    }
}
