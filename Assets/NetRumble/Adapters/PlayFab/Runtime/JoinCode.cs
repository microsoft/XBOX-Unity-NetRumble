using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// A short code that players type to find a lobby, as a fixed-size value.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It holds 1 to <see cref="MaxLength"/> ASCII letters and digits.
    /// Lowercase letters become uppercase, so a code ignores case.
    /// Only letters and digits are allowed, so a code is safe to put in a lobby search filter.
    /// A game chooses its own length. Godot NetRumble uses five characters.
    /// </para>
    /// <para>
    /// The default value is empty and stands for no code.
    /// A copy allocates nothing. Only <see cref="CopyToString"/> allocates.
    /// </para>
    /// </remarks>
    public unsafe struct JoinCode : IEquatable<JoinCode>
    {
        /// <summary>
        /// The largest number of characters. It is an assumption: players type the code, so it stays short.
        /// </summary>
        public const int MaxLength = 16;

        private fixed byte _text[MaxLength];
        private byte _length;

        /// <summary>
        /// Gets the number of characters. It is 0 for the default value.
        /// </summary>
        public readonly int Length
        {
            [HotPath]
            get => _length;
        }

        /// <summary>
        /// Gets a value that is true for the default value, which stands for no code.
        /// </summary>
        public readonly bool IsEmpty
        {
            [HotPath]
            get => _length == 0;
        }

        /// <summary>
        /// Makes a join code from text, for example from the text that a player typed.
        /// </summary>
        /// <param name="text">1 to <see cref="MaxLength"/> ASCII letters and digits.
        /// Lowercase letters become uppercase.</param>
        /// <param name="code">The code, or the default value when the text is not valid.</param>
        /// <returns>
        /// Success, <see cref="KitErrorCode.TextTooLong"/> when the text is too long,
        /// or <see cref="KitErrorCode.InvalidText"/> when it is empty or has another character.
        /// </returns>
        [HotPath]
        public static KitResult FromText(ReadOnlySpan<char> text, out JoinCode code)
        {
            code = default;
            KitResult check = AsciiText.CheckLettersAndDigits(text, MaxLength);
            if (check.Failed)
            {
                return check;
            }

            fixed (byte* destination = code._text)
            {
                AsciiText.StoreUpperCase(text, destination);
            }

            code._length = (byte)text.Length;
            return KitResult.Success;
        }

        /// <summary>
        /// Tells whether two codes are equal.
        /// </summary>
        /// <param name="left">The first code.</param>
        /// <param name="right">The second code.</param>
        /// <returns>True when the codes have the same characters.</returns>
        [HotPath]
        public static bool operator ==(JoinCode left, JoinCode right) => left.Equals(right);

        /// <summary>
        /// Tells whether two codes differ.
        /// </summary>
        /// <param name="left">The first code.</param>
        /// <param name="right">The second code.</param>
        /// <returns>True when the codes have different characters.</returns>
        [HotPath]
        public static bool operator !=(JoinCode left, JoinCode right) => !left.Equals(right);

        /// <summary>
        /// Copies the characters into a buffer that the caller owns, for example to show the code.
        /// </summary>
        /// <param name="destination">The buffer. It needs room for <see cref="Length"/> characters.</param>
        /// <param name="charsWritten">The number of characters copied.</param>
        /// <returns>
        /// Success, or <see cref="KitErrorCode.BufferTooSmall"/> when the buffer is too small. Then nothing is copied.
        /// </returns>
        [HotPath]
        public readonly KitResult CopyTo(Span<char> destination, out int charsWritten)
        {
            fixed (byte* text = _text)
            {
                return AsciiText.CopyTo(text, _length, destination, out charsWritten);
            }
        }

        /// <summary>
        /// Creates a new string with the characters, for an SDK call that needs a string.
        /// </summary>
        /// <returns>A new string. It is empty for the default value.</returns>
        /// <remarks>
        /// This method allocates a new string, as its name says.
        /// Do not call it on a hot path without an allow-list rule.
        /// </remarks>
        public readonly string CopyToString()
        {
            fixed (byte* text = _text)
            {
                return AsciiText.ToNewString(text, _length);
            }
        }

        /// <summary>
        /// Tells whether this code equals another code.
        /// </summary>
        /// <param name="other">The other code.</param>
        /// <returns>True when the codes have the same characters.</returns>
        [HotPath]
        public readonly bool Equals(JoinCode other)
        {
            if (_length != other._length)
            {
                return false;
            }

            fixed (byte* text = _text)
            {
                return AsciiText.SequenceEqual(text, other._text, _length);
            }
        }

        /// <summary>
        /// Tells whether this code equals an object.
        /// </summary>
        /// <param name="obj">The object.</param>
        /// <returns>True when the object is an equal code.</returns>
        [HotPath]
        public override readonly bool Equals(object obj) => obj is JoinCode other && Equals(other);

        /// <summary>
        /// Gets a hash code for the code.
        /// </summary>
        /// <returns>The hash code.</returns>
        [HotPath]
        public override readonly int GetHashCode()
        {
            fixed (byte* text = _text)
            {
                return AsciiText.Hash(text, _length);
            }
        }
    }
}
