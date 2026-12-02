// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Objects/DetonationHit.cs at ff49202 (MIT).
#nullable enable

using System;
using System.Numerics;

namespace NetRumble.Core.Objects
{
    /// <summary>
    /// The authoritative post-damage state of one object caught in a detonation, replacing
    /// the dictionary returned by <c>world.gd::create_detonation_hit()</c>.
    /// </summary>
    /// <remarks>
    /// Explosion damage is resolved entirely on the host and the <em>results</em> are
    /// replicated, rather than each client re-running the damage calculation. Chained mine
    /// detonations are order-dependent, so recomputing them per peer would drift.
    /// </remarks>
    public readonly struct DetonationHit : IEquatable<DetonationHit>
    {
        public DetonationHit(int id, float health, float shield, Vector2 position, Vector2 velocity, bool isActive)
        {
            Id = id;
            Health = health;
            Shield = shield;
            Position = position;
            Velocity = velocity;
            IsActive = isActive;
        }

        public int Id { get; }

        public float Health { get; }

        /// <summary>
        /// The target's shield, or -1 when the target is not a ship.
        /// </summary>
        /// <remarks>
        /// The sentinel matters: a plain default of zero would be indistinguishable from a
        /// fully depleted shield, and the receiver uses this to decide whether to route the
        /// update through the ship's damage path at all.
        /// </remarks>
        public float Shield { get; }

        public Vector2 Position { get; }

        public Vector2 Velocity { get; }

        public bool IsActive { get; }

        public static bool operator ==(DetonationHit left, DetonationHit right) => left.Equals(right);

        public static bool operator !=(DetonationHit left, DetonationHit right) => !left.Equals(right);

        public bool Equals(DetonationHit other)
            => Id == other.Id
                && Health.Equals(other.Health)
                && Shield.Equals(other.Shield)
                && Position.Equals(other.Position)
                && Velocity.Equals(other.Velocity)
                && IsActive == other.IsActive;

        public override bool Equals(object? obj) => obj is DetonationHit other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Id, Health, Shield, Position, Velocity, IsActive);
    }
}
