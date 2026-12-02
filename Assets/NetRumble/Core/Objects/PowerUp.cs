// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Objects/PowerUp.cs at ff49202 (MIT).
// Ported from Godot NetRumble power_up.tscn.
#nullable enable

using System;
using System.Numerics;
using NetRumble.Core.Simulation;
using NetRumble.Core.Tuning;

namespace NetRumble.Core.Objects
{
    /// <summary>
    /// A collectible pickup. Ported from <c>scripts/gameplay/objects/power_up.gd</c>.
    /// </summary>
    /// <remarks>
    /// Its mass is negligible and it only masks the ships layer, so a ship that touches it
    /// collects the pickup without being deflected. Bodies are pooled and generic: which of
    /// the thirty-two pickups a body represents is decided when it spawns.
    /// </remarks>
    public sealed class PowerUp : GameObject
    {
        /// <summary>
        /// Power-ups are simulated bodies purely so the solver can report the ship contact.
        /// </summary>
        private const float ContactMass = 0.001f;

        /// <summary>Elapsed time driving <see cref="PulseScale"/>.</summary>
        private float _pulseElapsed;

        internal PowerUp()
        {
            ObjectType = GameObjectType.PowerUp;
            SetCollisionFilter(CollisionLayer.Pickups, CollisionLayer.Ships);
            Definition = ApplyDefinition(PowerUpType);
        }

        public PowerUpType PowerUpType { get; private set; } = PowerUpType.DoubleLaser;

        public PowerUpDefinition Definition { get; private set; }

        /// <summary>
        /// Renderer hook replacing the Godot <c>pulse</c> animation, which oscillated the
        /// sprite's scale between <c>1 - amplitude</c> and <c>1 + amplitude</c>.
        /// </summary>
        /// <remarks>
        /// A sine wave passes through the same five keyframes the Godot animation used (base,
        /// +amplitude, base, -amplitude, base at the quarter points of the period).
        /// </remarks>
        public float PulseScale
        {
            get
            {
                if (Definition.PulseRate <= 0.0f)
                {
                    return 1.0f;
                }

                return 1.0f + (Definition.PulseAmplitude * MathF.Sin(_pulseElapsed / Definition.PulseRate));
            }
        }

        /// <summary>Construction with an id from the world's allocator, or from the host.</summary>
        internal void Setup(int id, PowerUpType type)
        {
            UniqueId = id;
            Definition = ApplyDefinition(type);
        }

        /// <summary>Retypes a pooled body at spawn time.</summary>
        internal void AssignType(PowerUpType type) => Definition = ApplyDefinition(type);

        internal override void Start()
        {
            Health = 1.0f;
            Velocity = Vector2.Zero;
            _pulseElapsed = 0.0f;
        }

        internal override void Tick(float delta)
        {
            Rotation += Definition.RotationSpeed * delta;
            _pulseElapsed += delta;
            base.Tick(delta);
        }

        internal override void OnContact(GameObject other)
        {
            if (World is null)
            {
                return;
            }

            if (other is Ship ship && World.IsAuthority)
            {
                World.CollectPowerUp(this, ship);
            }
        }

        private PowerUpDefinition ApplyDefinition(PowerUpType type)
        {
            PowerUpType = type;
            var definition = PickupLibrary.Get(type);
            Mass = ContactMass;
            Radius = definition.Radius;
            return definition;
        }
    }
}
