// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Objects/GameObject.cs at ff49202 (MIT).
#nullable enable

using System;
using System.Numerics;
using NetRumble.Core.Simulation;

namespace NetRumble.Core.Objects
{
    /// <summary>
    /// Base class for every simulated entity, ported from
    /// <c>scripts/gameplay/objects/game_object.gd</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Coordinate convention</b>, carried over unchanged so the netcode and the tuning
    /// stay valid: y is down, rotation increases clockwise, and rotation 0 points up, so
    /// forward is <c>(sin(rot), -cos(rot))</c>.
    /// </para>
    /// <para>
    /// The Godot version was a <c>RigidBody2D</c>; here <c>CircleCollisionWorld</c> reads
    /// these values directly and owns nothing, so position and rotation are plain state.
    /// Other assemblies read the state; only the game core changes it.
    /// </para>
    /// </remarks>
    public abstract class GameObject
    {
        /// <summary>
        /// The exemptions this body asked for: each other body, with that body's exemption
        /// generation at the time. Only projectiles ask, and each one reserves its room when it
        /// is made, so other bodies keep an empty array.
        /// </summary>
        private CollisionExemption[] _exemptions = Array.Empty<CollisionExemption>();
        private int _exemptionCount;

        /// <summary>
        /// Rises each time this body drops its exemptions. A record of this body that another
        /// body still holds then stops matching, so that pair collides again.
        /// </summary>
        private int _exemptionGeneration;

        private protected GameObject()
        {
        }

        public GameObjectType ObjectType { get; protected set; } = GameObjectType.Unknown;

        /// <summary>Replication id, unique within one <see cref="Core.World"/>.</summary>
        public int UniqueId { get; internal set; }

        public float Health { get; internal set; } = 1.0f;

        public Vector2 Position { get; internal set; }

        public Vector2 Velocity { get; internal set; }

        /// <summary>Facing, in radians. Rotation 0 is up; increasing is clockwise.</summary>
        public float Rotation { get; internal set; }

        public float Mass { get; internal set; } = 1.0f;

        /// <summary>Collision radius.</summary>
        public float Radius { get; internal set; }

        public bool IsActive { get; internal set; } = true;

        /// <summary>
        /// Cleared by the match director between match phases so bodies hold still without
        /// being deactivated.
        /// </summary>
        public bool SimulationRunning { get; internal set; } = true;

        /// <summary>Unit vector this object is facing.</summary>
        public Vector2 Forward => new Vector2(MathF.Sin(Rotation), -MathF.Cos(Rotation));

        /// <summary>
        /// Velocity sampled before the current physics step.
        /// </summary>
        /// <remarks>
        /// Contact handlers need the approach speed to compute momentum damage, and by the
        /// time contacts are dispatched the solver has already applied the bounce. Written
        /// once per step by the collision world.
        /// </remarks>
        internal Vector2 PreStepVelocity { get; set; }

        internal CollisionLayer CollisionLayer { get; private set; }

        internal CollisionLayer CollisionMask { get; private set; }

        internal World? World { get; private set; }

        /// <summary>True when this body should be integrated and collided this step.</summary>
        internal bool IsSimulating => IsActive && SimulationRunning;

        internal void SetWorld(World world) => World = world;

        /// <summary>Repositions the body, optionally reorienting it.</summary>
        internal void Teleport(Vector2 to, float? newRotation = null)
        {
            Position = to;

            if (newRotation.HasValue)
            {
                Rotation = newRotation.Value;
            }
        }

        internal virtual void Start()
        {
        }

        /// <summary>
        /// Per-step gameplay update, run before the physics step.
        /// </summary>
        /// <remarks>
        /// Unlike the Godot original this does <em>not</em> sample
        /// <see cref="PreStepVelocity"/>. The collision world does that, so the sampling
        /// cannot drift out of step if an override forgets to call the base implementation.
        /// </remarks>
        internal virtual void Tick(float delta)
        {
        }

        /// <summary>
        /// Called once per contact with another simulated entity. Momentum exchange is the
        /// collision world's job; overrides only add gameplay consequences.
        /// </summary>
        internal virtual void OnContact(GameObject other)
        {
        }

        /// <summary>
        /// Called when this entity touches the barrier. Bodies that mask against walls bounce
        /// automatically, so only projectiles override this.
        /// </summary>
        internal virtual void OnWallContact()
        {
        }

        internal virtual void TakeDamage(GameObject? source, float damage)
        {
        }

        internal virtual void Die() => Deactivate();

        /// <summary>
        /// The plain recycle path, used by projectile detonation results and by the
        /// projectile subclasses, which override <see cref="Die"/> but still need it.
        /// </summary>
        protected void Deactivate()
        {
            if (World is null || !IsActive)
            {
                return;
            }

            IsActive = false;
            Health = 0.0f;
            World.DestroyGameObjectById(UniqueId);
        }

        /// <summary>Sets the collision filtering for this body type.</summary>
        private protected void SetCollisionFilter(CollisionLayer layer, CollisionLayer mask)
        {
            CollisionLayer = layer;
            CollisionMask = mask;
        }

        /// <summary>
        /// Gives this body room for <paramref name="capacity"/> exemptions, so that asking for
        /// one allocates nothing. A projectile calls it when it is made.
        /// </summary>
        private protected void ReserveCollisionExemptions(int capacity)
            => _exemptions = new CollisionExemption[capacity];

        /// <summary>
        /// Suppresses collision between this body and another, standing in for Godot's
        /// <c>add_collision_exception_with</c>.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Used for laser volleys: shots in a spread leave the muzzle overlapping each other,
        /// and without an exemption the solver depenetrates them and sprays the spread apart.
        /// A shot also exempts its owner and each body it pierces.
        /// </para>
        /// <para>
        /// Only this body records the pair, and <see cref="IsExemptFrom"/> reads the records
        /// of both bodies. Clearing either body ends the pair, as it did when both bodies kept
        /// a copy.
        /// </para>
        /// </remarks>
        internal void AddCollisionException(GameObject other)
        {
            if (ReferenceEquals(other, this) || IsExemptFrom(other))
            {
                return;
            }

            if (_exemptionCount == _exemptions.Length)
            {
                // Past the reserved room, which a projectile's bound rules out. Growing keeps
                // the collision rule unchanged if it ever happens.
                Array.Resize(ref _exemptions, Math.Max(_exemptions.Length * 2, 1));
            }

            _exemptions[_exemptionCount++] = new CollisionExemption(other, other._exemptionGeneration);
        }

        /// <summary>
        /// Drops every exemption involving this body: the ones it recorded, and, by raising
        /// its generation, every record of it that another body holds.
        /// </summary>
        /// <remarks>
        /// Must be called when a pooled body is recycled, or a stale exemption would make a
        /// fresh body silently pass through an unrelated object.
        /// </remarks>
        internal void ClearCollisionExceptions()
        {
            Array.Clear(_exemptions, 0, _exemptionCount);
            _exemptionCount = 0;
            _exemptionGeneration++;
        }

        /// <summary>True while either body holds a current record of an exemption from the other.</summary>
        internal bool IsExemptFrom(GameObject other) => Records(other) || other.Records(this);

        private bool Records(GameObject other)
        {
            for (var i = 0; i < _exemptionCount; i++)
            {
                if (ReferenceEquals(_exemptions[i].Body, other)
                    && _exemptions[i].Generation == other._exemptionGeneration)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>One recorded exemption: the other body, and its generation at the time.</summary>
        private readonly struct CollisionExemption
        {
            public CollisionExemption(GameObject body, int generation)
            {
                Body = body;
                Generation = generation;
            }

            public GameObject Body { get; }

            public int Generation { get; }
        }
    }
}
