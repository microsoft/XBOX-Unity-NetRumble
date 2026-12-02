// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Net/WorldMessages.cs at ff49202 (MIT).
#nullable enable

using System;
using System.Collections.Generic;
using System.Numerics;
using NetRumble.Core.Objects;
using NetRumble.Core.Tuning;

namespace NetRumble.Core.Net
{
    /// <summary>One body's position, velocity and facing.</summary>
    internal readonly struct BodyState
    {
        public BodyState(int id, Vector2 position, Vector2 velocity, float rotation)
        {
            Id = id;
            Position = position;
            Velocity = velocity;
            Rotation = rotation;
        }

        public int Id { get; }

        public Vector2 Position { get; }

        public Vector2 Velocity { get; }

        public float Rotation { get; }
    }

    /// <summary>
    /// One ship in a snapshot. Damage, the weapon and the buffs are the host's, so a client
    /// takes them as they arrive.
    /// </summary>
    internal readonly struct ShipState
    {
        public ShipState(
            BodyState body,
            float health,
            float shield,
            WeaponType weapon,
            int weaponAmmo,
            ushort buffMask,
            int buffTimesStart,
            int buffCount)
        {
            Body = body;
            Health = health;
            Shield = shield;
            Weapon = weapon;
            WeaponAmmo = weaponAmmo;
            BuffMask = buffMask;
            BuffTimesStart = buffTimesStart;
            BuffCount = buffCount;
        }

        public BodyState Body { get; }

        public float Health { get; }

        public float Shield { get; }

        public WeaponType Weapon { get; }

        public int WeaponAmmo { get; }

        /// <summary>One bit for each active buff, bit <c>n</c> for <see cref="BuffType"/> value <c>n</c>.</summary>
        public ushort BuffMask { get; }

        /// <summary>Where this ship's buff times start in its <see cref="SnapshotBuffer"/>.</summary>
        public int BuffTimesStart { get; }

        /// <summary>How many buffs are active, one time each.</summary>
        public int BuffCount { get; }
    }

    /// <summary>An asteroid in the world layout.</summary>
    internal readonly struct AsteroidSpawn
    {
        public AsteroidSpawn(
            int id,
            AsteroidSize size,
            int variation,
            Vector2 position,
            Vector2 velocity,
            float rotation)
        {
            Id = id;
            Size = size;
            Variation = variation;
            Position = position;
            Velocity = velocity;
            Rotation = rotation;
        }

        public int Id { get; }

        public AsteroidSize Size { get; }

        public int Variation { get; }

        public Vector2 Position { get; }

        public Vector2 Velocity { get; }

        public float Rotation { get; }
    }

    /// <summary>A ship in the world layout.</summary>
    internal readonly struct ShipSpawn
    {
        public ShipSpawn(int id, int peerId, int colorId, int styleId, Vector2 position, float rotation)
        {
            Id = id;
            PeerId = peerId;
            ColorId = colorId;
            StyleId = styleId;
            Position = position;
            Rotation = rotation;
        }

        public int Id { get; }

        public int PeerId { get; }

        public int ColorId { get; }

        public int StyleId { get; }

        public Vector2 Position { get; }

        public float Rotation { get; }
    }

    /// <summary>A projectile that the host fired, with the shot spec that the client uses as it is.</summary>
    internal readonly struct ProjectileSpawn
    {
        public ProjectileSpawn(int id, ProjectileType projectileType, int ownerId, BodyState body, ShotSpec spec)
        {
            Id = id;
            ProjectileType = projectileType;
            OwnerId = ownerId;
            Body = body;
            Spec = spec;
        }

        public int Id { get; }

        public ProjectileType ProjectileType { get; }

        public int OwnerId { get; }

        public BodyState Body { get; }

        public ShotSpec Spec { get; }
    }

    /// <summary>
    /// One packet of a client's input. The host takes it only when
    /// <see cref="ClaimedPeerId"/> is the transport's sender.
    /// </summary>
    internal readonly struct InputFrame
    {
        public InputFrame(int claimedPeerId, Vector2 movement, Vector2 fire, bool deployMine, int sequence)
        {
            ClaimedPeerId = claimedPeerId;
            Movement = movement;
            Fire = fire;
            DeployMine = deployMine;
            Sequence = sequence;
        }

        public int ClaimedPeerId { get; }

        public Vector2 Movement { get; }

        public Vector2 Fire { get; }

        public bool DeployMine { get; }

        public int Sequence { get; }
    }

    /// <summary>
    /// The decoded world layout. A client fills it from the message, checks all of it, and
    /// only then builds the world. The lists are sized once, so filling them allocates
    /// nothing.
    /// </summary>
    internal sealed class LayoutBuffer
    {
        public List<AsteroidSpawn> Asteroids { get; } = new List<AsteroidSpawn>(WorldLayout.MaxAsteroids);

        public List<ShipSpawn> Ships { get; } = new List<ShipSpawn>(NetProtocol.MaxPlayers);

        public List<int> PowerUpIds { get; } = new List<int>(PickupRules.PowerUpPoolSize);

        /// <summary>The size of each of the host's projectile pools.</summary>
        public ProjectilePoolSizes ProjectilePools { get; set; }

        public int Width { get; private set; }

        public int Height { get; private set; }

        public void Begin(int width, int height)
        {
            Width = width;
            Height = height;
            Asteroids.Clear();
            Ships.Clear();
            PowerUpIds.Clear();
            ProjectilePools = default;
        }
    }

    /// <summary>
    /// The decoded world snapshot, filled and checked whole before any of it applies. The
    /// storage is sized once, so filling it allocates nothing.
    /// </summary>
    internal sealed class SnapshotBuffer
    {
        private readonly float[] _buffTimes = new float[NetProtocol.MaxPlayers * Wire.WorldCodec.MaxBuffBits];
        private int _buffTimeCount;

        public List<BodyState> Asteroids { get; } = new List<BodyState>(WorldLayout.MaxAsteroids);

        public List<ShipState> Ships { get; } = new List<ShipState>(NetProtocol.MaxPlayers);

        public int Frame { get; private set; }

        /// <summary>How many buff times the snapshot holds so far, ship after ship.</summary>
        public int BuffTimeCount => _buffTimeCount;

        public void Begin(int frame)
        {
            Frame = frame;
            Asteroids.Clear();
            Ships.Clear();
            _buffTimeCount = 0;
        }

        public bool TryAddBuffTime(float remaining)
        {
            if (_buffTimeCount == _buffTimes.Length)
            {
                return false;
            }

            _buffTimes[_buffTimeCount++] = remaining;
            return true;
        }

        /// <summary>The remaining seconds of one ship's active buffs, in buff order.</summary>
        public ReadOnlySpan<float> BuffTimesOf(in ShipState ship)
            => new ReadOnlySpan<float>(_buffTimes, ship.BuffTimesStart, ship.BuffCount);
    }
}
