// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/World.Replication.cs at ff49202 (MIT).
#nullable enable

using System;
using System.Collections.Generic;
using System.Numerics;
using NetRumble.Core.Net;
using NetRumble.Core.Net.Wire;
using NetRumble.Core.Objects;
using NetRumble.Core.Simulation;
using NetRumble.Core.Tuning;

namespace NetRumble.Core
{
    /// <summary>
    /// The replication half of <see cref="World"/>: the host's world messages, and a
    /// client's handling of them. Ported from the second half of <c>world.gd</c> and from
    /// <c>world_network_sync.gd</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The host owns the simulation. Its world announces the layout
    /// once, a snapshot 30 times a second, and every event that a later message cannot
    /// rebuild. A client's world builds itself from the layout, eases remote bodies toward
    /// the host's state, nudges its own ship, and takes damage, weapons and buffs as they
    /// arrive. Only the host gives out object ids; a client takes every id
    /// from the host's messages.
    /// </para>
    /// <para>
    /// A client checks a whole message before it applies any part of it, and it uses
    /// buffers and bodies made when the layout arrives, so a match allocates nothing.
    /// </para>
    /// </remarks>
    public sealed partial class World
    {
        private ReplicationLink? _replication;

        /// <summary>Connects this world to the online match network, before it is built.</summary>
        internal void AttachReplication(WorldChannel channel)
        {
            _replication = new ReplicationLink(channel);
            channel.Attach(this);
        }

        internal void DetachReplication()
        {
            _replication?.Channel.Detach(this);
            _replication = null;
        }

        // --- Host: outbound -----------------------------------------------------

        /// <summary>
        /// Host: sends a snapshot of every ship and asteroid. The match director calls it at
        /// <see cref="NetworkRates.WorldSnapshotsPerSecond"/>.
        /// </summary>
        internal void SendSnapshot()
        {
            if (_replication is null || !IsAuthority)
            {
                return;
            }

            var channel = _replication.Channel;
            var writer = channel.Begin(MessageType.WorldSnapshot);
            WorldCodec.WriteWorldSnapshot(ref writer, ++_replication.SnapshotFrame, _asteroids.Values, _ships.Values);
            channel.SendToPlayers(ref writer);
        }

        /// <summary>Host: announces that a ship reached zero health.</summary>
        internal void SendShipDestroyed(Ship ship)
        {
            if (_replication is null || !IsAuthority)
            {
                return;
            }

            var writer = _replication.Channel.Begin(MessageType.ShipDestroyed);
            WorldCodec.WriteShipDestroyed(ref writer, ship.UniqueId, ship.Position);
            _replication.Channel.SendToPlayers(ref writer);
            ShipDestroyedFactsSent++;
        }

        /// <summary>Host: announces a respawn at the point it chose.</summary>
        internal void SendShipSpawned(Ship ship, Vector2 spawnPoint)
        {
            if (_replication is null || !IsAuthority)
            {
                return;
            }

            var writer = _replication.Channel.Begin(MessageType.ShipSpawned);
            WorldCodec.WriteShipSpawned(ref writer, ship.UniqueId, spawnPoint);
            _replication.Channel.SendToPlayers(ref writer);
        }

        partial void ReplicateMatchLayout()
        {
            if (_replication is null || !IsAuthority)
            {
                return;
            }

            var channel = _replication.Channel;

            var layout = channel.Begin(MessageType.MatchCreated);
            WorldCodec.WriteMatchCreated(
                ref layout,
                WorldWidth,
                WorldHeight,
                _asteroids.Values,
                _ships.Values,
                _powerUps.Values,
                _projectilePools);
            channel.SendToPlayers(ref layout);

            var starting = channel.Begin(MessageType.MatchStarting);
            WorldCodec.WriteMatchStarting(ref starting, _asteroids.Values, _ships.Values);
            channel.SendToPlayers(ref starting);
        }

        partial void ReplicateProjectileSpawned(Projectile projectile)
        {
            if (_replication is null || !IsAuthority)
            {
                return;
            }

            var writer = _replication.Channel.Begin(MessageType.ProjectileSpawned);
            WorldCodec.WriteProjectileSpawned(ref writer, projectile);
            _replication.Channel.SendToPlayers(ref writer);
        }

        partial void ReplicateProjectileDetonated(
            Projectile projectile,
            Vector2 position,
            IReadOnlyList<DetonationHit> hits)
        {
            if (_replication is null || !IsAuthority)
            {
                return;
            }

            var channel = _replication.Channel;
            var writer = channel.Begin(MessageType.ProjectileDetonated);
            var leftOut = WorldCodec.WriteProjectileDetonated(
                ref writer,
                projectile.UniqueId,
                projectile.ProjectileType,
                position,
                hits);
            channel.SendToPlayers(ref writer);

            if (leftOut > 0)
            {
                channel.ReportTrimmed(MessageType.ProjectileDetonated, leftOut);
            }
        }

        partial void ReplicatePowerUpSpawned(PowerUp powerUp)
        {
            if (_replication is null || !IsAuthority)
            {
                return;
            }

            var writer = _replication.Channel.Begin(MessageType.PowerUpSpawned);
            WorldCodec.WritePowerUpSpawned(ref writer, powerUp);
            _replication.Channel.SendToPlayers(ref writer);
        }

        partial void ReplicatePowerUpCollected(PowerUp powerUp, Ship collector, Vector2 position)
        {
            if (_replication is null || !IsAuthority)
            {
                return;
            }

            var writer = _replication.Channel.Begin(MessageType.PowerUpCollected);
            WorldCodec.WritePowerUpCollected(
                ref writer,
                powerUp.UniqueId,
                collector.UniqueId,
                powerUp.PowerUpType,
                position);
            _replication.Channel.SendToPlayers(ref writer);
        }

        partial void ReplicateAsteroidSplit(
            int parentId,
            Vector2 position,
            int creditedPeerId,
            IReadOnlyList<AsteroidFragment> fragments)
        {
            if (_replication is null || !IsAuthority)
            {
                return;
            }

            var writer = _replication.Channel.Begin(MessageType.AsteroidSplit);
            WorldCodec.WriteAsteroidSplit(ref writer, parentId, position, creditedPeerId, fragments);
            _replication.Channel.SendToPlayers(ref writer);
        }

        partial void ReplicateGameplayEvent(GameplayEventType eventType, Vector2 position)
        {
            if (_replication is null || !IsAuthority || HasReliableEffectFact(eventType))
            {
                return;
            }

            var writer = _replication.Channel.Begin(MessageType.GameplayEvent);
            WorldCodec.WriteGameplayEvent(ref writer, eventType, position);
            _replication.Channel.SendToPlayers(ref writer);
        }

        // --- Client: outbound input ---------------------------------------------

        /// <summary>
        /// Client: sends the local ship's input to the host at <see cref="NetworkRates.InputSendsPerSecond"/>,
        /// and at once on the step a mine is laid, as Godot does.
        /// </summary>
        /// <remarks>
        /// The whole input goes every time, not only its changes, because the channel drops
        /// messages. Each packet names this player and carries a rising sequence number, so
        /// the host drops old packets and packets that the transport gave the wrong sender.
        /// </remarks>
        partial void ReplicateLocalInput(float delta)
        {
            if (_replication is null || IsAuthority || LocalShip is null)
            {
                return;
            }

            var link = _replication;
            var interval = 1.0f / NetworkRates.InputSendsPerSecond;
            link.InputSendTimer += delta;

            var due = link.InputSendTimer >= interval;
            var input = LocalShip.ShipInput;

            if (due || input.DeployMinePressed)
            {
                var writer = link.Channel.Begin(MessageType.ShipInput);
                WorldCodec.WriteShipInput(
                    ref writer,
                    _localPeerId,
                    input.MovementDirection,
                    input.FireDirection,
                    input.DeployMinePressed,
                    ++link.InputSequence);
                link.Channel.SendToHost(ref writer);
            }

            if (due)
            {
                // The remainder carries over, so the rate does not collapse to a divisor of
                // the step rate. The clamp stops a long frame from queuing a burst.
                link.InputSendTimer = MathF.Min(link.InputSendTimer - interval, interval);
            }
        }

        // --- Client: inbound ----------------------------------------------------

        /// <summary>
        /// Client: applies one world message from the host. Returns false when the message is
        /// malformed; nothing of it is applied then.
        /// </summary>
        internal bool ReceiveWorldMessage(MessageType type, ReadOnlySpan<byte> payload)
        {
            if (_replication is null || IsAuthority)
            {
                return true;
            }

            var reader = new MessageReader(payload);

            if (type == MessageType.MatchCreated)
            {
                return ReceiveMatchCreated(ref reader);
            }

            // Anything that arrives before the layout addresses bodies that do not exist
            // here yet, and the layout resets them anyway.
            if (!IsBuilt)
            {
                return true;
            }

            return type switch
            {
                MessageType.MatchStarting => ReceiveMatchStarting(ref reader),
                MessageType.WorldSnapshot => ReceiveWorldSnapshot(ref reader),
                MessageType.ProjectileSpawned => ReceiveProjectileSpawned(ref reader),
                MessageType.ProjectileDetonated => ReceiveProjectileDetonated(ref reader),
                MessageType.PowerUpSpawned => ReceivePowerUpSpawned(ref reader),
                MessageType.PowerUpCollected => ReceivePowerUpCollected(ref reader),
                MessageType.ShipSpawned => ReceiveShipSpawned(ref reader),
                MessageType.ShipDestroyed => ReceiveShipDestroyed(ref reader),
                MessageType.GameplayEvent => ReceiveGameplayEventMessage(ref reader),
                MessageType.AsteroidSplit => ReceiveAsteroidSplit(ref reader),
                _ => false,
            };
        }

        /// <summary>
        /// Builds this client's bodies from the host's layout. A second layout changes
        /// nothing, because the host announces the world once.
        /// </summary>
        private bool ReceiveMatchCreated(ref MessageReader reader)
        {
            var layout = _replication!.Layout;

            if (!WorldCodec.TryReadMatchCreated(ref reader, layout)
                || !reader.IsFullyConsumed
                || !IsHostWorldSize(layout.Width, layout.Height))
            {
                return false;
            }

            if (!IsBuilt)
            {
                BuildFromLayout(layout);
            }

            return true;
        }

        private void BuildFromLayout(LayoutBuffer layout)
        {
            WorldWidth = layout.Width;
            WorldHeight = layout.Height;
            ReserveStorage(layout.Ships.Count, layout.ProjectilePools);

            foreach (var spawn in layout.Asteroids)
            {
                if (_freeAsteroids.Count == 0)
                {
                    break;
                }

                var asteroid = _freeAsteroids.Pop();
                asteroid.SetupNetworked(spawn.Id, spawn.Size, spawn.Variation);
                asteroid.Teleport(spawn.Position, spawn.Rotation);
                asteroid.Velocity = spawn.Velocity;
                asteroid.IsActive = true;
                asteroid.SimulationRunning = _simulationRunning;
                _asteroids[asteroid.UniqueId] = asteroid;
                _gameObjects[asteroid.UniqueId] = asteroid;
            }

            foreach (var spawn in layout.Ships)
            {
                var ship = new Ship();
                ship.SetWorld(this);
                ship.SetupNetworked(spawn.Id, spawn.PeerId, spawn.ColorId, spawn.StyleId);
                ship.Teleport(spawn.Position, spawn.Rotation);
                ship.SimulationRunning = _simulationRunning;
                _ships[ship.UniqueId] = ship;
                _shipsByPeer[ship.OwnerPeerId] = ship;
                _gameObjects[ship.UniqueId] = ship;
            }

            foreach (var id in layout.PowerUpIds)
            {
                var powerUp = new PowerUp();
                powerUp.SetWorld(this);
                powerUp.Setup(id, PowerUpType.DoubleLaser);
                powerUp.IsActive = false;
                powerUp.SimulationRunning = _simulationRunning;
                _powerUps[id] = powerUp;
                _gameObjects[id] = powerUp;
                _freePowerUps.Add(powerUp);
            }

            _replication!.FillProjectileReserve(this, layout.ProjectilePools);
            BindLocalShip();

            foreach (var obj in _gameObjects.Values)
            {
                obj.Start();
            }

            if (LocalShip is not null)
            {
                LocalShipChanged?.Invoke(LocalShip);
            }
        }

        private bool ReceiveMatchStarting(ref MessageReader reader)
        {
            var resets = _replication!.Resets;

            if (!WorldCodec.TryReadMatchStarting(ref reader, resets) || !reader.IsFullyConsumed)
            {
                return false;
            }

            foreach (var reset in resets)
            {
                if (_gameObjects.TryGetValue(reset.Id, out var obj))
                {
                    obj.IsActive = true;
                    obj.Teleport(reset.Position, reset.Rotation);
                    obj.Velocity = reset.Velocity;
                }
            }

            return true;
        }

        /// <summary>
        /// Applies a snapshot that is newer than the last one. Older frames are dropped,
        /// because applying one would drag every body back.
        /// </summary>
        private bool ReceiveWorldSnapshot(ref MessageReader reader)
        {
            var link = _replication!;
            var snapshot = link.Snapshot;

            if (!WorldCodec.TryReadWorldSnapshot(ref reader, snapshot) || !reader.IsFullyConsumed)
            {
                return false;
            }

            if (snapshot.Frame <= link.LastSnapshotFrame)
            {
                return true;
            }

            link.LastSnapshotFrame = snapshot.Frame;
            var localId = LocalShip?.UniqueId ?? -1;

            foreach (var body in snapshot.Asteroids)
            {
                ApplySnapshotBody(body, localId);
            }

            foreach (var row in snapshot.Ships)
            {
                ApplySnapshotBody(row.Body, localId);

                if (!_ships.TryGetValue(row.Body.Id, out var ship))
                {
                    continue;
                }

                // Damage is the host's for every ship, this player's too, so health and
                // shield are taken as they are. Set directly rather than through
                // ApplyAuthoritativeDamageState, which restarts the shield's recharge delay
                // and would hold it open at 30 Hz.
                ship.Health = row.Health;
                ship.Shield = row.Shield;
                ship.ApplyWeaponSnapshot(row.Weapon, row.WeaponAmmo);
                ship.ApplyBuffState(row.BuffMask, snapshot.BuffTimesOf(row));
            }

            return true;
        }

        /// <summary>
        /// Eases a remote body toward the host's state; the rest of the error closes by dead
        /// reckoning between snapshots. The local ship is nudged instead.
        /// </summary>
        private void ApplySnapshotBody(in BodyState body, int localId)
        {
            if (!_gameObjects.TryGetValue(body.Id, out var obj))
            {
                return;
            }

            if (body.Id == localId)
            {
                ReconcileLocalShip(body.Position, body.Velocity, body.Rotation);
                return;
            }

            obj.Velocity = body.Velocity;
            obj.Teleport(
                Vector2.Lerp(obj.Position, body.Position, SnapshotSmoothing.SnapshotLerp),
                LerpAngle(obj.Rotation, body.Rotation, SnapshotSmoothing.SnapshotLerp));
        }

        /// <summary>
        /// Nudges the predicted local ship toward the host's copy, as Godot does.
        /// </summary>
        /// <remarks>
        /// The player watches their own prediction, so the correction is gentle. Past
        /// <see cref="SnapshotSmoothing.LocalSnapshotSnapDistancePixels"/> the prediction has gone too far to
        /// close smoothly, and the host's state is taken outright. The facing is left to the
        /// stick until it drifts past <see cref="SnapshotSmoothing.LocalSnapshotRotationToleranceRadians"/>.
        /// </remarks>
        private void ReconcileLocalShip(Vector2 targetPosition, Vector2 targetVelocity, float targetRotation)
        {
            var ship = LocalShip;

            if (ship is null)
            {
                return;
            }

            if (Vector2.Distance(ship.Position, targetPosition) > SnapshotSmoothing.LocalSnapshotSnapDistancePixels)
            {
                ship.Teleport(targetPosition, targetRotation);
                ship.Velocity = targetVelocity;
                return;
            }

            ship.Velocity = Vector2.Lerp(ship.Velocity, targetVelocity, SnapshotSmoothing.LocalSnapshotLerp);

            var rotation = ship.Rotation;

            if (MathF.Abs(AngleDifference(ship.Rotation, targetRotation))
                > SnapshotSmoothing.LocalSnapshotRotationToleranceRadians)
            {
                rotation = LerpAngle(ship.Rotation, targetRotation, SnapshotSmoothing.LocalSnapshotLerp);
            }

            ship.Teleport(Vector2.Lerp(ship.Position, targetPosition, SnapshotSmoothing.LocalSnapshotLerp), rotation);
        }

        private bool ReceiveProjectileSpawned(ref MessageReader reader)
        {
            if (!WorldCodec.TryReadProjectileSpawned(ref reader, out var spawn) || !reader.IsFullyConsumed)
            {
                return false;
            }

            var projectile = ClaimProjectileBody(spawn.Id, spawn.ProjectileType);

            if (projectile is null)
            {
                return false;
            }

            projectile.ActivateFromAuthority(
                spawn.OwnerId,
                spawn.Body.Position,
                spawn.Body.Velocity,
                spawn.Body.Rotation,
                spawn.Spec);
            _activeProjectiles[spawn.Id] = projectile;
            return true;
        }

        /// <summary>
        /// The client body for a host projectile id. The host reuses each pooled body under
        /// the same id, so the first spawn of an id takes a body from the reserve and keeps
        /// it. The reserve holds as many bodies of each kind as the host's pool, so a real
        /// host never runs it dry. An id that names another kind of body, or a reserve that
        /// ran dry, is refused.
        /// </summary>
        private Projectile? ClaimProjectileBody(int id, ProjectileType projectileType)
        {
            if (_gameObjects.TryGetValue(id, out var existing))
            {
                return existing is Projectile projectile && projectile.ProjectileType == projectileType
                    ? projectile
                    : null;
            }

            var body = _replication!.TakeReserveBody(projectileType);

            if (body is null)
            {
                return null;
            }

            body.UniqueId = id;
            _gameObjects[id] = body;
            return body;
        }

        private bool ReceiveProjectileDetonated(ref MessageReader reader)
        {
            var hits = _replication!.Hits;

            if (!WorldCodec.TryReadProjectileDetonated(
                ref reader,
                out var id,
                out var projectileType,
                out var position,
                hits)
                || !reader.IsFullyConsumed)
            {
                return false;
            }

            if (projectileType == ProjectileType.Rocket)
            {
                RaiseGameplayEvent(GameplayEventType.RocketDetonated, position, GameplayEventSource.Fact);
            }
            else if (projectileType == ProjectileType.Mine)
            {
                RaiseGameplayEvent(GameplayEventType.MineDetonated, position, GameplayEventSource.Fact);
            }

            if (_gameObjects.TryGetValue(id, out var obj) && obj is Projectile projectile)
            {
                projectile.DeactivateFromAuthority(position);
            }

            ApplyProjectileDetonationResults(hits);
            return true;
        }

        private bool ReceivePowerUpSpawned(ref MessageReader reader)
        {
            if (!WorldCodec.TryReadPowerUpSpawned(ref reader, out var id, out var powerUpType, out var position)
                || !reader.IsFullyConsumed
                || !_powerUps.TryGetValue(id, out var powerUp))
            {
                return false;
            }

            // The bodies are pooled and generic, so the host's choice of pickup arrives with
            // each spawn.
            powerUp.AssignType(powerUpType);
            powerUp.Teleport(position);
            powerUp.IsActive = true;
            powerUp.Start();
            _activePowerUps[id] = powerUp;
            _freePowerUps.Remove(powerUp);
            RaiseGameplayEvent(GameplayEventType.PowerUpSpawned, position, GameplayEventSource.Fact);
            return true;
        }

        private bool ReceivePowerUpCollected(ref MessageReader reader)
        {
            if (!WorldCodec.TryReadPowerUpCollected(
                ref reader,
                out var id,
                out var collectorId,
                out var powerUpType,
                out var position)
                || !reader.IsFullyConsumed)
            {
                return false;
            }

            if (_powerUps.TryGetValue(id, out var powerUp))
            {
                RetirePowerUp(powerUp);
            }

            var collector = GetShipById(collectorId);

            // The message's pickup decides what the collector gets, not the body's last type:
            // a client that lost a spawn still holds the body's older type.
            if (collector is not null)
            {
                ApplyPickup(PickupLibrary.Get(powerUpType), collector);
            }

            RaiseLocalPowerUpCollected(collector, powerUpType);
            RaiseGameplayEvent(PickupEvent(PickupLibrary.Get(powerUpType)), position, GameplayEventSource.Fact);
            return true;
        }

        private bool ReceiveShipSpawned(ref MessageReader reader)
        {
            if (!WorldCodec.TryReadShipSpawned(ref reader, out var shipId, out var position) || !reader.IsFullyConsumed)
            {
                return false;
            }

            var ship = GetShipById(shipId);

            if (ship is not null)
            {
                RespawnShip(ship, position);
            }

            return true;
        }

        private bool ReceiveShipDestroyed(ref MessageReader reader)
        {
            if (!WorldCodec.TryReadShipDestroyed(ref reader, out var shipId, out var position)
                || !reader.IsFullyConsumed)
            {
                return false;
            }

            ShipDestroyedFactsReceived++;
            RaiseGameplayEvent(GameplayEventType.ShipDestroyed, position, GameplayEventSource.Fact);

            if (GetShipById(shipId) is { } ship)
            {
                RaiseLocalShipDestroyed(ship);
                ship.Die();
            }

            return true;
        }

        private bool ReceiveGameplayEventMessage(ref MessageReader reader)
        {
            if (!IsAuthority)
            {
                ReceivedGameplayEventMessages++;

                if (_gameplayEventDropRule.ShouldDrop(ReceivedGameplayEventMessages))
                {
                    DroppedGameplayEventMessages++;
                    return true;
                }
            }

            return ReceiveGameplayEvent(ref reader);
        }

        private bool ReceiveGameplayEvent(ref MessageReader reader)
        {
            if (!WorldCodec.TryReadGameplayEvent(ref reader, out var eventType, out var position)
                || !reader.IsFullyConsumed)
            {
                return false;
            }

            if (!HasReliableEffectFact(eventType))
            {
                RaiseGameplayEvent(eventType, position, GameplayEventSource.Event);
            }

            return true;
        }

        /// <summary>
        /// Replays a split exactly as the host rolled it. Its reliable fact plays the impact once.
        /// </summary>
        private bool ReceiveAsteroidSplit(ref MessageReader reader)
        {
            var fragments = _replication!.Fragments;

            if (!WorldCodec.TryReadAsteroidSplit(
                ref reader,
                out var parentId,
                out var position,
                out var creditedPeerId,
                fragments)
                || !reader.IsFullyConsumed)
            {
                return false;
            }

            if (_asteroids.TryGetValue(parentId, out var parent))
            {
                RemoveObject(parent);
            }

            foreach (var fragment in fragments)
            {
                SpawnAsteroidFragment(fragment);
            }

            RaiseGameplayEvent(GameplayEventType.AsteroidImpact, position, GameplayEventSource.Fact);
            NoteAsteroidDestroyed(creditedPeerId);
            return true;
        }

        private static bool HasReliableEffectFact(GameplayEventType eventType)
            => eventType is GameplayEventType.ShipDestroyed
                or GameplayEventType.MineDetonated
                or GameplayEventType.RocketDetonated
                or GameplayEventType.PowerUpSpawned
                or GameplayEventType.PowerUpCollected
                or GameplayEventType.BuffCollected
                or GameplayEventType.RestoreCollected;

        /// <summary>
        /// Whether a world size from the wire is the size that every host uses: the
        /// <see cref="WorldLayout"/> size, which <see cref="ServerInitialize"/> sets and every peer
        /// shares. A client refuses any other size, because the size also sets how many
        /// buckets its collision grid makes.
        /// </summary>
        private static bool IsHostWorldSize(int width, int height)
            => width == WorldLayout.WorldWidthPixels && height == WorldLayout.WorldHeightPixels;

        // --- Angle helpers ------------------------------------------------------

        /// <summary>
        /// Shortest signed angle from <paramref name="from"/> to <paramref name="to"/>, as
        /// Godot's <c>angle_difference</c>.
        /// </summary>
        private static float AngleDifference(float from, float to)
        {
            var difference = (to - from) % CoreMath.Tau;
            return ((2.0f * difference) % CoreMath.Tau) - difference;
        }

        /// <summary>Interpolates between two angles the short way round, as Godot's <c>lerp_angle</c>.</summary>
        private static float LerpAngle(float from, float to, float weight)
            => from + (AngleDifference(from, to) * weight);

        /// <summary>
        /// Everything this world keeps for replication. Only an online world has one, so an
        /// offline match carries none of it.
        /// </summary>
        private sealed class ReplicationLink
        {
            private readonly Dictionary<ProjectileType, Stack<Projectile>> _projectileReserve =
                new Dictionary<ProjectileType, Stack<Projectile>>
                {
                    [ProjectileType.Laser] = new Stack<Projectile>(),
                    [ProjectileType.Mine] = new Stack<Projectile>(),
                    [ProjectileType.Rocket] = new Stack<Projectile>(),
                };

            public ReplicationLink(WorldChannel channel) => Channel = channel;

            public WorldChannel Channel { get; }

            public LayoutBuffer Layout { get; } = new LayoutBuffer();

            public SnapshotBuffer Snapshot { get; } = new SnapshotBuffer();

            public List<BodyState> Resets { get; } =
                new List<BodyState>(WorldLayout.MaxAsteroids + NetProtocol.MaxPlayers);

            public List<DetonationHit> Hits { get; } = new List<DetonationHit>(WorldCodec.MaxDetonationHits);

            public List<AsteroidFragment> Fragments { get; } = new List<AsteroidFragment>(WorldLayout.MaxAsteroids);

            /// <summary>Host: the frame counter of the last snapshot sent.</summary>
            public int SnapshotFrame { get; set; }

            /// <summary>Client: the newest snapshot frame applied.</summary>
            public int LastSnapshotFrame { get; set; }

            /// <summary>Client: the sequence number of the last input sent.</summary>
            public int InputSequence { get; set; }

            /// <summary>Client: time gathered toward the next input send.</summary>
            public float InputSendTimer { get; set; }

            /// <summary>
            /// Client: makes one body for each body in the host's projectile pools, once, when
            /// the layout arrives. The host keeps its pools whole for the match, so the reserve
            /// covers every projectile id that the host can use, also after a player leaves.
            /// </summary>
            public void FillProjectileReserve(World world, ProjectilePoolSizes hostPools)
            {
                Fill(world, ProjectileType.Laser, hostPools.Lasers);
                Fill(world, ProjectileType.Mine, hostPools.Mines);
                Fill(world, ProjectileType.Rocket, hostPools.Rockets);
            }

            public Projectile? TakeReserveBody(ProjectileType projectileType)
                => _projectileReserve.TryGetValue(projectileType, out var reserve) && reserve.Count > 0
                    ? reserve.Pop()
                    : null;

            private void Fill(World world, ProjectileType projectileType, int count)
            {
                var reserve = _projectileReserve[projectileType];

                for (var i = reserve.Count; i < count; i++)
                {
                    reserve.Push(world.CreateProjectileBody(projectileType));
                }
            }
        }
    }
}
