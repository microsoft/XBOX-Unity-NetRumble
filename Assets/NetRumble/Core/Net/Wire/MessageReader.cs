// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Net/Wire/MessageReader.cs at ff49202 (MIT).
#nullable enable

using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace NetRumble.Core.Net.Wire
{
    /// <summary>
    /// Reads a message payload. Every read checks the length and returns a success flag, so
    /// a short or nonsense message is dropped and never throws in the network callback.
    /// </summary>
    /// <remarks>
    /// A <c>ref struct</c> over the caller's span, because the transport's bytes are valid
    /// only during its callback, and this makes keeping them a compile error.
    /// </remarks>
    internal ref struct MessageReader
    {
        private readonly ReadOnlySpan<byte> _data;
        private int _position;

        public MessageReader(ReadOnlySpan<byte> payload)
        {
            _data = payload;
            _position = 0;
        }

        /// <summary>Bytes not read yet.</summary>
        public readonly int Remaining => _data.Length - _position;

        /// <summary>
        /// True when the payload was read exactly. Bytes left over mean the sender's layout
        /// differs from this build's, so the caller drops the whole message.
        /// </summary>
        public readonly bool IsFullyConsumed => _position == _data.Length;

        public bool TryReadByte(out byte value)
        {
            if (Remaining < 1)
            {
                value = 0;
                return false;
            }

            value = _data[_position++];
            return true;
        }

        /// <summary>Reads a flag. Only 0 and 1 are flags.</summary>
        public bool TryReadBool(out bool value)
        {
            var ok = TryReadByte(out var raw) && raw <= 1;
            value = ok && raw == 1;
            return ok;
        }

        public bool TryReadUShort(out ushort value)
        {
            if (Remaining < 2)
            {
                value = 0;
                return false;
            }

            value = BinaryPrimitives.ReadUInt16LittleEndian(_data.Slice(_position));
            _position += 2;
            return true;
        }

        public bool TryReadInt(out int value)
        {
            if (Remaining < 4)
            {
                value = 0;
                return false;
            }

            value = BinaryPrimitives.ReadInt32LittleEndian(_data.Slice(_position));
            _position += 4;
            return true;
        }

        public bool TryReadULong(out ulong value)
        {
            if (Remaining < 8)
            {
                value = 0;
                return false;
            }

            value = BinaryPrimitives.ReadUInt64LittleEndian(_data.Slice(_position));
            _position += 8;
            return true;
        }

        /// <summary>
        /// Reads a float, and refuses NaN and infinity. One non-finite value reaching the
        /// simulation spreads through every collision it touches.
        /// </summary>
        public bool TryReadFloat(out float value)
        {
            if (!TryReadInt(out var bits))
            {
                value = 0.0f;
                return false;
            }

            value = BitConverter.Int32BitsToSingle(bits);
            return float.IsFinite(value);
        }

        public bool TryReadVector2(out Vector2 value)
        {
            if (!TryReadFloat(out var x) || !TryReadFloat(out var y))
            {
                value = Vector2.Zero;
                return false;
            }

            value = new Vector2(x, y);
            return true;
        }

        /// <summary>
        /// Reads a string of at most <paramref name="maxBytes"/> UTF-8 bytes. It allocates the
        /// string, so only roster and result messages use it, never a per-step message.
        /// </summary>
        public bool TryReadString(int maxBytes, out string value)
        {
            if (!TryReadUtf8(maxBytes, out var bytes))
            {
                value = string.Empty;
                return false;
            }

            value = bytes.Length == 0 ? string.Empty : Encoding.UTF8.GetString(bytes);
            return true;
        }

        /// <summary>Reads the bytes of a string without decoding them.</summary>
        public bool TryReadUtf8(int maxBytes, out ReadOnlySpan<byte> bytes)
        {
            bytes = default;

            if (!TryReadByte(out var length) || length > maxBytes || Remaining < length)
            {
                return false;
            }

            bytes = _data.Slice(_position, length);
            _position += length;
            return true;
        }

        /// <summary>
        /// Reads a one-byte count and refuses it when it is over <paramref name="max"/> or when
        /// the payload is too short to hold that many items.
        /// </summary>
        public bool TryReadCount8(int max, int minimumBytesPerItem, out int count)
        {
            count = 0;

            if (!TryReadByte(out var raw) || raw > max || (long)raw * minimumBytesPerItem > Remaining)
            {
                return false;
            }

            count = raw;
            return true;
        }

        /// <summary>
        /// Reads a two-byte count, with the same checks as <see cref="TryReadCount8"/>. The
        /// item check stops a hostile message from declaring thousands of items in a few
        /// bytes.
        /// </summary>
        public bool TryReadCount16(int max, int minimumBytesPerItem, out int count)
        {
            count = 0;

            if (!TryReadUShort(out var raw) || raw > max || (long)raw * minimumBytesPerItem > Remaining)
            {
                return false;
            }

            count = raw;
            return true;
        }
    }
}
