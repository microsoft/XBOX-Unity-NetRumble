// Ported from Godot NetRumble laser_impact.tscn and ship_destruction.tscn.
#nullable enable

using System;
using UnityEngine;

namespace NetRumble.Game.Fx
{
    /// <summary>
    /// A colour gradient over a particle's life, like a Godot <c>Gradient</c> in a
    /// <c>color_ramp</c>: straight colours, linear between the stops.
    /// </summary>
    public sealed class ColorRamp
    {
        /// <summary>
        /// White, fading from alpha 1 to alpha 0. Every effect scene but two emitters of
        /// <c>ship_destruction.tscn</c> uses it.
        /// </summary>
        public static readonly ColorRamp FadeOut = new ColorRamp(
            new[] { 0.0f, 1.0f },
            new[] { new Color(1.0f, 1.0f, 1.0f, 1.0f), new Color(1.0f, 1.0f, 1.0f, 0.0f) });

        /// <summary>The hot core of the ship destruction: white, through orange, to dark red.</summary>
        public static readonly ColorRamp Fireball = new ColorRamp(
            new[] { 0.0f, 0.25f, 0.6f, 1.0f },
            new[]
            {
                new Color(1.0f, 1.0f, 0.9f, 1.0f),
                new Color(1.0f, 0.85f, 0.35f, 1.0f),
                new Color(1.0f, 0.35f, 0.1f, 0.85f),
                new Color(0.4f, 0.1f, 0.05f, 0.0f),
            });

        private readonly float[] _offsets;
        private readonly Color[] _colors;

        /// <param name="offsets">Stop positions from 0 to 1, in order.</param>
        /// <param name="colors">One colour for each stop.</param>
        public ColorRamp(float[] offsets, Color[] colors)
        {
            if (offsets is null || colors is null || offsets.Length == 0 || offsets.Length != colors.Length)
            {
                throw new ArgumentException("A ramp needs one colour for each stop, and at least one stop.");
            }

            _offsets = (float[])offsets.Clone();
            _colors = (Color[])colors.Clone();
        }

        /// <summary>The colour at <paramref name="t"/>, from 0 at birth to 1 at death.</summary>
        public Color Evaluate(float t)
        {
            if (t <= _offsets[0])
            {
                return _colors[0];
            }

            for (var i = 1; i < _offsets.Length; i++)
            {
                if (t <= _offsets[i])
                {
                    var span = _offsets[i] - _offsets[i - 1];
                    var local = span > 0.0f ? (t - _offsets[i - 1]) / span : 1.0f;
                    return Color.LerpUnclamped(_colors[i - 1], _colors[i], local);
                }
            }

            return _colors[_colors.Length - 1];
        }
    }
}
