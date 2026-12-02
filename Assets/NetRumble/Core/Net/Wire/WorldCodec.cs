// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Net/Wire/MatchMessageCodec.cs at ff49202 (MIT).
#nullable enable

using System;
using System.Collections.Generic;
using System.Numerics;
using NetRumble.Core.Objects;
using NetRumble.Core.Tuning;

namespace NetRumble.Core.Net.Wire
{
    /// <summary>
    /// The layouts of the world messages and of a client's input. Each writer sits next to
    /// its reader.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The host writes straight from the world's objects, and a client reads into buffers
    /// that the world owns, so neither side allocates during a match. A reader checks every
    /// field: ids are positive, enumerations name a member, floats are finite, and counts
    /// fit the payload. A client applies a message only after all of it has been read.
    /// </para>
    /// </remarks>
    internal static class WorldCodec
    {
        /// <summary>The most buff bits that a snapshot row can carry.</summary>
        public const int MaxBuffBits = 16;

        /// <summary>
        /// The most hits that one detonation message carries. A blast that catches more
        /// sends the first ones only, and the snapshots correct the ships and asteroids.
        /// </summary>
        public const int MaxDetonationHits = 512;

        private const byte UnlimitedWeaponAmmo = byte.MaxValue;

        public const int BodyBytes = WireSize.Int + (2 * WireSize.Vector2) + WireSize.Float;

        public const int ShipStateMin = BodyBytes + (2 * WireSize.Float) + (2 * WireSize.Byte) + WireSize.UShort;

        public const int ShipStateMax = ShipStateMin + (MaxBuffBits * WireSize.Float);

        public const int AsteroidSpawnBytes =
            WireSize.Int + (2 * WireSize.Byte) + (2 * WireSize.Vector2) + WireSize.Float;

        public const int ShipSpawnBytes = (2 * WireSize.Int) + (2 * WireSize.Byte) + WireSize.Vector2 + WireSize.Float;

        /// <summary>One size for each of the host's projectile pools: lasers, mines and rockets.</summary>
        public const int ProjectilePoolsBytes = 3 * WireSize.UShort;

        public const int MatchCreatedMin =
            (2 * WireSize.UShort) + WireSize.UShort + WireSize.Byte + WireSize.Byte + ProjectilePoolsBytes;

        public const int MatchCreatedMax = MatchCreatedMin
            + (WorldLayout.MaxAsteroids * AsteroidSpawnBytes)
            + (NetProtocol.MaxPlayers * ShipSpawnBytes)
            + (PickupRules.PowerUpPoolSize * WireSize.Int);

        public const int MatchStartingMin = WireSize.UShort;

        public const int MatchStartingMax =
            MatchStartingMin + ((WorldLayout.MaxAsteroids + NetProtocol.MaxPlayers) * BodyBytes);

        public const int SnapshotMin = WireSize.Int + WireSize.UShort + WireSize.Byte;

        public const int SnapshotMax =
            SnapshotMin + (WorldLayout.MaxAsteroids * BodyBytes) + (NetProtocol.MaxPlayers * ShipStateMax);

        public const int ShotSpecBytes = (9 * WireSize.Float) + (2 * WireSize.Byte) + (4 * WireSize.Byte);

        public const int ProjectileSpawnedBytes =
            WireSize.Int + WireSize.Byte + WireSize.Int + (2 * WireSize.Vector2) + WireSize.Float + ShotSpecBytes;

        public const int HitBytes = WireSize.Int + (2 * WireSize.Float) + (2 * WireSize.Vector2) + WireSize.Bool;

        public const int DetonatedMin = WireSize.Int + WireSize.Byte + WireSize.Vector2 + WireSize.UShort;

        public const int DetonatedMax = DetonatedMin + (MaxDetonationHits * HitBytes);

        public const int PowerUpSpawnedBytes = WireSize.Int + WireSize.Byte + WireSize.Vector2;

        public const int PowerUpCollectedBytes = (2 * WireSize.Int) + WireSize.Byte + WireSize.Vector2;

        public const int ShipSpawnedBytes = WireSize.Int + WireSize.Vector2;

        public const int ShipDestroyedBytes = WireSize.Int + WireSize.Vector2;

        public const int GameplayEventBytes = WireSize.Byte + WireSize.Vector2;

        public const int AsteroidSplitMin = WireSize.Int + WireSize.Vector2 + WireSize.Int + WireSize.Byte;

        public const int AsteroidSplitMax = AsteroidSplitMin + (WorldLayout.MaxAsteroids * AsteroidSpawnBytes);

        public const int ShipInputBytes = WireSize.Int + (2 * WireSize.Vector2) + WireSize.Bool + WireSize.Int;

        // The enumerations on the wire have members 0 to N-1. Counted once, so a new member
        // moves the check with it.
        private static readonly int AsteroidSizeCount = Enum.GetValues(typeof(AsteroidSize)).Length;
        private static readonly int ProjectileTypeCount = Enum.GetValues(typeof(ProjectileType)).Length;
        private static readonly int PowerUpTypeCount = Enum.GetValues(typeof(PowerUpType)).Length;
        private static readonly int GameplayEventCount = Enum.GetValues(typeof(GameplayEventType)).Length;
        private static readonly int WeaponTypeCount = Enum.GetValues(typeof(WeaponType)).Length;
        private static readonly int BuffTypeCount = Enum.GetValues(typeof(BuffType)).Length;

        // The largest pools that a layout can state: one share for each player that a
        // message can list.
        private static readonly ProjectilePoolSizes LargestPools =
            ProjectilePoolSizes.ForPlayers(NetProtocol.MaxPlayers);

        // --- Shared rows --------------------------------------------------------

        private static void WriteBody(ref MessageWriter writer, GameObject body)
        {
            writer.WriteInt(body.UniqueId);
            writer.WriteVector2(body.Position);
            writer.WriteVector2(body.Velocity);
            writer.WriteFloat(body.Rotation);
        }

        private static bool TryReadBody(ref MessageReader reader, out BodyState body)
        {
            body = default;

            if (!TryReadObjectId(ref reader, out var id)
                || !reader.TryReadVector2(out var position)
                || !reader.TryReadVector2(out var velocity)
                || !reader.TryReadFloat(out var rotation))
            {
                return false;
            }

            body = new BodyState(id, position, velocity, rotation);
            return true;
        }

        private static void WriteShipState(ref MessageWriter writer, Ship ship)
        {
            WriteBody(ref writer, ship);
            writer.WriteFloat(ship.Health);
            writer.WriteFloat(ship.Shield);
            writer.WriteByte((byte)ship.PrimaryWeapon);

            var capacity = WeaponLibrary.Get(ship.PrimaryWeapon).Ammo;
            writer.WriteByte(capacity < 0
                ? UnlimitedWeaponAmmo
                : (byte)Math.Clamp(ship.WeaponAmmo, 0, Math.Min(capacity, UnlimitedWeaponAmmo - 1)));

            var mask = 0;

            for (var buff = 0; buff < BuffTypeCount; buff++)
            {
                if (ship.HasBuff((BuffType)buff))
                {
                    mask |= 1 << buff;
                }
            }

            writer.WriteUShort((ushort)mask);

            for (var buff = 0; buff < BuffTypeCount; buff++)
            {
                if ((mask & (1 << buff)) != 0)
                {
                    writer.WriteFloat(ship.BuffTimeRemaining((BuffType)buff));
                }
            }
        }

        private static bool TryReadShipState(ref MessageReader reader, SnapshotBuffer snapshot, out ShipState state)
        {
            state = default;

            if (!TryReadBody(ref reader, out var body)
                || !reader.TryReadFloat(out var health)
                || !reader.TryReadFloat(out var shield)
                || !reader.TryReadByte(out var weapon)
                || weapon >= WeaponTypeCount
                || !reader.TryReadByte(out var ammo)
                || !reader.TryReadUShort(out var mask)
                || (mask >> BuffTypeCount) != 0)
            {
                return false;
            }

            var capacity = WeaponLibrary.Get((WeaponType)weapon).Ammo;

            if (capacity >= UnlimitedWeaponAmmo
                || (capacity < 0 ? ammo != UnlimitedWeaponAmmo : ammo > capacity))
            {
                return false;
            }

            var weaponAmmo = capacity < 0 ? capacity : ammo;
            var start = snapshot.BuffTimeCount;
            var count = 0;

            for (var buff = 0; buff < BuffTypeCount; buff++)
            {
                if ((mask & (1 << buff)) == 0)
                {
                    continue;
                }

                if (!reader.TryReadFloat(out var remaining) || remaining <= 0.0f || !snapshot.TryAddBuffTime(remaining))
                {
                    return false;
                }

                count++;
            }

            state = new ShipState(body, health, shield, (WeaponType)weapon, weaponAmmo, mask, start, count);
            return true;
        }

        private static void WriteAsteroidRow(
            ref MessageWriter writer,
            int id,
            AsteroidSize size,
            int variation,
            Vector2 position,
            Vector2 velocity,
            float rotation)
        {
            writer.WriteInt(id);
            writer.WriteByte((byte)size);
            writer.WriteByte((byte)variation);
            writer.WriteVector2(position);
            writer.WriteVector2(velocity);
            writer.WriteFloat(rotation);
        }

        private static bool TryReadAsteroidRow(ref MessageReader reader, out AsteroidSpawn row)
        {
            row = default;

            if (!TryReadObjectId(ref reader, out var id)
                || !reader.TryReadByte(out var size)
                || size >= AsteroidSizeCount
                || !reader.TryReadByte(out var variation)
                || variation >= TuningLibrary.Asteroid.Textures.Count
                || !reader.TryReadVector2(out var position)
                || !reader.TryReadVector2(out var velocity)
                || !reader.TryReadFloat(out var rotation))
            {
                return false;
            }

            row = new AsteroidSpawn(id, (AsteroidSize)size, variation, position, velocity, rotation);
            return true;
        }

        // --- Match created ------------------------------------------------------

        /// <summary>
        /// Writes the world layout: the size, every asteroid, every ship, the id of every
        /// pickup body, and the size of each projectile pool. Which pickup a body shows is
        /// decided at each spawn, so only the ids travel here. The match-created payload of
        /// Godot NetRumble's protocol reference
        /// (https://github.com/microsoft/XBOX-Godot-NetRumble/blob/6db9e8e/docs/protocol.md) does the same.
        /// </summary>
        /// <remarks>
        /// Godot's client makes a projectile body when a new id arrives. A client here makes
        /// its bodies ahead, so that a match allocates nothing, and the pool sizes tell it how
        /// many. They are the host's pools, not a count of the ships in the layout: the host
        /// keeps a leaving player's share in use.
        /// </remarks>
        public static void WriteMatchCreated(
            ref MessageWriter writer,
            int width,
            int height,
            Dictionary<int, Asteroid>.ValueCollection asteroids,
            Dictionary<int, Ship>.ValueCollection ships,
            Dictionary<int, PowerUp>.ValueCollection powerUps,
            ProjectilePoolSizes projectilePools)
        {
            writer.WriteUShort((ushort)width);
            writer.WriteUShort((ushort)height);
            writer.WriteCount16(asteroids.Count);

            foreach (var asteroid in asteroids)
            {
                WriteAsteroidRow(
                    ref writer,
                    asteroid.UniqueId,
                    asteroid.AsteroidSize,
                    asteroid.Variation,
                    asteroid.Position,
                    asteroid.Velocity,
                    asteroid.Rotation);
            }

            writer.WriteCount8(ships.Count);

            foreach (var ship in ships)
            {
                writer.WriteInt(ship.UniqueId);
                writer.WriteInt(ship.OwnerPeerId);
                writer.WriteByte((byte)ship.ShipColorId);
                writer.WriteByte((byte)ship.ShipStyleId);
                writer.WriteVector2(ship.Position);
                writer.WriteFloat(ship.Rotation);
            }

            writer.WriteCount8(powerUps.Count);

            foreach (var powerUp in powerUps)
            {
                writer.WriteInt(powerUp.UniqueId);
            }

            writer.WriteUShort((ushort)projectilePools.Lasers);
            writer.WriteUShort((ushort)projectilePools.Mines);
            writer.WriteUShort((ushort)projectilePools.Rockets);
        }

        /// <summary>
        /// Reads the world layout into <paramref name="layout"/>. Fails unless every id in it
        /// is unique, every ship belongs to a different player, and no projectile pool is
        /// larger than <see cref="NetProtocol.MaxPlayers"/> players need.
        /// </summary>
        public static bool TryReadMatchCreated(ref MessageReader reader, LayoutBuffer layout)
        {
            if (!reader.TryReadUShort(out var width)
                || !reader.TryReadUShort(out var height)
                || !reader.TryReadCount16(WorldLayout.MaxAsteroids, AsteroidSpawnBytes, out var asteroidCount))
            {
                return false;
            }

            layout.Begin(width, height);

            for (var i = 0; i < asteroidCount; i++)
            {
                if (!TryReadAsteroidRow(ref reader, out var asteroid))
                {
                    return false;
                }

                layout.Asteroids.Add(asteroid);
            }

            if (!reader.TryReadCount8(NetProtocol.MaxPlayers, ShipSpawnBytes, out var shipCount))
            {
                return false;
            }

            for (var i = 0; i < shipCount; i++)
            {
                if (!TryReadObjectId(ref reader, out var id)
                    || !SessionCodec.TryReadPeerId(ref reader, out var peerId)
                    || !SessionCodec.TryReadAppearance(ref reader, out var colorId, out var styleId)
                    || !reader.TryReadVector2(out var position)
                    || !reader.TryReadFloat(out var rotation))
                {
                    return false;
                }

                layout.Ships.Add(new ShipSpawn(id, peerId, colorId, styleId, position, rotation));
            }

            if (!reader.TryReadCount8(PickupRules.PowerUpPoolSize, WireSize.Int, out var powerUpCount))
            {
                return false;
            }

            for (var i = 0; i < powerUpCount; i++)
            {
                if (!TryReadObjectId(ref reader, out var id))
                {
                    return false;
                }

                layout.PowerUpIds.Add(id);
            }

            if (!reader.TryReadUShort(out var lasers)
                || !reader.TryReadUShort(out var mines)
                || !reader.TryReadUShort(out var rockets))
            {
                return false;
            }

            var projectilePools = new ProjectilePoolSizes(lasers, mines, rockets);

            if (!projectilePools.FitsWithin(LargestPools))
            {
                return false;
            }

            layout.ProjectilePools = projectilePools;
            return HasUniqueIds(layout);
        }

        // --- Match starting -----------------------------------------------------

        /// <summary>Writes the final position of every asteroid and ship before the countdown.</summary>
        public static void WriteMatchStarting(
            ref MessageWriter writer,
            Dictionary<int, Asteroid>.ValueCollection asteroids,
            Dictionary<int, Ship>.ValueCollection ships)
        {
            writer.WriteCount16(asteroids.Count + ships.Count);

            foreach (var asteroid in asteroids)
            {
                WriteBody(ref writer, asteroid);
            }

            foreach (var ship in ships)
            {
                WriteBody(ref writer, ship);
            }
        }

        public static bool TryReadMatchStarting(ref MessageReader reader, List<BodyState> resets)
        {
            resets.Clear();

            if (!reader.TryReadCount16(WorldLayout.MaxAsteroids + NetProtocol.MaxPlayers, BodyBytes, out var count))
            {
                return false;
            }

            for (var i = 0; i < count; i++)
            {
                if (!TryReadBody(ref reader, out var body))
                {
                    return false;
                }

                resets.Add(body);
            }

            return true;
        }

        // --- World snapshot -----------------------------------------------------

        /// <summary>Writes a snapshot: the frame counter, every asteroid's body, then every ship's row.</summary>
        public static void WriteWorldSnapshot(
            ref MessageWriter writer,
            int frame,
            Dictionary<int, Asteroid>.ValueCollection asteroids,
            Dictionary<int, Ship>.ValueCollection ships)
        {
            writer.WriteInt(frame);
            writer.WriteCount16(asteroids.Count);

            foreach (var asteroid in asteroids)
            {
                WriteBody(ref writer, asteroid);
            }

            writer.WriteCount8(ships.Count);

            foreach (var ship in ships)
            {
                WriteShipState(ref writer, ship);
            }
        }

        public static bool TryReadWorldSnapshot(ref MessageReader reader, SnapshotBuffer snapshot)
        {
            if (!reader.TryReadInt(out var frame)
                || frame <= 0
                || !reader.TryReadCount16(WorldLayout.MaxAsteroids, BodyBytes, out var asteroidCount))
            {
                return false;
            }

            snapshot.Begin(frame);

            for (var i = 0; i < asteroidCount; i++)
            {
                if (!TryReadBody(ref reader, out var body))
                {
                    return false;
                }

                snapshot.Asteroids.Add(body);
            }

            if (!reader.TryReadCount8(NetProtocol.MaxPlayers, ShipStateMin, out var shipCount))
            {
                return false;
            }

            for (var i = 0; i < shipCount; i++)
            {
                if (!TryReadShipState(ref reader, snapshot, out var ship))
                {
                    return false;
                }

                snapshot.Ships.Add(ship);
            }

            return true;
        }

        // --- Projectiles --------------------------------------------------------

        public static void WriteProjectileSpawned(ref MessageWriter writer, Projectile projectile)
        {
            writer.WriteInt(projectile.UniqueId);
            writer.WriteByte((byte)projectile.ProjectileType);
            writer.WriteInt(projectile.OwnerId);
            writer.WriteVector2(projectile.Position);
            writer.WriteVector2(projectile.Velocity);
            writer.WriteFloat(projectile.Rotation);
            WriteShotSpec(ref writer, projectile.Spec);
        }

        public static bool TryReadProjectileSpawned(ref MessageReader reader, out ProjectileSpawn spawn)
        {
            spawn = default;

            if (!TryReadObjectId(ref reader, out var id)
                || !reader.TryReadByte(out var type)
                || type >= ProjectileTypeCount
                || !TryReadObjectId(ref reader, out var ownerId)
                || !reader.TryReadVector2(out var position)
                || !reader.TryReadVector2(out var velocity)
                || !reader.TryReadFloat(out var rotation)
                || !TryReadShotSpec(ref reader, out var spec))
            {
                return false;
            }

            spawn = new ProjectileSpawn(
                id,
                (ProjectileType)type,
                ownerId,
                new BodyState(id, position, velocity, rotation),
                spec);
            return true;
        }

        /// <summary>
        /// Writes the per-shot modifiers in the order of Godot's spec keys
        /// (<c>ds ss rs xs sp pc bn hm gs lr le c</c>), as the shot spec table of Godot
        /// NetRumble's protocol reference
        /// (https://github.com/microsoft/XBOX-Godot-NetRumble/blob/6db9e8e/docs/protocol.md) lists them.
        /// </summary>
        private static void WriteShotSpec(ref MessageWriter writer, ShotSpec spec)
        {
            writer.WriteFloat(spec.DamageScale);
            writer.WriteFloat(spec.SpeedScale);
            writer.WriteFloat(spec.RangeScale);
            writer.WriteFloat(spec.RadiusScale);
            writer.WriteFloat(spec.SplashRadius);
            writer.WriteByte((byte)Math.Clamp(spec.Pierce, 0, byte.MaxValue));
            writer.WriteByte((byte)Math.Clamp(spec.Bounces, 0, byte.MaxValue));
            writer.WriteFloat(spec.HomingRate);
            writer.WriteFloat(spec.SpriteScale);
            writer.WriteFloat(spec.LightRadius);
            writer.WriteFloat(spec.LightEnergy);
            writer.WriteByte(spec.ShotColor.R);
            writer.WriteByte(spec.ShotColor.G);
            writer.WriteByte(spec.ShotColor.B);
            writer.WriteByte(spec.ShotColor.A);
        }

        /// <summary>
        /// Reads a shot spec. The projectile clamps the values when it takes them
        /// (<see cref="ShotSpec.Sanitized"/>), so the host's shots and the received ones share
        /// one set of limits.
        /// </summary>
        private static bool TryReadShotSpec(ref MessageReader reader, out ShotSpec spec)
        {
            spec = ShotSpec.Default;

            if (!reader.TryReadFloat(out var damageScale)
                || !reader.TryReadFloat(out var speedScale)
                || !reader.TryReadFloat(out var rangeScale)
                || !reader.TryReadFloat(out var radiusScale)
                || !reader.TryReadFloat(out var splashRadius)
                || !reader.TryReadByte(out var pierce)
                || !reader.TryReadByte(out var bounces)
                || !reader.TryReadFloat(out var homingRate)
                || !reader.TryReadFloat(out var spriteScale)
                || !reader.TryReadFloat(out var lightRadius)
                || !reader.TryReadFloat(out var lightEnergy)
                || !reader.TryReadByte(out var red)
                || !reader.TryReadByte(out var green)
                || !reader.TryReadByte(out var blue)
                || !reader.TryReadByte(out var alpha))
            {
                return false;
            }

            spec = new ShotSpec(
                damageScale,
                speedScale,
                rangeScale,
                radiusScale,
                splashRadius,
                pierce,
                bounces,
                homingRate,
                spriteScale,
                lightRadius,
                lightEnergy,
                new RgbaColor(red, green, blue, alpha));

            return true;
        }

        /// <summary>
        /// Writes a detonation and at most <see cref="MaxDetonationHits"/> of its hits.
        /// Returns how many hits did not fit.
        /// </summary>
        public static int WriteProjectileDetonated(
            ref MessageWriter writer,
            int projectileId,
            ProjectileType projectileType,
            Vector2 position,
            IReadOnlyList<DetonationHit> hits)
        {
            var count = Math.Min(hits.Count, MaxDetonationHits);
            writer.WriteInt(projectileId);
            writer.WriteByte((byte)projectileType);
            writer.WriteVector2(position);
            writer.WriteCount16(count);

            for (var i = 0; i < count; i++)
            {
                var hit = hits[i];
                writer.WriteInt(hit.Id);
                writer.WriteFloat(hit.Health);
                writer.WriteFloat(hit.Shield);
                writer.WriteVector2(hit.Position);
                writer.WriteVector2(hit.Velocity);
                writer.WriteBool(hit.IsActive);
            }

            return hits.Count - count;
        }

        public static bool TryReadProjectileDetonated(
            ref MessageReader reader,
            out int projectileId,
            out ProjectileType projectileType,
            out Vector2 position,
            List<DetonationHit> hits)
        {
            hits.Clear();
            projectileType = default;
            position = Vector2.Zero;

            if (!TryReadObjectId(ref reader, out projectileId)
                || !reader.TryReadByte(out var rawProjectileType)
                || rawProjectileType >= ProjectileTypeCount
                || !reader.TryReadVector2(out position)
                || !reader.TryReadCount16(MaxDetonationHits, HitBytes, out var count))
            {
                return false;
            }

            projectileType = (ProjectileType)rawProjectileType;

            for (var i = 0; i < count; i++)
            {
                // A shield of -1 marks a body that is not a ship.
                if (!TryReadObjectId(ref reader, out var id)
                    || !reader.TryReadFloat(out var health)
                    || !reader.TryReadFloat(out var shield)
                    || shield < -1.0f
                    || !reader.TryReadVector2(out var hitPosition)
                    || !reader.TryReadVector2(out var hitVelocity)
                    || !reader.TryReadBool(out var isActive))
                {
                    return false;
                }

                hits.Add(new DetonationHit(id, health, shield, hitPosition, hitVelocity, isActive));
            }

            return true;
        }

        // --- Pickups ------------------------------------------------------------

        public static void WritePowerUpSpawned(ref MessageWriter writer, PowerUp powerUp)
        {
            writer.WriteInt(powerUp.UniqueId);
            writer.WriteByte((byte)powerUp.PowerUpType);
            writer.WriteVector2(powerUp.Position);
        }

        public static bool TryReadPowerUpSpawned(
            ref MessageReader reader,
            out int id,
            out PowerUpType powerUpType,
            out Vector2 position)
        {
            powerUpType = default;
            position = Vector2.Zero;

            if (!TryReadObjectId(ref reader, out id) || !TryReadPowerUpType(ref reader, out powerUpType))
            {
                return false;
            }

            return reader.TryReadVector2(out position);
        }

        public static void WritePowerUpCollected(
            ref MessageWriter writer,
            int id,
            int collectorId,
            PowerUpType powerUpType,
            Vector2 position)
        {
            writer.WriteInt(id);
            writer.WriteInt(collectorId);
            writer.WriteByte((byte)powerUpType);
            writer.WriteVector2(position);
        }

        public static bool TryReadPowerUpCollected(
            ref MessageReader reader,
            out int id,
            out int collectorId,
            out PowerUpType powerUpType,
            out Vector2 position)
        {
            collectorId = 0;
            powerUpType = default;
            position = Vector2.Zero;

            return TryReadObjectId(ref reader, out id)
                && TryReadObjectId(ref reader, out collectorId)
                && TryReadPowerUpType(ref reader, out powerUpType)
                && reader.TryReadVector2(out position);
        }

        private static bool TryReadPowerUpType(ref MessageReader reader, out PowerUpType powerUpType)
        {
            var ok = reader.TryReadByte(out var raw) && raw < PowerUpTypeCount;
            powerUpType = ok ? (PowerUpType)raw : default;
            return ok;
        }

        // --- Ships --------------------------------------------------------------

        public static void WriteShipSpawned(ref MessageWriter writer, int shipId, Vector2 position)
        {
            writer.WriteInt(shipId);
            writer.WriteVector2(position);
        }

        public static bool TryReadShipSpawned(ref MessageReader reader, out int shipId, out Vector2 position)
        {
            position = Vector2.Zero;
            return TryReadObjectId(ref reader, out shipId) && reader.TryReadVector2(out position);
        }

        public static void WriteShipDestroyed(ref MessageWriter writer, int shipId, Vector2 position)
        {
            writer.WriteInt(shipId);
            writer.WriteVector2(position);
        }

        public static bool TryReadShipDestroyed(ref MessageReader reader, out int shipId, out Vector2 position)
        {
            position = Vector2.Zero;
            return TryReadObjectId(ref reader, out shipId) && reader.TryReadVector2(out position);
        }

        // --- Effects ------------------------------------------------------------

        public static void WriteGameplayEvent(ref MessageWriter writer, GameplayEventType eventType, Vector2 position)
        {
            writer.WriteByte((byte)eventType);
            writer.WriteVector2(position);
        }

        public static bool TryReadGameplayEvent(
            ref MessageReader reader,
            out GameplayEventType eventType,
            out Vector2 position)
        {
            eventType = default;
            position = Vector2.Zero;

            if (!reader.TryReadByte(out var raw) || raw >= GameplayEventCount)
            {
                return false;
            }

            eventType = (GameplayEventType)raw;
            return reader.TryReadVector2(out position);
        }

        // --- Asteroid splits ----------------------------------------------------

        public static void WriteAsteroidSplit(
            ref MessageWriter writer,
            int parentId,
            Vector2 position,
            int creditedPeerId,
            IReadOnlyList<AsteroidFragment> fragments)
        {
            writer.WriteInt(parentId);
            writer.WriteVector2(position);
            writer.WriteInt(creditedPeerId);
            writer.WriteCount8(fragments.Count);

            for (var i = 0; i < fragments.Count; i++)
            {
                var fragment = fragments[i];
                WriteAsteroidRow(
                    ref writer,
                    fragment.Id,
                    fragment.Size,
                    fragment.Variation,
                    fragment.Position,
                    fragment.Velocity,
                    fragment.Rotation);
            }
        }

        public static bool TryReadAsteroidSplit(
            ref MessageReader reader,
            out int parentId,
            out Vector2 position,
            out int creditedPeerId,
            List<AsteroidFragment> fragments)
        {
            fragments.Clear();
            position = Vector2.Zero;
            creditedPeerId = -1;

            // The credited player is -1 when no player's shot broke the rock.
            if (!TryReadObjectId(ref reader, out parentId)
                || !reader.TryReadVector2(out position)
                || !reader.TryReadInt(out creditedPeerId)
                || (creditedPeerId != -1 && creditedPeerId <= 0)
                || !reader.TryReadCount8(WorldLayout.MaxAsteroids, AsteroidSpawnBytes, out var count))
            {
                return false;
            }

            for (var i = 0; i < count; i++)
            {
                if (!TryReadAsteroidRow(ref reader, out var row))
                {
                    return false;
                }

                fragments.Add(
                    new AsteroidFragment(row.Id, row.Size, row.Variation, row.Position, row.Velocity, row.Rotation));
            }

            return true;
        }

        // --- Input --------------------------------------------------------------

        public static void WriteShipInput(
            ref MessageWriter writer,
            int claimedPeerId,
            Vector2 movement,
            Vector2 fire,
            bool deployMine,
            int sequence)
        {
            writer.WriteInt(claimedPeerId);
            writer.WriteVector2(movement);
            writer.WriteVector2(fire);
            writer.WriteBool(deployMine);
            writer.WriteInt(sequence);
        }

        public static bool TryReadShipInput(ref MessageReader reader, out InputFrame frame)
        {
            frame = default;

            if (!SessionCodec.TryReadPeerId(ref reader, out var claimedPeerId)
                || !reader.TryReadVector2(out var movement)
                || !reader.TryReadVector2(out var fire)
                || !reader.TryReadBool(out var deployMine)
                || !reader.TryReadInt(out var sequence)
                || sequence <= 0)
            {
                return false;
            }

            frame = new InputFrame(claimedPeerId, movement, fire, deployMine, sequence);
            return true;
        }

        /// <summary>Reads an object id. Only the host gives out ids, and they start at 1.</summary>
        private static bool TryReadObjectId(ref MessageReader reader, out int id)
            => reader.TryReadInt(out id) && id > 0;

        /// <summary>
        /// Whether every object id in the layout is unique, and every ship belongs to a
        /// different player. The lists are short, so a pairwise check allocates nothing.
        /// </summary>
        private static bool HasUniqueIds(LayoutBuffer layout)
        {
            var total = layout.Asteroids.Count + layout.Ships.Count + layout.PowerUpIds.Count;

            for (var i = 0; i < total; i++)
            {
                var id = IdAt(layout, i);

                for (var j = i + 1; j < total; j++)
                {
                    if (IdAt(layout, j) == id)
                    {
                        return false;
                    }
                }
            }

            for (var i = 0; i < layout.Ships.Count; i++)
            {
                for (var j = i + 1; j < layout.Ships.Count; j++)
                {
                    if (layout.Ships[i].PeerId == layout.Ships[j].PeerId)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static int IdAt(LayoutBuffer layout, int index)
        {
            if (index < layout.Asteroids.Count)
            {
                return layout.Asteroids[index].Id;
            }

            index -= layout.Asteroids.Count;

            return index < layout.Ships.Count ? layout.Ships[index].Id : layout.PowerUpIds[index - layout.Ships.Count];
        }
    }
}
