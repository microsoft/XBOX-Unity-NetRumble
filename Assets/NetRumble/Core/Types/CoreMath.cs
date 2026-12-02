#nullable enable

using System;

namespace NetRumble.Core
{
    /// <summary>
    /// The few math helpers that .NET Standard 2.1 lacks.
    /// </summary>
    internal static class CoreMath
    {
        /// <summary>A full turn in radians. Stands in for <c>MathF.Tau</c>.</summary>
        internal const float Tau = 2f * MathF.PI;

        /// <summary>
        /// Linear interpolation with Godot's <c>lerpf</c> formula. Stands in for
        /// <c>float.Lerp</c>.
        /// </summary>
        internal static float Lerp(float from, float to, float weight) => from + ((to - from) * weight);
    }
}
