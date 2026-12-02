using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// The ID of a PlayFab entity, such as a title player account, as a fixed-size value.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It holds 1 to <see cref="MaxLength"/> ASCII letters and digits, and it is case sensitive. Party allows at
    /// most 20 characters in an entity ID (<c>c_maxEntityIdStringLength</c> in the GDK header <c>Party.h</c>).
    /// </para>
    /// <para>
    /// The default value is empty and stands for no entity.
    /// A copy allocates nothing. Only <see cref="CopyToString"/> allocates.
    /// </para>
    /// </remarks>
    public unsafe struct EntityId : IEquatable<EntityId>
    {
        /// <summary>
        /// The largest number of characters.
        /// </summary>
        public const int MaxLength = 20;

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
        /// Gets a value that is true for the default value, which stands for no entity.
        /// </summary>
        public readonly bool IsEmpty
        {
            [HotPath]
            get => _length == 0;
        }

        /// <summary>
        /// Makes an entity ID from text, for example from a string that the SDK gave.
        /// </summary>
        /// <param name="text">1 to <see cref="MaxLength"/> ASCII letters and digits.</param>
        /// <param name="id">The ID, or the default value when the text is not valid.</param>
        /// <returns>
        /// Success, <see cref="KitErrorCode.TextTooLong"/> when the text is too long,
        /// or <see cref="KitErrorCode.InvalidText"/> when it is empty or has another character.
        /// </returns>
        [HotPath]
        public static KitResult FromText(ReadOnlySpan<char> text, out EntityId id)
        {
            id = default;
            KitResult check = AsciiText.CheckLettersAndDigits(text, MaxLength);
            if (check.Failed)
            {
                return check;
            }

            fixed (byte* destination = id._text)
            {
                AsciiText.Store(text, destination);
            }

            id._length = (byte)text.Length;
            return KitResult.Success;
        }

        /// <summary>
        /// Tells whether two IDs are equal.
        /// </summary>
        /// <param name="left">The first ID.</param>
        /// <param name="right">The second ID.</param>
        /// <returns>True when the IDs have the same characters.</returns>
        [HotPath]
        public static bool operator ==(EntityId left, EntityId right) => left.Equals(right);

        /// <summary>
        /// Tells whether two IDs differ.
        /// </summary>
        /// <param name="left">The first ID.</param>
        /// <param name="right">The second ID.</param>
        /// <returns>True when the IDs have different characters.</returns>
        [HotPath]
        public static bool operator !=(EntityId left, EntityId right) => !left.Equals(right);

        /// <summary>
        /// Copies the characters into a buffer that the caller owns.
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
        /// Tells whether this ID equals another ID.
        /// </summary>
        /// <param name="other">The other ID.</param>
        /// <returns>True when the IDs have the same characters.</returns>
        [HotPath]
        public readonly bool Equals(EntityId other)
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
        /// Tells whether this ID equals an object.
        /// </summary>
        /// <param name="obj">The object.</param>
        /// <returns>True when the object is an equal ID.</returns>
        [HotPath]
        public override readonly bool Equals(object obj) => obj is EntityId other && Equals(other);

        /// <summary>
        /// Gets a hash code for the ID.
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
