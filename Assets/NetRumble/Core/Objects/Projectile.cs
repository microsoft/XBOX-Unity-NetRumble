// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Objects/Projectile.cs at ff49202 (MIT).
// Ported from Godot NetRumble projectile.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Numerics;
using NetRumble.Core.Collections;
using NetRumble.Core.Simulation;
using NetRumble.Core.Tuning;

namespace NetRumble.Core.Objects
{
    /// <summary>
    /// The base laser projectile; <see cref="RocketProjectile"/> and
    /// <see cref="MineProjectile"/> extend it. Ported from
    /// <c>scripts/gameplay/objects/projectile.gd</c>.
    /// </summary>
    /// <remarks>
    /// Projectiles carry a negligible <see cref="GameObject.Mass"/>, so the collision world
    /// reports the contact without them meaningfully pushing what they hit. The tuning mass
    /// only feeds explosion falloff.
    /// </remarks>
    public class Projectile : GameObject
    {
        /// <summary>
        /// Projectiles are simulated bodies, so they must not bounce anything: a negligible
        /// mass lets the solver report contacts while transferring no meaningful momentum.
        /// </summary>
        private const float ContactMass = 0.001f;

        /// <summary>
        /// Seconds a client waits past a shot's nominal lifetime before retiring it itself.
        /// Long enough that the authority's detonation message wins the race in normal play.
        /// </summary>
        private const float ClientExpiryGrace = 2.0f;

        /// <summary>
        /// The most exemptions one shot records: its owner and the other shots of its volley,
        /// plus one target for each pierce that a shot spec can carry.
        /// </summary>
        private static readonly int ExemptionCapacity = World.MaxShotsPerVolley + ShotSpec.MaxHits;

        /// <summary>
        /// The most hits the authority records for one shot: one for each pierce and the last
        /// one. The authority's shots take their pierce from the weapon table.
        /// </summary>
        private static readonly int MaxRecordedHits = WeaponLibrary.LargestPierce + 1;

        /// <summary>The hits this shot made. Only the authority records them.</summary>
        private readonly List<DetonationHit> _authoritativeHits = new List<DetonationHit>();

        private float _durationRemaining;
        private int _pierceRemaining;
        private int _bouncesRemaining;
        private bool _clientExpiryPending;

        /// <summary>Constructs a projectile with the tuning of its pool, for pooling.</summary>
        internal Projectile(ProjectileType projectileType)
        {
            ObjectType = GameObjectType.Projectile;
            SetCollisionFilter(
                CollisionLayer.Projectiles,
                CollisionLayer.Ships | CollisionLayer.Asteroids | CollisionLayer.Projectiles | CollisionLayer.Walls);
            ReserveCollisionExemptions(ExemptionCapacity);
            Tuning = TuningLibrary.Projectile(projectileType);
            ApplyTuning();
        }

        /// <summary>
        /// The weapon-derived modifiers this shot was fired with. Set on the authority and
        /// replicated verbatim, so a client builds an identical body.
        /// </summary>
        public ShotSpec Spec { get; private set; } = ShotSpec.Default;

        /// <summary>
        /// Designer-tunable stats. Subclasses swap in their own tuning instance and apply it
        /// again.
        /// </summary>
        public ProjectileTuning Tuning { get; private protected set; }

        public ProjectileType ProjectileType { get; private set; } = ProjectileType.Laser;

        /// <summary>Unique id of the ship that fired this shot, or zero if none.</summary>
        public int OwnerId { get; private set; }

        internal bool CanDamageOwner { get; private set; }

        internal float DamageAmount { get; private set; }

        internal float DamageRadius { get; private set; }

        private float StartingVelocity { get; set; }

        /// <summary>
        /// Applies the weapon-derived modifiers for this shot, then re-derives the body's
        /// stats from them.
        /// </summary>
        /// <remarks>
        /// The spec is sanitised here so both paths into a live projectile - the authority
        /// firing one and a client rebuilding one from a spawn message - share the clamps.
        /// </remarks>
        internal void ApplyShotSpec(ShotSpec spec)
        {
            Spec = spec.Sanitized();
            ApplyTuning();
        }

        /// <summary>
        /// Gives the hit list room for every hit that this shot can record, so a hit allocates
        /// nothing. Only the authority records hits, so only its pools call this, at setup.
        /// </summary>
        internal void ReserveAuthoritativeHits() => ListCapacity.Reserve(_authoritativeHits, MaxRecordedHits);

        internal override void Start()
        {
            // Range is a lifetime scale: a shot's reach is how long it lives multiplied by
            // how fast it travels, and scaling the clock shortens it without slowing it.
            _durationRemaining = Tuning.Duration * Spec.RangeScale;
            _pierceRemaining = Spec.Pierce;
            _bouncesRemaining = Spec.Bounces;
            _clientExpiryPending = false;
            Health = Tuning.Health;
            _authoritativeHits.Clear();
        }

        /// <summary>
        /// Runs guidance and the self-destruct countdown that replaces the Godot
        /// <c>DurationTimer</c> node.
        /// </summary>
        internal override void Tick(float delta)
        {
            if (Spec.HomingRate > 0.0f)
            {
                SteerTowardsTarget(delta);
            }

            base.Tick(delta);

            _durationRemaining -= delta;

            if (_durationRemaining > 0.0f)
            {
                return;
            }

            OnDurationExpired();
        }

        /// <summary>
        /// Points the shot along <paramref name="direction"/> from the firing ship and marks
        /// that ship as its owner.
        /// </summary>
        internal void SetOwnerAndDirection(Ship? ship, Vector2 direction)
        {
            if (ship is null)
            {
                return;
            }

            SetOwnerShip(ship);
            Velocity = direction * StartingVelocity;

            // Forward is (sin(rot), -cos(rot)), so the facing that points along the travel
            // direction is atan2(x, -y).
            Teleport(ship.Position, MathF.Atan2(direction.X, -direction.Y));
        }

        /// <summary>
        /// Records which ship fired this shot, exempting it from the owner's collision
        /// depenetration so a shot spawned inside its own ship is not shoved off course.
        /// </summary>
        internal void SetOwnerShip(Ship? ship)
        {
            ClearCollisionExceptions();

            if (ship is null)
            {
                return;
            }

            OwnerId = ship.UniqueId;
            AddCollisionException(ship);
        }

        /// <summary>Client-side activation driven by a spawn message from the authority.</summary>
        internal void ActivateFromAuthority(int newOwnerId, Vector2 pos, Vector2 vel, float rot, ShotSpec spec)
        {
            SetOwnerShip(World?.GetShipById(newOwnerId));
            OwnerId = newOwnerId;

            // Before Start, because the spec scales the lifetime and pierce budget that Start
            // seeds, and the radius the collision pass will use on the very next step.
            ApplyShotSpec(spec);
            Teleport(pos, rot);
            Velocity = vel;
            IsActive = true;
            Start();
        }

        /// <summary>Client-side recycle driven by a detonation message from the authority.</summary>
        internal void DeactivateFromAuthority(Vector2 pos)
        {
            Teleport(pos);
            DeactivateProjectile();
        }

        internal override void OnContact(GameObject other)
        {
            switch (other)
            {
                case Ship ship:
                    OnContactShip(ship);
                    break;
                case Asteroid asteroid:
                    OnContactAsteroid(asteroid);
                    break;
                case Projectile projectile:
                    OnContactProjectile(projectile);
                    break;
            }
        }

        /// <summary>
        /// Projectiles die against the barrier unless the weapon that fired them bought
        /// bounces.
        /// </summary>
        /// <remarks>
        /// The barrier is four axis-aligned walls and the contact carries no normal, so the
        /// wall that was hit is inferred from which side of the world the shot has left.
        /// </remarks>
        internal override void OnWallContact()
        {
            if (_bouncesRemaining <= 0 || World is null)
            {
                Die();
                return;
            }

            _bouncesRemaining--;
            var reflected = Velocity;

            if (Position.X <= 0.0f || Position.X >= World.WorldWidth)
            {
                reflected.X = -reflected.X;
            }

            if (Position.Y <= 0.0f || Position.Y >= World.WorldHeight)
            {
                reflected.Y = -reflected.Y;
            }

            // A contact reported with the shot inside the box leaves nothing to reflect, and
            // leaving it flying would let it escape the world entirely.
            if (reflected == Velocity)
            {
                Die();
                return;
            }

            Velocity = reflected;
            Teleport(Position, MathF.Atan2(reflected.X, -reflected.Y));
        }

        internal override void TakeDamage(GameObject? source, float damage)
        {
            if (!IsActive || damage <= 0.0f)
            {
                return;
            }

            Health = MathF.Max(Health - damage, 0.0f);

            if (Health <= 0.0f)
            {
                Die();
            }
        }

        internal override void Die()
        {
            if (!IsActive || World is null || !World.IsAuthority)
            {
                return;
            }

            var pos = Position;
            DeactivateProjectile();
            World.NotifyProjectileDetonated(this, pos, _authoritativeHits);
            _authoritativeHits.Clear();
        }

        /// <summary>Copies the current <see cref="Tuning"/> into the body's live stats.</summary>
        private protected void ApplyTuning()
        {
            ProjectileType = Tuning.ProjectileType;
            Mass = ContactMass;
            Radius = Tuning.Radius * Spec.RadiusScale;
            StartingVelocity = Tuning.Velocity * Spec.SpeedScale;
            CanDamageOwner = Tuning.CanDamageOwner;
            DamageAmount = Tuning.DamageAmount * Spec.DamageScale;
            DamageRadius = Spec.SplashRadius < 0.0f ? Tuning.DamageRadius : Spec.SplashRadius;
        }

        /// <summary>
        /// The projectile-level recycle path: stops the duration countdown and hands off to
        /// the plain <see cref="GameObject.Deactivate"/>. The mine and the rocket detonate
        /// through their own paths that still need this cleanup.
        /// </summary>
        private protected void DeactivateProjectile()
        {
            _durationRemaining = 0.0f;
            Deactivate();
        }

        /// <summary>
        /// Turns the shot towards the nearest ship that is not its owner.
        /// </summary>
        /// <remarks>
        /// Steering is a capped rotation of the velocity vector rather than a re-aim, so a
        /// missile keeps its speed and traces a visible arc. Guidance runs on <b>every</b>
        /// peer, so a client's missiles follow the authority's path.
        /// </remarks>
        private void SteerTowardsTarget(float delta)
        {
            var target = World?.FindNearestEnemyShip(Position, OwnerId);

            if (target is null)
            {
                return;
            }

            var speed = Velocity.Length();

            if (speed <= 0.0f)
            {
                return;
            }

            var desired = Vector2.Normalize(target.Position - Position);
            var current = Velocity / speed;

            if (!float.IsFinite(desired.X) || !float.IsFinite(desired.Y))
            {
                return;
            }

            // Signed angle from current to desired, via the 2D cross and dot products.
            var cross = (current.X * desired.Y) - (current.Y * desired.X);
            var dot = Vector2.Dot(current, desired);
            var maxTurn = Spec.HomingRate * delta;
            var turn = Math.Clamp(MathF.Atan2(cross, dot), -maxTurn, maxTurn);

            var cosine = MathF.Cos(turn);
            var sine = MathF.Sin(turn);

            var steered = new Vector2(
                (current.X * cosine) - (current.Y * sine),
                (current.X * sine) + (current.Y * cosine));

            Velocity = steered * speed;
            Teleport(Position, MathF.Atan2(steered.X, -steered.Y));
        }

        /// <summary>
        /// Retires a shot that has run out its lifetime.
        /// </summary>
        /// <remarks>
        /// <see cref="Die"/> is authority-only, so on a client the authority's detonation
        /// message is the only thing that can retire this body. If that message is lost,
        /// wait one grace period past the nominal lifetime, so the authority still wins in
        /// normal play, then clean it up locally.
        /// </remarks>
        private void OnDurationExpired()
        {
            if (World is { IsAuthority: false })
            {
                if (!_clientExpiryPending)
                {
                    _clientExpiryPending = true;
                    _durationRemaining = ClientExpiryGrace;
                    return;
                }

                _clientExpiryPending = false;
                World.RetireOrphanedProjectile(this);
                return;
            }

            Die();
        }

        /// <summary>
        /// Spends one of the shot's lives on the thing it just hit.
        /// </summary>
        /// <remarks>
        /// A piercing shot has to stop colliding with what it passed through, or the solver
        /// keeps handing back the same contact while the two bodies remain overlapped.
        /// </remarks>
        private void ConsumeHit(GameObject target)
        {
            if (_pierceRemaining <= 0)
            {
                Die();
                return;
            }

            _pierceRemaining--;
            AddCollisionException(target);

            if (World is { IsAuthority: true })
            {
                World.EmitGameplayEvent(GameplayEventType.LaserImpact, Position);
            }
        }

        private void OnContactShip(Ship ship)
        {
            if (ship.UniqueId == OwnerId)
            {
                return;
            }

            // A cloaked ship cannot be hit: the shot passes through without spending a life.
            if (ship.IsUntargetable())
            {
                return;
            }

            if (World is { IsAuthority: true })
            {
                ship.TakeDamage(this, DamageAmount);

                // Vampiric credit follows the shot's own damage, as Godot credits it at the
                // contact rather than where the damage resolves.
                World.CreditDamageDealt(OwnerId, DamageAmount);
                RecordAuthoritativeHit(ship);
            }

            ConsumeHit(ship);
        }

        /// <summary>
        /// The authority applies asteroid damage and the resulting health rides the
        /// detonation message, keeping clients in step until the split is announced.
        /// </summary>
        private void OnContactAsteroid(Asteroid asteroid)
        {
            if (World is { IsAuthority: true })
            {
                asteroid.TakeDamage(this, DamageAmount);
                RecordAuthoritativeHit(asteroid);
            }

            ConsumeHit(asteroid);
        }

        private void OnContactProjectile(Projectile other)
        {
            if (OwnerId == other.OwnerId)
            {
                return;
            }

            if (World is { IsAuthority: true })
            {
                other.TakeDamage(this, DamageAmount);
                RecordAuthoritativeHit(other);
            }

            ConsumeHit(other);
        }

        private void RecordAuthoritativeHit(GameObject obj)
        {
            if (World is { IsAuthority: true })
            {
                _authoritativeHits.Add(World.CreateDetonationHit(obj));
            }
        }
    }
}
