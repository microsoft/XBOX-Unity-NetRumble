// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Types/RgbaColor.cs at ff49202 (MIT).
#nullable enable

using System;

namespace NetRumble.Core
{
    /// <summary>
    /// A straight (non-premultiplied) 8-bit-per-channel colour.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The game core references no engine, so it cannot use an engine colour type. The
    /// Unity layer converts at the render boundary.
    /// </para>
    /// <para>
    /// Bytes rather than floats: every colour in the source palette originated as an
    /// 8-bit CSS colour that Godot stored as <c>component / 255</c>, so bytes round-trip
    /// the original values exactly.
    /// </para>
    /// </remarks>
    public readonly struct RgbaColor : IEquatable<RgbaColor>
    {
        public static readonly RgbaColor White = new RgbaColor(255, 255, 255);

        public RgbaColor(byte r, byte g, byte b, byte a = 255)
        {
            R = r;
            G = g;
            B = b;
            A = a;
        }

        public byte R { get; }

        public byte G { get; }

        public byte B { get; }

        public byte A { get; }

        /// <summary>
        /// Builds a colour from Godot's 0..1 float components.
        /// </summary>
        /// <remarks>
        /// The weapon and pickup tables were authored in GDScript, where every tint is a
        /// <c>Color(r, g, b)</c> literal. Converting here keeps those table rows readable.
        /// </remarks>
        public static RgbaColor FromFloat(float r, float g, float b, float a = 1.0f) => new RgbaColor(
            ToByte(r),
            ToByte(g),
            ToByte(b),
            ToByte(a));

        public static bool operator ==(RgbaColor left, RgbaColor right) => left.Equals(right);

        public static bool operator !=(RgbaColor left, RgbaColor right) => !left.Equals(right);

        public bool Equals(RgbaColor other) => R == other.R && G == other.G && B == other.B && A == other.A;

        public override bool Equals(object? obj) => obj is RgbaColor other && Equals(other);

        public override int GetHashCode() => R | (G << 8) | (B << 16) | (A << 24);

        public override string ToString() => $"RgbaColor({R}, {G}, {B}, {A})";

        /// <summary>
        /// Rounds half away from zero, as Godot's <c>Color.to_rgba32</c> does.
        /// </summary>
        private static byte ToByte(float component)
            => (byte)Math.Clamp((int)MathF.Round(component * 255.0f, MidpointRounding.AwayFromZero), 0, 255);
    }
}
