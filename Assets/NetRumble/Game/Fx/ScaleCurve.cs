// Ported from Godot NetRumble ship_destruction.tscn.
#nullable enable

using System;

namespace NetRumble.Game.Fx
{
    /// <summary>
    /// A size multiplier over a particle's life, like a Godot <c>Curve</c> in a
    /// <c>scale_amount_curve</c>.
    /// </summary>
    /// <remarks>
    /// Godot draws a curve point with zero tangents as a cubic Bezier whose inner control
    /// points sit on the end points. That curve is the smoothstep
    /// <c>a + (b - a) * (3s^2 - 2s^3)</c>, so this evaluates the smoothstep directly.
    /// </remarks>
    public sealed class ScaleCurve
    {
        /// <summary>The shockwave ring: full size, then a fast shrink to nothing.</summary>
        public static readonly ScaleCurve Shockwave = new ScaleCurve(
            new[] { 0.0f, 0.35f, 1.0f },
            new[] { 1.0f, 0.55f, 0.0f });

        private readonly float[] _times;
        private readonly float[] _values;

        /// <param name="times">Point positions from 0 to 1, in order.</param>
        /// <param name="values">One value for each point.</param>
        public ScaleCurve(float[] times, float[] values)
        {
            if (times is null || values is null || times.Length == 0 || times.Length != values.Length)
            {
                throw new ArgumentException("A curve needs one value for each point, and at least one point.");
            }

            _times = (float[])times.Clone();
            _values = (float[])values.Clone();
        }

        /// <summary>The multiplier at <paramref name="t"/>, from 0 at birth to 1 at death.</summary>
        public float Evaluate(float t)
        {
            if (t <= _times[0])
            {
                return _values[0];
            }

            for (var i = 1; i < _times.Length; i++)
            {
                if (t <= _times[i])
                {
                    var span = _times[i] - _times[i - 1];
                    var s = span > 0.0f ? (t - _times[i - 1]) / span : 1.0f;
                    return _values[i - 1] + ((_values[i] - _values[i - 1]) * s * s * (3.0f - (2.0f * s)));
                }
            }

            return _values[_values.Length - 1];
        }
    }
}
