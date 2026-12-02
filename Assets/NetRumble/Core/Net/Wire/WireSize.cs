#nullable enable

namespace NetRumble.Core.Net.Wire
{
    /// <summary>The size of each field type on the wire, in bytes.</summary>
    internal static class WireSize
    {
        public const int Byte = 1;
        public const int Bool = 1;
        public const int UShort = 2;
        public const int Int = 4;
        public const int ULong = 8;
        public const int Float = 4;
        public const int Vector2 = 8;

        /// <summary>The length byte in front of every string.</summary>
        public const int StringLength = 1;
    }
}
