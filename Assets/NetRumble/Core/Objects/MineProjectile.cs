// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Objects/MineProjectile.cs at ff49202 (MIT).
#nullable enable

using System;
using System.Numerics;

namespace NetRumble.Core.Objects
{
    /// <summary>
    /// A slow-drifting mine that anchors once it slows down and detonates in an area blast.
    /// Ported from <c>scripts/gameplay/objects/mine_projectile.gd</c>.
    /// </summary>
    /// <remarks>
    /// The GDScript relied on the body's <c>linear_damp</c> for drag, which Godot applies
    /// once per physics step outside the script. The collision world has no per-body
    /// damping, so that decay is folded into <see cref="Tick"/>.
    /// </remarks>
    public sealed class MineProjectile : Projectile
    {
        private bool _anchored;
        private bool _detonationQueued;

        internal MineProjectile()
            : base(ProjectileType.Mine)
        {
        }

        /// <summary>True once the mine has slowed below its anchor threshold and stopped.</summary>
        public bool IsAnchored => _anchored;

        internal override void Start()
        {
            base.Start();
            _anchored = false;
            _detonationQueued = false;
        }

        /// <summary>
        /// Applies drag until the mine anchors, then holds it in place, and keeps up its
        /// constant spin.
        /// </summary>
        internal override void Tick(float delta)
        {
            if (!_anchored)
            {
                if (Velocity.LengthSquared() <= Tuning.MinimumVelocitySquared)
                {
                    _anchored = true;
                    Velocity = Vector2.Zero;
                }
                else
                {
                    Velocity *= 1.0f - (Tuning.DragPerSecond * delta);
                }
            }
            else
            {
                Velocity = Vector2.Zero;
            }

            Rotation += Tuning.RotationSpeed * delta;

            base.Tick(delta);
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

            if (other is Ship or Asteroid)
            {
                Die();
            }
        }

        /// <summary>
        /// Mines take chip damage from other projectiles but are one-shot detonated by anything
        /// else that touches them (for example a ship ramming it).
        /// </summary>
        internal override void TakeDamage(GameObject? source, float damage)
        {
            if (!IsActive || damage <= 0.0f)
            {
                return;
            }

            if (source is { ObjectType: GameObjectType.Projectile })
            {
                Health = MathF.Max(Health - damage, 0.0f);
            }
            else
            {
                Health = 0.0f;
            }

            if (Health <= 0.0f && World is { IsAuthority: true })
            {
                World.QueueMineDetonation(this);
            }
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

        /// <summary>
        /// Detonates a mine whose destruction was deferred by <see cref="TryQueueDetonation"/>,
        /// once the authority is ready to process it.
        /// </summary>
        internal void DetonateQueued() => Detonate(Position, notifyAuthority: true);

        /// <summary>
        /// Marks this mine for a deferred detonation, so several mines destroyed in the same
        /// step do not all blast in the middle of iterating the world's object list.
        /// </summary>
        /// <returns>False if the mine is already inactive or already queued.</returns>
        internal bool TryQueueDetonation()
        {
            if (!IsActive || _detonationQueued)
            {
                return false;
            }

            _detonationQueued = true;
            return true;
        }

        private void Detonate(Vector2 pos, bool notifyAuthority)
        {
            if (!IsActive)
            {
                return;
            }

            Teleport(pos);
            _detonationQueued = false;
            DeactivateProjectile();

            if (World is not null && notifyAuthority)
            {
                World.ResolveDetonation(this, pos, directTarget: null);
            }
        }
    }
}
