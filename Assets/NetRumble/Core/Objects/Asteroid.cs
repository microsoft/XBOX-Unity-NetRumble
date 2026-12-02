// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Objects/Asteroid.cs at ff49202 (MIT).
#nullable enable

using System;
using System.Numerics;
using NetRumble.Core.Simulation;
using NetRumble.Core.Tuning;

namespace NetRumble.Core.Objects
{
    /// <summary>
    /// A drifting obstacle that bounces off ships, other asteroids and the barrier, takes
    /// weapon damage and breaks apart. Ported from
    /// <c>scripts/gameplay/objects/asteroid.gd</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Rocks run through five size tiers and split into fragments of the tier below until
    /// <see cref="AsteroidSize.Tiny"/>, which is destroyed outright. The split itself is
    /// <see cref="World"/>'s job: this class only drives health to zero.
    /// </para>
    /// <para>
    /// The collision world has no per-body linear damping, so the velocity decay that came
    /// from the Godot body's <c>linear_damp</c> is applied explicitly in <see cref="Tick"/>.
    /// </para>
    /// <para>
    /// The world pools asteroid bodies, so each setup method resets all state that one life
    /// leaves behind. A reused body gets a new <see cref="GameObject.UniqueId"/>.
    /// </para>
    /// </remarks>
    public sealed class Asteroid : GameObject
    {
        internal Asteroid()
        {
            ObjectType = GameObjectType.Asteroid;
            SetCollisionFilter(
                CollisionLayer.Asteroids,
                CollisionLayer.Ships | CollisionLayer.Asteroids | CollisionLayer.Walls);
        }

        public AsteroidTuning Tuning { get; } = TuningLibrary.Asteroid;

        public AsteroidSize AsteroidSize { get; private set; } = AsteroidSize.Small;

        /// <summary>Which of <see cref="AsteroidTuning.Textures"/> this instance uses.</summary>
        public int Variation { get; private set; }

        /// <summary>
        /// Unique id of the last object to damage this rock. <see cref="World"/> reads it when
        /// the rock breaks apart, to work out whose shot did it.
        /// </summary>
        internal int LastDamagedById { get; private set; }

        /// <summary>
        /// Authority-side construction: rolls a random spin, a random initial velocity and a
        /// random texture variation from the world's random source.
        /// </summary>
        internal void Setup(int id, AsteroidSize size, Random random)
        {
            BeginLife(id, size);
            Rotation = RandRange(random, 0.0f, CoreMath.Tau);
            var initialVelocity = RandRange(random, Tuning.VelocityInitialMin, Tuning.VelocityInitialMax);
            Velocity = RandomDirection(random) * initialVelocity;
            Variation = random.Next(0, 3);
        }

        internal void SetupNetworked(int id, AsteroidSize size, int texVariation)
        {
            BeginLife(id, size);
            Variation = texVariation;
        }

        /// <summary>
        /// Construction for a fragment thrown off by a split. The id, tier and texture are
        /// decided by <see cref="World"/> so the same values can be replayed on every client.
        /// </summary>
        internal void SetupFragment(int id, AsteroidSize size, int texVariation, float rotation)
        {
            BeginLife(id, size);
            Variation = texVariation;
            Rotation = rotation;
        }

        /// <summary>
        /// The tier this asteroid breaks into, or <c>null</c> when it is the terminal tier.
        /// </summary>
        internal AsteroidSize? SplitSize() => AsteroidTuning.SplitSizeFor(AsteroidSize);

        /// <summary>
        /// Weapon damage.
        /// </summary>
        /// <remarks>
        /// Reaching zero deliberately does not act here: <see cref="World"/> polls for dead
        /// asteroids once the step's iteration has finished and performs the split then.
        /// </remarks>
        internal override void TakeDamage(GameObject? source, float damage)
        {
            if (!IsActive || damage <= 0.0f || source is null || Health <= 0.0f)
            {
                return;
            }

            LastDamagedById = source.UniqueId;
            Health = MathF.Max(Health - damage, 0.0f);
        }

        /// <summary>
        /// Spin is coupled to speed, so it stays script-driven; linear decay reproduces what
        /// was the Godot body's <c>linear_damp</c>.
        /// </summary>
        internal override void Tick(float delta)
        {
            var velocityMassRatio = Velocity.LengthSquared() / Mass;
            Rotation += velocityMassRatio * Tuning.VelocityMassRatioToRotationScalar * delta;

            // Godot applied `v *= 1 - damp * step` once per physics step, outside the script.
            Velocity *= 1.0f - (Tuning.VelocityDecayRate * delta);

            base.Tick(delta);
        }

        internal override void OnContact(GameObject other)
        {
            switch (other)
            {
                case Asteroid asteroid:
                    OnContactAsteroid(asteroid);
                    break;
                case Ship ship:
                    OnContactShip(ship);
                    break;
            }
        }

        /// <summary>Reimplements Godot's <c>randf_range(min, max)</c>.</summary>
        private static float RandRange(Random random, float min, float max)
            => min + ((max - min) * (float)random.NextDouble());

        private static Vector2 RandomDirection(Random random)
        {
            var angle = RandRange(random, 0.0f, CoreMath.Tau);
            return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        }

        private void BeginLife(int id, AsteroidSize size)
        {
            UniqueId = id;
            LastDamagedById = 0;
            Velocity = Vector2.Zero;
            Rotation = 0.0f;
            AsteroidSize = size;
            Radius = Tuning.RadiusFor(size);
            Health = Radius * Tuning.RadiusHealthRatio;
            Mass = Radius * Tuning.RadiusMassRatio;
        }

        private void OnContactAsteroid(Asteroid other)
        {
            // Only one side of the pair reports the event, otherwise it would fire twice per
            // contact - once from each body's OnContact call.
            if (World is not null && UniqueId < other.UniqueId)
            {
                World.EmitGameplayEvent(GameplayEventType.AsteroidImpact, Position);
            }
        }

        /// <summary>
        /// Ramming damage uses the velocities sampled before the physics step, because the
        /// solver has already exchanged momentum by the time the contact is reported.
        /// </summary>
        private void OnContactShip(Ship ship)
        {
            var toShip = Position - ship.Position;
            var distanceSquared = toShip.LengthSquared();

            if (distanceSquared > 0.0f)
            {
                toShip *= 1.0f / MathF.Sqrt(distanceSquared);
                var asteroidSpeed = Vector2.Dot(toShip, PreStepVelocity);
                var shipSpeed = Vector2.Dot(toShip, ship.PreStepVelocity);
                var rammingSpeed = shipSpeed - asteroidSpeed;
                var momentum = Mass * rammingSpeed;
                ship.TakeDamage(this, momentum * Tuning.MomentumDamageScalar);
            }

            if (World is not null)
            {
                World.EmitGameplayEvent(GameplayEventType.AsteroidImpact, Position);
            }
        }
    }
}
