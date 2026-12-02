// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Game/Fx/ParticleSystem.cs at ff49202 (MIT).
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Game.Content;
using NetRumble.Game.Rendering;
using UnityEngine;
using CoreVector2 = System.Numerics.Vector2;
using Random = System.Random;

namespace NetRumble.Game.Fx
{
    /// <summary>
    /// A fixed pool of CPU particles that reproduces Godot's <c>CPUParticles2D</c>. MonoGame
    /// named it <c>ParticleSystem</c>; Unity has a type of that name.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The step order is Godot's</b> (<c>cpu_particles_2d.cpp</c>): age the particle, lose
    /// <c>damping * delta</c> of speed and stop at zero, then move. Damping is a linear loss
    /// of speed, not a drag factor. Every shipped emitter sets gravity to zero.
    /// </para>
    /// <para>
    /// <b>Pool size.</b> MonoGame held 2048 particles for its 68-particle explosion. Godot's
    /// ship destruction has 324 particles, and the rocket smoke adds one particle for each
    /// rocket at each step, so this pool holds 4096. The pool never grows: a burst that does
    /// not fit loses its last particles, as in MonoGame.
    /// </para>
    /// <para>
    /// <b>Drawing.</b> One quad mesh draws each pair of layer and texture, at the sorting
    /// order of the layer. The particles live in the space of the game core (y down), so the
    /// draw flips them into Unity's space.
    /// </para>
    /// </remarks>
    public sealed class CpuParticles : IDisposable
    {
        private const int Capacity = 4096;

        private readonly Particle[] _particles = new Particle[Capacity];

        /// <summary>A stack of the free slots, so that taking or giving back a slot costs nothing.</summary>
        private readonly int[] _freeSlots = new int[Capacity];

        private readonly Dictionary<ParticleEmitterDefinition, int> _batchOfEmitter =
            new Dictionary<ParticleEmitterDefinition, int>();
        private readonly List<QuadMesh> _batches = new List<QuadMesh>();
        private readonly List<Vector2> _batchHalfSizes = new List<Vector2>();
        private readonly Random _random;

        private int _freeCount;

        /// <summary>One past the highest slot in use, so the loops skip the empty tail of the pool.</summary>
        private int _highWater;

        public CpuParticles(GameContent content, Transform parent, Random random)
        {
            _random = random ?? throw new ArgumentNullException(nameof(random));
            ResetFreeSlots();

            var batchKeys = new List<(ParticleLayer Layer, string TextureKey)>();
            var emitters = EffectLibrary.AllEmitters;

            for (var i = 0; i < emitters.Count; i++)
            {
                var emitter = emitters[i];
                var key = (emitter.Layer, emitter.TextureKey);
                var batch = batchKeys.IndexOf(key);

                if (batch < 0)
                {
                    batch = batchKeys.Count;
                    batchKeys.Add(key);

                    var sprite = content.GetSprite(emitter.TextureKey);
                    var blend = emitter.Layer == ParticleLayer.Glow ? QuadBlend.Additive : QuadBlend.Normal;
                    _batches.Add(new QuadMesh(
                        $"Particles {emitter.Layer} {emitter.TextureKey}",
                        parent,
                        new QuadLayer(content.QuadMaterial(sprite.texture, blend), SortingOrderOf(emitter.Layer)),
                        Capacity));
                    _batchHalfSizes.Add(sprite.rect.size * 0.5f);
                }

                _batchOfEmitter.Add(emitter, batch);
            }
        }

        /// <summary>Live particles, for a debug readout.</summary>
        public int ActiveCount => Capacity - _freeCount;

        /// <summary>Releases every emitter of a burst at once.</summary>
        /// <param name="tint">
        /// The local-player colour for bursts that use it. White leaves authored colours unchanged.
        /// </param>
        public void Spawn(ParticleBurstDefinition burst, CoreVector2 position, Color tint)
        {
            var effectiveTint = burst.UsesLocalPlayerTint ? tint : Color.white;
            var origin = new EmitterOrigin(position, 0.0f, effectiveTint);

            for (var i = 0; i < burst.Emitters.Count; i++)
            {
                var emitter = burst.Emitters[i];
                Emit(emitter, emitter.Amount, origin);
            }
        }

        /// <summary>
        /// Emits one untinted particle of <paramref name="emitter"/>, as a Godot emitter whose
        /// node is turned by <paramref name="rotation"/> (core radians) emits it.
        /// </summary>
        public void EmitOne(ParticleEmitterDefinition emitter, CoreVector2 position, float rotation)
            => Emit(emitter, 1, new EmitterOrigin(position, rotation, Color.white));

        /// <summary>Drops every live particle, as Godot's <c>ParticleManager.clear_all</c> does.</summary>
        public void Clear()
        {
            Array.Clear(_particles, 0, _highWater);
            _highWater = 0;
            ResetFreeSlots();
        }

        /// <summary>Ages and moves every particle, in Godot's order.</summary>
        public void Update(float delta)
        {
            var newHighWater = 0;

            for (var i = 0; i < _highWater; i++)
            {
                ref var particle = ref _particles[i];

                if (!particle.Alive)
                {
                    continue;
                }

                particle.Age += delta;

                if (particle.Age >= particle.Lifetime)
                {
                    particle = default;
                    _freeSlots[_freeCount++] = i;
                    continue;
                }

                if (particle.Damping > 0.0f)
                {
                    var speed = particle.Velocity.Length() - (particle.Damping * delta);

                    // Godot stops the particle rather than letting damping turn it around.
                    particle.Velocity = speed <= 0.0f
                        ? CoreVector2.Zero
                        : CoreVector2.Normalize(particle.Velocity) * speed;
                }

                particle.Position += particle.Velocity * delta;
                newHighWater = i + 1;
            }

            _highWater = newHighWater;
        }

        /// <summary>Writes the live particles into their meshes.</summary>
        public void Draw()
        {
            for (var i = 0; i < _batches.Count; i++)
            {
                _batches[i].Clear();
            }

            for (var i = 0; i < _highWater; i++)
            {
                ref var particle = ref _particles[i];

                if (!particle.Alive)
                {
                    continue;
                }

                var t = particle.Age / particle.Lifetime;
                var scale = particle.Scale * (particle.Curve?.Evaluate(t) ?? 1.0f);

                // Core rotation runs clockwise, so Unity's angle is its negative.
                var angle = -particle.AngularVelocity * particle.Age * Mathf.Deg2Rad;
                Color32 color = particle.Color * particle.Ramp.Evaluate(t);

                _batches[particle.Batch].Add(
                    new Vector2(particle.Position.X, -particle.Position.Y),
                    _batchHalfSizes[particle.Batch] * scale,
                    new Vector2(MathF.Cos(angle), MathF.Sin(angle)),
                    color);
            }

            for (var i = 0; i < _batches.Count; i++)
            {
                _batches[i].Upload();
            }
        }

        public void Dispose()
        {
            foreach (var batch in _batches)
            {
                batch.Dispose();
            }

            _batches.Clear();
        }

        private static int SortingOrderOf(ParticleLayer layer) => layer switch
        {
            ParticleLayer.Trail => DrawOrder.RocketTrails,
            ParticleLayer.Glow => DrawOrder.Glow,
            ParticleLayer.Debris => DrawOrder.Debris,
            _ => DrawOrder.Smoke,
        };

        private static CoreVector2 Rotate(CoreVector2 value, float radians)
        {
            var cos = MathF.Cos(radians);
            var sin = MathF.Sin(radians);
            return new CoreVector2((value.X * cos) - (value.Y * sin), (value.X * sin) + (value.Y * cos));
        }

        private static float Lerp(float from, float to, float t) => from + ((to - from) * t);

        /// <summary>Emits <paramref name="count"/> particles of one emitter from <paramref name="origin"/>.</summary>
        private void Emit(ParticleEmitterDefinition emitter, int count, EmitterOrigin origin)
        {
            if (!_batchOfEmitter.TryGetValue(emitter, out var batch))
            {
                throw new ArgumentException($"The emitter is not in {nameof(EffectLibrary)}.", nameof(emitter));
            }

            // Godot turns the direction by the node's transform when local_coords is off.
            var direction = Rotate(emitter.Direction, origin.Rotation);
            var baseAngle = MathF.Atan2(direction.Y, direction.X);
            var spread = emitter.SpreadDegrees * Mathf.Deg2Rad;
            var tintedColor = emitter.Color * origin.Tint;

            for (var i = 0; i < count; i++)
            {
                if (_freeCount == 0)
                {
                    return;
                }

                var slot = _freeSlots[--_freeCount];

                // Godot: angle = atan2(direction) + deg_to_rad(randf_range(-1, 1) * spread).
                var angle = baseAngle + (NextSigned() * spread);
                var speed = Lerp(emitter.VelocityMin, emitter.VelocityMax, NextUnit());
                var start = origin.Position;

                if (emitter.EmissionRadius > 0.0f)
                {
                    // Godot's sphere shape in 2D: a random angle and a random distance.
                    var emissionAngle = NextUnit() * MathF.PI * 2.0f;
                    var distance = emitter.EmissionRadius * NextUnit();
                    start += new CoreVector2(MathF.Cos(emissionAngle), MathF.Sin(emissionAngle)) * distance;
                }

                _particles[slot] = new Particle
                {
                    Alive = true,
                    Batch = batch,
                    Position = start,
                    Velocity = new CoreVector2(MathF.Cos(angle), MathF.Sin(angle)) * speed,
                    Damping = Lerp(emitter.DampingMin, emitter.DampingMax, NextUnit()),
                    Age = 0.0f,
                    Lifetime = emitter.Lifetime,
                    Scale = Lerp(emitter.ScaleMin, emitter.ScaleMax, NextUnit()),
                    AngularVelocity = Lerp(emitter.AngularVelocityMin, emitter.AngularVelocityMax, NextUnit()),
                    Color = tintedColor,
                    Ramp = emitter.ColorRamp,
                    Curve = emitter.ScaleCurve,
                };

                if (slot >= _highWater)
                {
                    _highWater = slot + 1;
                }
            }
        }

        private void ResetFreeSlots()
        {
            // The lowest slot comes off the stack first, so a quiet pool stays packed low.
            for (var i = 0; i < Capacity; i++)
            {
                _freeSlots[i] = Capacity - 1 - i;
            }

            _freeCount = Capacity;
        }

        private float NextUnit() => (float)_random.NextDouble();

        private float NextSigned() => ((float)_random.NextDouble() * 2.0f) - 1.0f;

        /// <summary>Where an emitter node stands: its position, its turn (core radians) and its tint.</summary>
        private readonly struct EmitterOrigin
        {
            public EmitterOrigin(CoreVector2 position, float rotation, Color tint)
            {
                Position = position;
                Rotation = rotation;
                Tint = tint;
            }

            public CoreVector2 Position { get; }

            public float Rotation { get; }

            public Color Tint { get; }
        }

        private struct Particle
        {
            public bool Alive;
            public int Batch;
            public CoreVector2 Position;
            public CoreVector2 Velocity;
            public float Damping;
            public float Age;
            public float Lifetime;
            public float Scale;

            /// <summary>Degrees per second, clockwise in core space.</summary>
            public float AngularVelocity;

            /// <summary>The emitter colour times the event tint.</summary>
            public Color Color;

            public ColorRamp Ramp;
            public ScaleCurve? Curve;
        }
    }
}
