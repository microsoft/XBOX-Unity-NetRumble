// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Objects/Ship.cs at ff49202 (MIT).
// Ported from Godot NetRumble ship.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Numerics;
using NetRumble.Core.Simulation;
using NetRumble.Core.Tuning;

namespace NetRumble.Core.Objects
{
    /// <summary>
    /// A player ship, ported from <c>scripts/gameplay/objects/ship.gd</c>.
    /// </summary>
    public sealed class Ship : GameObject
    {
        /// <summary>Alpha the ship is drawn at while cloaked.</summary>
        public const float CloakAlpha = 0.22f;

        /// <summary>
        /// Points kept in the contrail. At 60 steps per second this is a little under half a
        /// second of history.
        /// </summary>
        public const int ContrailPoints = 26;

        /// <summary>
        /// Minimum distance between contrail points, so a still ship does not pile every
        /// step's position on itself.
        /// </summary>
        public const float ContrailMinStep = 6.0f;

        // How much the buffs currently in effect change the ship. Named constants rather
        // than magic numbers, since these decide whether a buff feels worth chasing.
        private const float RapidFireScale = 0.45f;
        private const float AfterburnerScale = 1.55f;
        private const float DoubleDamageScale = 2.0f;
        private const float OvershieldScale = 2.0f;
        private const float QuickChargeDelayScale = 0.3f;
        private const float QuickChargeRateScale = 2.5f;
        private const float RegenerationPerSecond = 2.5f;
        internal const int MultiShotExtraShots = 2;
        private const float MultiShotExtraSpread = 0.35f;
        private const int RicochetExtraBounces = 3;
        private const float VampiricFraction = 0.25f;

        /// <summary>Guards the shield alpha against a zero ceiling.</summary>
        private const float MinShieldCeiling = 0.001f;

        /// <summary>Every buff type, so a step can age the buffs without allocating.</summary>
        private static readonly BuffType[] AllBuffTypes = (BuffType[])Enum.GetValues(typeof(BuffType));

        private readonly ShipTuning _tuning;

        /// <summary>
        /// Buff type to seconds remaining. Absent means "not active", so the whole buff
        /// system is one dictionary rather than a field per buff. It has room for every buff.
        /// </summary>
        private readonly Dictionary<BuffType, float> _buffs = new Dictionary<BuffType, float>(AllBuffTypes.Length);

        private float _invulnerabilityTimer;
        private float _shieldRechargeTimer;
        private float _timeToNextFire;
        private float _timeToNextMine;

        internal Ship(ShipTuning? tuning = null)
        {
            _tuning = tuning ?? TuningLibrary.Ship;
            ObjectType = GameObjectType.Ship;
            Mass = _tuning.Mass;
            Radius = _tuning.Radius;
            SetCollisionFilter(
                CollisionLayer.Ships,
                CollisionLayer.Ships | CollisionLayer.Asteroids | CollisionLayer.Walls);
        }

        public ShipTuning Tuning => _tuning;

        public int OwnerPeerId { get; private set; }

        public int ShipColorId { get; private set; }

        public int ShipStyleId { get; private set; }

        public RgbaColor ShipColor { get; private set; } = RgbaColor.White;

        public float Shield { get; internal set; }

        public WeaponType PrimaryWeapon { get; private set; } = WeaponType.Laser;

        /// <summary>Volleys left before the weapon runs dry, or -1 for an unlimited weapon.</summary>
        public int WeaponAmmo { get; private set; } = -1;

        public ShipInput ShipInput { get; } = new ShipInput();

        /// <summary>True while the spawn protection timer is running.</summary>
        public bool IsInvulnerable => _invulnerabilityTimer > 0.0f;

        /// <summary>The buffs currently in effect, for the HUD and for replication.</summary>
        public IReadOnlyDictionary<BuffType, float> Buffs => _buffs;

        /// <summary>Shield ceiling, doubled while overshield is active.</summary>
        public float ShieldMaximum
            => _tuning.ShieldMax * (HasBuff(BuffType.Overshield) ? OvershieldScale : 1.0f);

        // --- Render state -------------------------------------------------------
        // The game core has no renderer, so the ship publishes what the renderer needs
        // rather than owning sprites. Only values derived from simulation state appear here.

        /// <summary>Whether the thruster sprite should be drawn this frame.</summary>
        public bool IsThrusting
            => Velocity.LengthSquared() > _tuning.ThrusterVelocityThresholdSquared && IsActive;

        /// <summary>
        /// Shield sprite alpha relative to the current shield ceiling, 0 when the shield is
        /// down, as in Godot.
        /// </summary>
        public float ShieldAlpha
            => Shield > 0.0f ? _tuning.ShieldAlphaMax * Shield / MathF.Max(ShieldMaximum, MinShieldCeiling) : 0.0f;

        /// <summary>
        /// Phase of the invulnerability colour cycle, in seconds, or null when not
        /// invulnerable. Picking and blending the colours belongs to the renderer.
        /// </summary>
        public float? InvulnerabilityPhase { get; private set; }

        /// <summary>Unique id of the last object that damaged this ship, for scoring.</summary>
        internal int LastDamagedById { get; private set; }

        public bool HasBuff(BuffType buff) => _buffs.ContainsKey(buff);

        public float BuffTimeRemaining(BuffType buff) => _buffs.TryGetValue(buff, out var remaining) ? remaining : 0.0f;

        public float DamageMultiplier() => HasBuff(BuffType.DoubleDamage) ? DoubleDamageScale : 1.0f;

        public int ExtraShots() => HasBuff(BuffType.MultiShot) ? MultiShotExtraShots : 0;

        public float ExtraSpread() => HasBuff(BuffType.MultiShot) ? MultiShotExtraSpread : 0.0f;

        public int ExtraBounces() => HasBuff(BuffType.Ricochet) ? RicochetExtraBounces : 0;

        /// <summary>
        /// Whether guided weapons and shots should ignore this ship. The cloak is a hard
        /// immunity, not a to-hit penalty: shots pass through, and damage from any other
        /// source is refused.
        /// </summary>
        public bool IsUntargetable() => HasBuff(BuffType.Cloak);

        /// <summary>
        /// Ages every active buff out and drops the ones that have run down.
        /// </summary>
        /// <remarks>
        /// Ticked on every peer rather than only on the authority. Buffs change how the ship
        /// moves and shoots, so a client that kept predicting with an expired buff would
        /// drift from the authority and be corrected with a visible snap.
        /// </remarks>
        internal void TickBuffs(float delta)
        {
            if (_buffs.Count == 0)
            {
                return;
            }

            foreach (var buff in AllBuffTypes)
            {
                if (!_buffs.TryGetValue(buff, out var remaining))
                {
                    continue;
                }

                remaining -= delta;

                if (remaining <= 0.0f)
                {
                    _buffs.Remove(buff);
                    OnBuffExpired(buff);
                }
                else
                {
                    _buffs[buff] = remaining;
                }
            }
        }

        /// <summary>Grants or refreshes a timed buff.</summary>
        /// <remarks>
        /// Re-collecting a buff refreshes it rather than stacking, so a player camping a
        /// spawn cannot accumulate an unbounded advantage.
        /// </remarks>
        internal void GrantBuff(BuffType buff, float duration)
        {
            _buffs[buff] = MathF.Max(duration, BuffTimeRemaining(buff));

            if (buff == BuffType.Overshield)
            {
                Shield = ShieldMaximum;
            }
        }

        /// <summary>
        /// Replaces the whole buff table, for a client applying a snapshot. Bit <c>n</c> of
        /// <paramref name="mask"/> marks <see cref="BuffType"/> value <c>n</c> as active, and
        /// <paramref name="remaining"/> holds one time for each set bit, in buff order.
        /// </summary>
        internal void ApplyBuffState(ushort mask, ReadOnlySpan<float> remaining)
        {
            var hadOvershield = HasBuff(BuffType.Overshield);
            var next = 0;

            _buffs.Clear();

            foreach (var buff in AllBuffTypes)
            {
                if ((mask & (1 << (int)buff)) == 0)
                {
                    continue;
                }

                if (next >= remaining.Length)
                {
                    break;
                }

                _buffs[buff] = remaining[next++];
            }

            // Losing overshield sheds the extra shield here too, or a client would keep
            // drawing a shield bar past its own maximum until the next damage event.
            if (hadOvershield && !HasBuff(BuffType.Overshield))
            {
                Shield = MathF.Min(Shield, ShieldMaximum);
            }
        }

        /// <summary>Returns a share of damage dealt to a vampiric shooter as health.</summary>
        internal void CreditDamageDealt(float damageDealt)
        {
            if (damageDealt <= 0.0f || !HasBuff(BuffType.Vampiric))
            {
                return;
            }

            Health = MathF.Min(_tuning.HealthMax, Health + (damageDealt * VampiricFraction));
        }

        /// <summary>
        /// Applies a restore pickup. Health is clamped to the hull maximum and shield to the
        /// current shield ceiling. A shield restore also ends the recharge delay, so the
        /// shield starts recharging at once, as in Godot.
        /// </summary>
        internal void ApplyRestore(float healthRestored, float shieldRestored)
        {
            if (healthRestored > 0.0f)
            {
                Health = MathF.Min(_tuning.HealthMax, Health + healthRestored);
            }

            if (shieldRestored > 0.0f)
            {
                Shield = MathF.Min(ShieldMaximum, Shield + shieldRestored);
                _shieldRechargeTimer = 0.0f;
            }
        }

        /// <summary>Authority-side construction with an id from the world's allocator.</summary>
        internal void Setup(int id, PlayerState playerState)
            => SetupNetworked(id, playerState.PeerId, playerState.ShipColorId, playerState.ShipStyleId);

        internal void SetupNetworked(int id, int peerId, int colorId, int styleId)
        {
            UniqueId = id;
            OwnerPeerId = peerId;
            ShipColorId = colorId;
            ShipStyleId = styleId;
            ShipColor = TuningLibrary.Palette.ColorAt(ShipColorId);
        }

        internal override void Start()
        {
            Velocity = Vector2.Zero;
            Health = _tuning.HealthMax;
            _buffs.Clear();
            Shield = _tuning.ShieldMax;
            _invulnerabilityTimer = _tuning.InvulnerableTimerMax;
            _shieldRechargeTimer = 0.0f;
            _timeToNextMine = 0.0f;
            SetPrimaryWeapon(WeaponType.Laser);

            // A dead ship is inactive and therefore never ticked, so the last movement and
            // fire vectors stay latched. Without this the ship respawns already thrusting,
            // and already shooting for anyone who died mid-burst.
            ShipInput.Reset();
            InvulnerabilityPhase = 0.0f;
        }

        internal override void Tick(float delta)
        {
            TickCooldowns(delta);
            TickBuffs(delta);

            // Remote players' input arrives over an unreliable channel, so the authority ages
            // it out rather than steering their ship on a packet that may be seconds old.
            if (World is { IsAuthority: true } && World.LocalShip != this)
            {
                ShipInput.TickRemoteInput(delta);
            }

            UpdateShield(delta);

            ProcessControlsMovement(delta);
            ProcessControlsWeapon();
            ProcessControlsMine();

            base.Tick(delta);
        }

        internal void SetPrimaryWeapon(WeaponType weapon)
        {
            PrimaryWeapon = weapon;
            WeaponAmmo = WeaponLibrary.Get(weapon).Ammo;
            _timeToNextFire = 0.0f;
        }

        internal void SetPrimaryWeaponNetworked(WeaponType weapon)
        {
            PrimaryWeapon = weapon;
            WeaponAmmo = WeaponLibrary.Get(weapon).Ammo;
        }

        internal void ApplyWeaponSnapshot(WeaponType weapon, int ammo)
        {
            PrimaryWeapon = weapon;
            WeaponAmmo = ammo;
        }

        /// <summary>
        /// Spends one volley of ammunition, dropping back to the laser when the weapon runs
        /// dry. Unlimited weapons are left alone.
        /// </summary>
        internal void ConsumeWeaponAmmo()
        {
            if (WeaponAmmo < 0)
            {
                return;
            }

            WeaponAmmo--;

            if (WeaponAmmo <= 0)
            {
                SetPrimaryWeapon(WeaponType.Laser);
            }
        }

        /// <summary>
        /// Relays a remote player's or a bot's input onto this ship, on the authority.
        /// </summary>
        internal void UpdateRemoteInput(Vector2 movement, Vector2 fire, bool deployMine, int sequence)
            => ShipInput.UpdateRemoteInput(movement, fire, deployMine, sequence);

        internal void OnMineDeployed() => _timeToNextMine = _tuning.MineDeployRate;

        internal void SetInvulnerable(bool invulnerable)
        {
            if (invulnerable)
            {
                _invulnerabilityTimer = _tuning.InvulnerableTimerMax;
                InvulnerabilityPhase = 0.0f;
            }
            else
            {
                _invulnerabilityTimer = 0.0f;
                InvulnerabilityPhase = null;
            }
        }

        internal override void TakeDamage(GameObject? source, float damage)
        {
            if (Health <= 0.0f || source is null || IsInvulnerable || damage <= 0.0f)
            {
                return;
            }

            // The backstop for damage that does not arrive through a shot's contact, such as
            // splash from a nearby blast or a ramming asteroid.
            if (IsUntargetable())
            {
                return;
            }

            var delay = _tuning.ShieldRechargeDelay;

            if (HasBuff(BuffType.QuickCharge))
            {
                delay *= QuickChargeDelayScale;
            }

            _shieldRechargeTimer = delay;

            if (Shield <= 0.0f)
            {
                Health -= damage;
            }
            else
            {
                Shield -= damage;

                if (Shield < 0.0f)
                {
                    // Shield overflow (negative) is carried into health.
                    Health += Shield;
                    Shield = 0.0f;
                }
            }

            LastDamagedById = source.UniqueId;
        }

        internal void ApplyAuthoritativeDamageState(float newHealth, float newShield)
        {
            Health = newHealth;
            Shield = newShield;
            _shieldRechargeTimer = _tuning.ShieldRechargeDelay;
        }

        private void OnBuffExpired(BuffType buff)
        {
            if (buff == BuffType.Overshield)
            {
                Shield = MathF.Min(Shield, ShieldMaximum);
            }
        }

        /// <summary>
        /// Advances the four one-shot cooldowns, which were Godot <c>Timer</c> nodes paused
        /// whenever the simulation stopped. The ship is not ticked while the match is halted,
        /// so ticking them here reproduces that pausing.
        /// </summary>
        private void TickCooldowns(float delta)
        {
            var wasInvulnerable = _invulnerabilityTimer > 0.0f;

            _invulnerabilityTimer = MathF.Max(0.0f, _invulnerabilityTimer - delta);
            _shieldRechargeTimer = MathF.Max(0.0f, _shieldRechargeTimer - delta);
            _timeToNextFire = MathF.Max(0.0f, _timeToNextFire - delta);
            _timeToNextMine = MathF.Max(0.0f, _timeToNextMine - delta);

            if (wasInvulnerable && _invulnerabilityTimer <= 0.0f)
            {
                InvulnerabilityPhase = null;
            }
            else if (InvulnerabilityPhase.HasValue)
            {
                InvulnerabilityPhase = InvulnerabilityPhase.Value + delta;
            }
        }

        private void ProcessControlsMovement(float delta)
        {
            var newVelocity = Velocity;

            // Y-down space with clockwise-positive rotation, so rotating the up-pointing ship
            // art by Rotation yields (sin, -cos) with no offset.
            var forward = Forward;
            var right = new Vector2(-forward.Y, forward.X);

            var leftStick = ShipInput.MovementDirection;
            var sensitivity = leftStick.LengthSquared();

            if (sensitivity > 0.0f)
            {
                sensitivity = MathF.Sqrt(sensitivity);

                var stickForward = leftStick * (1.0f / sensitivity);
                var angleDiff = MathF.Acos(Math.Clamp(Vector2.Dot(stickForward, forward), -1.0f, 1.0f));
                var direction = Vector2.Dot(stickForward, right) > 0.0f ? 1.0f : -1.0f;

                if (angleDiff > _tuning.AngleThreshold)
                {
                    var toRotate = _tuning.RotationPerSecond * delta;

                    // Deliberately asymmetric, and preserved from the original: turning
                    // clockwise clamps the step to the remaining angle, while turning
                    // anticlockwise takes min(angleDiff, -toRotate), which never clamps.
                    // A symmetric version changes how the ship settles onto a heading.
                    Rotation += MathF.Min(angleDiff, direction * toRotate);
                }

                var boost = HasBuff(BuffType.Afterburner) ? AfterburnerScale : 1.0f;
                var speed = _tuning.SpeedMax * boost * delta;
                newVelocity += leftStick * speed;

                var length = newVelocity.Length();

                if (length > _tuning.VelocityMax * boost)
                {
                    newVelocity *= _tuning.VelocityMax * boost / length;
                }
            }

            var decay = _tuning.VelocityDecayRate * delta;
            newVelocity -= newVelocity * decay;

            Velocity = newVelocity;
        }

        private void ProcessControlsWeapon()
        {
            if (World is null)
            {
                return;
            }

            var direction = ShipInput.FireDirection;

            if (direction.LengthSquared() <= _tuning.FireThresholdSquared)
            {
                return;
            }

            SetInvulnerable(false);

            if (_timeToNextFire > 0.0f)
            {
                return;
            }

            World.CreateProjectiles(PrimaryWeapon, UniqueId, Vector2.Normalize(direction));

            // Fire rate is a property of the weapon, not a per-weapon field on ShipTuning.
            var rate = WeaponLibrary.Get(PrimaryWeapon).FireRate;

            if (HasBuff(BuffType.RapidFire))
            {
                rate *= RapidFireScale;
            }

            _timeToNextFire = rate;

            // After the cooldown gate, so this is a shot that actually left the muzzle.
            // CreateProjectiles is authority-only; this is not, which lets a client observe
            // its own weapon use.
            World.RaiseLocalWeaponFired(this, PrimaryWeapon);
        }

        private void ProcessControlsMine()
        {
            if (!ShipInput.DeployMinePressed)
            {
                return;
            }

            // The deploy edge is consumed even when cooldown or pool state prevents spawning.
            ShipInput.ResetMineInput();

            if (World is null || _timeToNextMine > 0.0f || !World.IsAuthority)
            {
                return;
            }

            var backward = new Vector2(-MathF.Sin(Rotation), MathF.Cos(Rotation));

            if (World.CreateMine(UniqueId, backward))
            {
                SetInvulnerable(false);
                OnMineDeployed();
            }
        }

        private void UpdateShield(float delta)
        {
            var shieldMax = ShieldMaximum;

            if (_shieldRechargeTimer <= 0.0f && Shield < shieldMax)
            {
                var rate = _tuning.ShieldRechargeRate;

                if (HasBuff(BuffType.QuickCharge))
                {
                    rate *= QuickChargeRateScale;
                }

                Shield = MathF.Min(shieldMax, Shield + (rate * delta));
            }

            if (HasBuff(BuffType.Regeneration) && Health < _tuning.HealthMax)
            {
                Health = MathF.Min(_tuning.HealthMax, Health + (RegenerationPerSecond * delta));
            }

            Radius = _tuning.RadiusFor(Shield);
        }
    }
}
