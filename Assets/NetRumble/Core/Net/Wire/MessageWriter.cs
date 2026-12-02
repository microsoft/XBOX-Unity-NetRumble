// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Net/Wire/MessageWriter.cs at ff49202 (MIT).
#nullable enable

using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace NetRumble.Core.Net.Wire
{
    /// <summary>
    /// Builds one message into a buffer that the caller owns: the header first, then the
    /// payload.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Little-endian throughout, through <see cref="BinaryPrimitives"/>, so the byte order
    /// does not depend on the device.
    /// </para>
    /// <para>
    /// A write that does not fit sets <see cref="Overflowed"/> instead of throwing. The
    /// sender then refuses the message and reports it, because a message that is too large
    /// must never be cut or dropped without a word.
    /// </para>
    /// </remarks>
    internal ref struct MessageWriter
    {
        private readonly Span<byte> _buffer;
        private int _length;

        public MessageWriter(Span<byte> buffer, MessageType type)
        {
            _buffer = buffer;
            Type = type;
            Overflowed = buffer.Length < MessageHeader.Size;
            _length = 0;

            if (!Overflowed)
            {
                MessageHeader.Write(buffer, type);
                _length = MessageHeader.Size;
            }
        }

        public MessageType Type { get; }

        /// <summary>True when a write did not fit. The message must not be sent.</summary>
        public bool Overflowed { get; private set; }

        public void WriteByte(byte value)
        {
            if (TryReserve(1, out var destination))
            {
                destination[0] = value;
            }
        }

        public void WriteBool(bool value) => WriteByte(value ? (byte)1 : (byte)0);

        public void WriteUShort(ushort value)
        {
            if (TryReserve(2, out var destination))
            {
                BinaryPrimitives.WriteUInt16LittleEndian(destination, value);
            }
        }

        public void WriteInt(int value)
        {
            if (TryReserve(4, out var destination))
            {
                BinaryPrimitives.WriteInt32LittleEndian(destination, value);
            }
        }

        public void WriteULong(ulong value)
        {
            if (TryReserve(8, out var destination))
            {
                BinaryPrimitives.WriteUInt64LittleEndian(destination, value);
            }
        }

        public void WriteFloat(float value) => WriteInt(BitConverter.SingleToInt32Bits(value));

        public void WriteVector2(Vector2 value)
        {
            WriteFloat(value.X);
            WriteFloat(value.Y);
        }

        /// <summary>
        /// Writes a string as a one-byte length and its UTF-8 bytes. A longer string is cut
        /// at a character boundary to <paramref name="maxBytes"/>, which is at most 255.
        /// </summary>
        public void WriteString(string? text, int maxBytes)
        {
            var characters = FitUtf8((text ?? string.Empty).AsSpan(), maxBytes);
            var byteCount = Encoding.UTF8.GetByteCount(characters);
            WriteByte((byte)byteCount);

            if (TryReserve(byteCount, out var destination))
            {
                Encoding.UTF8.GetBytes(characters, destination);
            }
        }

        /// <summary>Writes a list count that fits in one byte.</summary>
        public void WriteCount8(int count)
        {
            if (count < 0 || count > byte.MaxValue)
            {
                Overflowed = true;
                return;
            }

            WriteByte((byte)count);
        }

        /// <summary>Writes a list count that fits in two bytes.</summary>
        public void WriteCount16(int count)
        {
            if (count < 0 || count > ushort.MaxValue)
            {
                Overflowed = true;
                return;
            }

            WriteUShort((ushort)count);
        }

        /// <summary>
        /// Stores the payload length in the header and returns the finished message. Call it
        /// only when <see cref="Overflowed"/> is false.
        /// </summary>
        public ReadOnlySpan<byte> Finish()
        {
            MessageHeader.WritePayloadLength(_buffer, _length - MessageHeader.Size);
            return _buffer.Slice(0, _length);
        }

        /// <summary>The longest prefix of <paramref name="characters"/> that fits in the bytes.</summary>
        private static ReadOnlySpan<char> FitUtf8(ReadOnlySpan<char> characters, int maxBytes)
        {
            var total = 0;
            var index = 0;

            while (index < characters.Length)
            {
                // A surrogate pair is one character, so it is kept or cut as a unit.
                var unit = char.IsHighSurrogate(characters[index])
                    && index + 1 < characters.Length
                    && char.IsLowSurrogate(characters[index + 1])
                        ? 2
                        : 1;

                var unitBytes = Encoding.UTF8.GetByteCount(characters.Slice(index, unit));

                if (total + unitBytes > maxBytes)
                {
                    break;
                }

                total += unitBytes;
                index += unit;
            }

            return characters.Slice(0, index);
        }

        private bool TryReserve(int count, out Span<byte> destination)
        {
            if (Overflowed || _length + count > _buffer.Length)
            {
                Overflowed = true;
                destination = default;
                return false;
            }

            destination = _buffer.Slice(_length, count);
            _length += count;
            return true;
        }
    }
}
