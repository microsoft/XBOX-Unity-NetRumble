using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// A serialized Party network descriptor, as a fixed-size value.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It holds 1 to <see cref="MaxLength"/> printable ASCII characters, from the space to the tilde.
    /// Party serializes a network descriptor into at most 448 characters
    /// (<c>c_maxSerializedNetworkDescriptorStringLength</c> in the GDK header <c>Party.h</c>).
    /// The SDK documents no character set, so <see cref="FromText"/> fails clearly on any other character.
    /// </para>
    /// <para>
    /// The value is large, so pass it with <c>in</c>.
    /// The default value is empty and stands for no network.
    /// A copy allocates nothing. Only <see cref="CopyToString"/> allocates.
    /// </para>
    /// </remarks>
    public unsafe struct NetworkDescriptor : IEquatable<NetworkDescriptor>
    {
        /// <summary>
        /// The largest number of characters.
        /// </summary>
        public const int MaxLength = 448;

        private fixed byte _text[MaxLength];
        private ushort _length;

        /// <summary>
        /// Gets the number of characters. It is 0 for the default value.
        /// </summary>
        public readonly int Length
        {
            [HotPath]
            get => _length;
        }

        /// <summary>
        /// Gets a value that is true for the default value, which stands for no network.
        /// </summary>
        public readonly bool IsEmpty
        {
            [HotPath]
            get => _length == 0;
        }

        /// <summary>
        /// Makes a network descriptor from text, for example from the string that the SDK serialized.
        /// </summary>
        /// <param name="text">1 to <see cref="MaxLength"/> printable ASCII characters.</param>
        /// <param name="descriptor">The descriptor, or the default value when the text is not valid.</param>
        /// <returns>
        /// Success, <see cref="KitErrorCode.TextTooLong"/> when the text is too long,
        /// or <see cref="KitErrorCode.InvalidText"/> when it is empty or has another character.
        /// </returns>
        [HotPath]
        public static KitResult FromText(ReadOnlySpan<char> text, out NetworkDescriptor descriptor)
        {
            descriptor = default;
            KitResult check = AsciiText.CheckPrintable(text, MaxLength);
            if (check.Failed)
            {
                return check;
            }

            fixed (byte* destination = descriptor._text)
            {
                AsciiText.Store(text, destination);
            }

            descriptor._length = (ushort)text.Length;
            return KitResult.Success;
        }

        /// <summary>
        /// Tells whether two descriptors are equal.
        /// </summary>
        /// <param name="left">The first descriptor.</param>
        /// <param name="right">The second descriptor.</param>
        /// <returns>True when the descriptors have the same characters.</returns>
        [HotPath]
        public static bool operator ==(in NetworkDescriptor left, in NetworkDescriptor right) => left.Equals(right);

        /// <summary>
        /// Tells whether two descriptors differ.
        /// </summary>
        /// <param name="left">The first descriptor.</param>
        /// <param name="right">The second descriptor.</param>
        /// <returns>True when the descriptors have different characters.</returns>
        [HotPath]
        public static bool operator !=(in NetworkDescriptor left, in NetworkDescriptor right) => !left.Equals(right);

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
        /// Creates a new string with the characters, for the SDK call that reads a serialized descriptor.
        /// </summary>
        /// <returns>A new string. It is empty for the default value.</returns>
        /// <remarks>
        /// This method allocates a new string, as its name says.
        /// Do not call it on a hot path without an allow-list rule.
        /// </remarks>
        public readonly string CopyToString()
        {
            // The descriptor makes its own string, not through AsciiText.ToNewString, which other ID types share.
            // An allow-list rule with a "via" covers a shared site only when every hot-path chain to
            // it passes one method, so a separate site lets the allow list name this method alone.
            Span<char> characters = stackalloc char[MaxLength];
            _ = CopyTo(characters, out int length);
            return new string(characters.Slice(0, length));
        }

        /// <summary>
        /// Tells whether this descriptor equals another descriptor.
        /// </summary>
        /// <param name="other">The other descriptor.</param>
        /// <returns>True when the descriptors have the same characters.</returns>
        [HotPath]
        public readonly bool Equals(NetworkDescriptor other)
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
        /// Tells whether this descriptor equals an object.
        /// </summary>
        /// <param name="obj">The object.</param>
        /// <returns>True when the object is an equal descriptor.</returns>
        [HotPath]
        public override readonly bool Equals(object obj) => obj is NetworkDescriptor other && Equals(other);

        /// <summary>
        /// Gets a hash code for the descriptor.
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
