// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Objects/RocketProjectile.cs at ff49202 (MIT).
// Ported from Godot NetRumble rocket_projectile.gd.
#nullable enable

using System.Numerics;

namespace NetRumble.Core.Objects
{
    /// <summary>
    /// A fast projectile that deals a direct hit plus an area-of-effect blast. Ported from
    /// <c>scripts/gameplay/objects/rocket_projectile.gd</c>.
    /// </summary>
    public sealed class RocketProjectile : Projectile
    {
        /// <summary>
        /// The single body the rocket directly struck, if any, so it is guaranteed to be first
        /// in the detonation results even when the blast would rank it behind a bystander.
        /// </summary>
        private GameObject? _directTarget;

        internal RocketProjectile()
            : base(ProjectileType.Rocket)
        {
        }

        /// <summary>
        /// Renderer hook for the exhaust trail: emits only while the rocket is live.
        /// </summary>
        public bool IsTrailEmitting => IsActive;

        internal override void Start()
        {
            base.Start();
            _directTarget = null;
        }

        internal override void OnContact(GameObject other)
        {
            if (!IsActive)
            {
                return;
            }

            if (other is Ship ship && ship.UniqueId == OwnerId)
            {
                return;
            }

            if (other is Projectile projectile && projectile.OwnerId == OwnerId)
            {
                return;
            }

            if (World is not { IsAuthority: true })
            {
                return;
            }

            _directTarget = other;
            other.TakeDamage(this, DamageAmount);

            // Godot credits a vampiric shooter for every direct rocket hit.
            World.CreditDamageDealt(OwnerId, DamageAmount);
            Die();
        }

        internal override void Die()
        {
            if (World is not { IsAuthority: true })
            {
                return;
            }

            Detonate(Position, notifyAuthority: true);
        }

        /// <summary>Client-side detonation driven by a message from the authority.</summary>
        internal void DetonateFromAuthority(Vector2 pos) => Detonate(pos, notifyAuthority: false);

        private void Detonate(Vector2 pos, bool notifyAuthority)
        {
            if (!IsActive)
            {
                return;
            }

            Teleport(pos);
            DeactivateProjectile();

            if (World is null || !notifyAuthority)
            {
                return;
            }

            World.ResolveDetonation(this, pos, _directTarget);
        }
    }
}
