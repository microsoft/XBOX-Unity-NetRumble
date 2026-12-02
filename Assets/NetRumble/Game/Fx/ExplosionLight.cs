// The light of an explosion: a fast rise to its peak, a long fall, and a slow growth of its reach.
// Ported from Godot NetRumble explosion_light.gd.
#nullable enable

using System;

namespace NetRumble.Game.Fx
{
    /// <summary>
    /// The light of an explosion: a fast rise to its peak, a long fall, and a slow growth of its reach. Godot hangs one
    /// on the ship destruction and one on the pickup burst.
    /// </summary>
    /// <remarks>
    /// The fall is squared, so the light stays bright for the first part of the fall and then goes quickly. A linear
    /// fall looks like a lamp that someone switches off.
    /// </remarks>
    public sealed class ExplosionLight
    {
        /// <summary>The shortest rise and fall, so that a curve never divides by zero.</summary>
        private const float ShortestSpan = 0.0001f;

        /// <summary>The brightness at the end of the rise.</summary>
        public float PeakEnergy { get; init; }

        /// <summary>The seconds of the rise.</summary>
        public float Attack { get; init; }

        /// <summary>The seconds of the fall.</summary>
        public float Decay { get; init; }

        /// <summary>The reach at the start, in world units. It grows from there.</summary>
        public float Radius { get; init; }

        /// <summary>How much the reach grows over the whole life, as a share of <see cref="Radius"/>.</summary>
        public float Expansion { get; init; }

        /// <summary>The seconds from the start to the end of the fall.</summary>
        public float Lifetime => Attack + Decay;

        /// <summary>The brightness <paramref name="elapsed"/> seconds after the start.</summary>
        public float EnergyAt(float elapsed)
        {
            if (elapsed < Attack)
            {
                return PeakEnergy * (elapsed / Math.Max(Attack, ShortestSpan));
            }

            var fall = Math.Clamp((elapsed - Attack) / Math.Max(Decay, ShortestSpan), 0.0f, 1.0f);
            return PeakEnergy * (1.0f - fall) * (1.0f - fall);
        }

        /// <summary>The reach <paramref name="elapsed"/> seconds after the start, in world units.</summary>
        public float RadiusAt(float elapsed)
            => Radius * (1.0f + (Expansion * Math.Clamp(elapsed / Math.Max(Lifetime, ShortestSpan), 0.0f, 1.0f)));
    }
}
