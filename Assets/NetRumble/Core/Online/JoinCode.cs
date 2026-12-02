// The five-character code of a hosted match: the host shows it, and another player types it to join.
// Ported from Godot NetRumble party_service.gd.
#nullable enable

using System;

namespace NetRumble.Core.Online
{
    /// <summary>
    /// The code of a hosted match: five characters that the host reads out, and that another player
    /// types to join. The lobby publishes it as a search property, and the match's Party network uses
    /// it as its invitation.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The alphabet has no I, O, 0 or 1, so that a code read aloud over voice chat is not misheard.
    /// A typed code ignores case, white space and every character outside the alphabet.
    /// </para>
    /// <para>
    /// The start-up makes each new code from random bytes (<see cref="FromRandomBytes"/>), so the
    /// game rules make no random value. Never write a code to a log: <see cref="ToString"/> does not
    /// show it.
    /// </para>
    /// </remarks>
    public readonly struct JoinCode : IEquatable<JoinCode>
    {
        /// <summary>The number of characters of a code.</summary>
        public const int Length = 5;

        /// <summary>The characters of a code.</summary>
        public const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        private readonly string? _text;

        private JoinCode(string text) => _text = text;

        /// <summary>The code, for the screen and for the lobby service. Never write it to a log.</summary>
        public string Text => _text ?? string.Empty;

        /// <summary>True for the default value, which is no code.</summary>
        public bool IsEmpty => _text is null;

        /// <summary>
        /// Reads a code that a player typed. White space and every character outside the alphabet go,
        /// and lowercase letters become uppercase. False, with the empty code, unless exactly
        /// <see cref="Length"/> characters stay.
        /// </summary>
        public static bool TryParse(string? text, out JoinCode code)
        {
            code = default;
            if (text is null)
            {
                return false;
            }

            Span<char> kept = stackalloc char[Length];
            var count = 0;
            foreach (var typed in text)
            {
                var character = char.ToUpperInvariant(typed);
                if (Alphabet.IndexOf(character) < 0)
                {
                    continue;
                }

                if (count == Length)
                {
                    return false;
                }

                kept[count++] = character;
            }

            if (count != Length)
            {
                return false;
            }

            code = new JoinCode(new string(kept));
            return true;
        }

        /// <summary>
        /// Makes a new code from random bytes: one character for each of the first <see cref="Length"/>
        /// bytes. The alphabet has 32 characters, so each character is equally likely.
        /// </summary>
        /// <exception cref="ArgumentException">There are fewer than <see cref="Length"/> bytes.</exception>
        public static JoinCode FromRandomBytes(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length < Length)
            {
                throw new ArgumentException("A join code needs one random byte for each character.", nameof(bytes));
            }

            Span<char> characters = stackalloc char[Length];
            for (var index = 0; index < Length; index++)
            {
                characters[index] = Alphabet[bytes[index] % Alphabet.Length];
            }

            return new JoinCode(new string(characters));
        }

        public static bool operator ==(JoinCode left, JoinCode right) => left.Equals(right);

        public static bool operator !=(JoinCode left, JoinCode right) => !left.Equals(right);

        public bool Equals(JoinCode other) => string.Equals(_text, other._text, StringComparison.Ordinal);

        public override bool Equals(object? obj) => obj is JoinCode other && Equals(other);

        public override int GetHashCode() => _text is null ? 0 : StringComparer.Ordinal.GetHashCode(_text);

        /// <summary>A text for a log line that does not show the code.</summary>
        public override string ToString() => IsEmpty ? "no join code" : "a join code";
    }
}
