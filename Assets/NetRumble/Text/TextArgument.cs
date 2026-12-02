// A value for one named placeholder of a text, such as {player}.
#nullable enable

using System;
using System.Globalization;

namespace NetRumble.Text
{
    /// <summary>A value for one placeholder of a text, such as <c>{player}</c>.</summary>
    public readonly struct TextArgument
    {
        private readonly string? _name;
        private readonly string? _text;
        private readonly long? _number;

        private TextArgument(string name, string? text, long? number)
        {
            if (string.IsNullOrEmpty(name))
            {
                throw new ArgumentException("A placeholder has a name.", nameof(name));
            }

            _name = name;
            _text = text;
            _number = number;
        }

        /// <summary>The name of the placeholder without its braces: <c>player</c> for <c>{player}</c>.</summary>
        public string Name => _name ?? string.Empty;

        /// <summary>A value that the text shows as it is, such as a player's name or a version.</summary>
        public static TextArgument Text(string name, string value)
            => new TextArgument(name, value ?? throw new ArgumentNullException(nameof(value)), null);

        /// <summary>A whole number, which the text shows in the culture of the reader.</summary>
        public static TextArgument Number(string name, long value) => new TextArgument(name, null, value);

        /// <summary>The value as the text shows it.</summary>
        internal string Render(CultureInfo culture)
            => _number.HasValue ? _number.Value.ToString(culture) : _text ?? string.Empty;
    }
}
