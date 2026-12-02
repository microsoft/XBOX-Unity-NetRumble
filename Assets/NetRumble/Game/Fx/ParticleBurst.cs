// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Game/Fx/ParticleBurst.cs at ff49202 (MIT).
#nullable enable

using System;
using System.Collections.Generic;
using UnityEngine;
using CoreVector2 = System.Numerics.Vector2;

namespace NetRumble.Game.Fx
{
    /// <summary>Where a particle draws, and how it blends.</summary>
    public enum ParticleLayer
    {
        /// <summary>Normal blend, behind the rockets: the rocket smoke.</summary>
        Trail,

        /// <summary>
        /// Additive blend: an emitter whose Godot node has a <c>CanvasItemMaterial</c> with
        /// <c>blend_mode = 1</c>.
        /// </summary>
        Glow,

        /// <summary>Normal blend, under <see cref="Smoke"/>.</summary>
        Debris,

        /// <summary>Normal blend, above the other effects.</summary>
        Smoke,
    }

    /// <summary>
    /// The settings of one Godot <c>CPUParticles2D</c> node. The names follow Godot's
    /// property names, so a value can be checked against its <c>.tscn</c> file by eye.
    /// </summary>
    /// <remarks>
    /// Directions, positions and velocities are in the space of the game core: y points
    /// down, as in Godot. Every shipped emitter sets gravity to zero, so there is no gravity.
    /// </remarks>
    public sealed class ParticleEmitterDefinition
    {
        /// <summary>The <see cref="Content.GameContent"/> texture key.</summary>
        public string TextureKey { get; init; } = "Particle_Default";

        public ParticleLayer Layer { get; init; } = ParticleLayer.Glow;

        /// <summary>Godot <c>amount</c>: the particles of one burst.</summary>
        public int Amount { get; init; } = 1;

        /// <summary>Godot <c>lifetime</c>, in seconds.</summary>
        public float Lifetime { get; init; } = 1.0f;

        /// <summary>Godot <c>direction</c>: the centre of the emission cone.</summary>
        public CoreVector2 Direction { get; init; } = new CoreVector2(1.0f, 0.0f);

        /// <summary>Godot <c>spread</c>: the half angle of the cone, in degrees. 180 is a full circle.</summary>
        public float SpreadDegrees { get; init; } = 180.0f;

        /// <summary>
        /// Godot <c>emission_sphere_radius</c> with <c>emission_shape = 1</c>: particles start
        /// at a random angle and a random distance up to this radius. Zero emits from a point.
        /// </summary>
        public float EmissionRadius { get; init; }

        /// <summary>Godot <c>initial_velocity_min</c>.</summary>
        public float VelocityMin { get; init; }

        /// <summary>Godot <c>initial_velocity_max</c>.</summary>
        public float VelocityMax { get; init; }

        /// <summary>
        /// Godot <c>damping_min</c>: a linear loss of speed, in units per second squared,
        /// not a drag factor.
        /// </summary>
        public float DampingMin { get; init; }

        /// <summary>Godot <c>damping_max</c>.</summary>
        public float DampingMax { get; init; }

        /// <summary>Godot <c>angular_velocity_min</c>, in degrees per second.</summary>
        public float AngularVelocityMin { get; init; }

        /// <summary>Godot <c>angular_velocity_max</c>, in degrees per second.</summary>
        public float AngularVelocityMax { get; init; }

        /// <summary>Godot <c>scale_amount_min</c>.</summary>
        public float ScaleMin { get; init; } = 1.0f;

        /// <summary>Godot <c>scale_amount_max</c>.</summary>
        public float ScaleMax { get; init; } = 1.0f;

        /// <summary>Godot <c>scale_amount_curve</c>, or null for a constant size.</summary>
        public ScaleCurve? ScaleCurve { get; init; }

        /// <summary>Godot <c>color</c>, as a straight colour.</summary>
        public Color Color { get; init; } = Color.white;

        /// <summary>Godot <c>color_ramp</c>.</summary>
        public ColorRamp ColorRamp { get; init; } = ColorRamp.FadeOut;
    }

    /// <summary>
    /// A whole one-shot effect scene: the root emitter and its child emitters, released at
    /// once (<c>one_shot = true</c>, <c>explosiveness = 1.0</c>).
    /// </summary>
    /// <remarks>
    /// The children stay in one burst, because Godot's <c>modulate</c> on the effect node
    /// reaches every child.
    /// </remarks>
    public sealed class ParticleBurstDefinition
    {
        private readonly ParticleEmitterDefinition[] _emitters;

        public ParticleBurstDefinition(string name, params ParticleEmitterDefinition[] emitters)
        {
            if (emitters is null || emitters.Length == 0)
            {
                throw new ArgumentException("A burst needs at least one emitter.", nameof(emitters));
            }

            Name = name;
            _emitters = (ParticleEmitterDefinition[])emitters.Clone();
        }

        public string Name { get; }

        internal bool UsesLocalPlayerTint { get; init; } = true;

        /// <summary>The emitters. Read them with an index, so that a loop allocates nothing.</summary>
        public IReadOnlyList<ParticleEmitterDefinition> Emitters => _emitters;
    }
}
