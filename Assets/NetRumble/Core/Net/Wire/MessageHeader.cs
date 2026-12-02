#nullable enable

using System;
using System.Buffers.Binary;

namespace NetRumble.Core.Net.Wire
{
    /// <summary>
    /// The fixed header at the start of every NetRumble message.
    /// </summary>
    /// <remarks>
    /// <para>Seven bytes, little-endian:</para>
    /// <list type="table">
    /// <item><term>0-1</term><description>The magic bytes <c>N</c> and <c>R</c>.</description></item>
    /// <item><term>2-3</term><description>The protocol version,
    /// <see cref="NetProtocol.WireVersion"/>.</description></item>
    /// <item><term>4</term><description>The message type, <see cref="MessageType"/>.</description></item>
    /// <item><term>5-6</term><description>The payload length in bytes.</description></item>
    /// </list>
    /// <para>
    /// The layout is frozen: every protocol version writes and reads it the same way, so a
    /// peer can always tell another version apart from noise.
    /// </para>
    /// </remarks>
    internal static class MessageHeader
    {
        public const int Size = 7;

        private const byte Magic0 = (byte)'N';
        private const byte Magic1 = (byte)'R';
        private const int VersionOffset = 2;
        private const int TypeOffset = 4;
        private const int LengthOffset = 5;

        /// <summary>Writes the header of a new message, with a payload length of zero.</summary>
        public static void Write(Span<byte> destination, MessageType type)
        {
            destination[0] = Magic0;
            destination[1] = Magic1;
            BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(VersionOffset), NetProtocol.WireVersion);
            destination[TypeOffset] = (byte)type;
            BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(LengthOffset), 0);
        }

        /// <summary>Stores the payload length once the payload is written.</summary>
        public static void WritePayloadLength(Span<byte> message, int payloadLength)
            => BinaryPrimitives.WriteUInt16LittleEndian(message.Slice(LengthOffset), (ushort)payloadLength);

        /// <summary>
        /// Reads the header and splits off the payload. Fails when the message is shorter
        /// than the header, has the wrong magic bytes, or holds a different number of
        /// payload bytes than the header states.
        /// </summary>
        public static bool TryRead(
            ReadOnlySpan<byte> message,
            out ushort version,
            out byte rawType,
            out ReadOnlySpan<byte> payload,
            out MessageDropReason failure)
        {
            version = 0;
            rawType = 0;
            payload = default;

            if (message.Length < Size)
            {
                failure = MessageDropReason.TooShort;
                return false;
            }

            if (message[0] != Magic0 || message[1] != Magic1)
            {
                failure = MessageDropReason.NotNetRumble;
                return false;
            }

            var payloadLength = BinaryPrimitives.ReadUInt16LittleEndian(message.Slice(LengthOffset));

            if (payloadLength != message.Length - Size)
            {
                failure = MessageDropReason.LengthMismatch;
                return false;
            }

            version = BinaryPrimitives.ReadUInt16LittleEndian(message.Slice(VersionOffset));
            rawType = message[TypeOffset];
            payload = message.Slice(Size);
            failure = default;
            return true;
        }
    }
}
