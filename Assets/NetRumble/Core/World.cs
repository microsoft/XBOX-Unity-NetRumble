// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/World.cs at ff49202 (MIT).
// Ported from Godot NetRumble world.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Numerics;
using NetRumble.Core.Ai;
using NetRumble.Core.Collections;
using NetRumble.Core.Diagnostics;
using NetRumble.Core.Objects;
using NetRumble.Core.Simulation;
using NetRumble.Core.Tuning;

namespace NetRumble.Core
{
    public enum GameplayEventSource : byte
    {
        Local,
        Fact,
        Event,
    }

    /// <summary>
    /// The simulation, ported from <c>scripts/gameplay/world.gd</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Owns every entity, the object pools, the object ids, spawn selection, explosion damage
    /// and power-up rotation. Match flow (scoring, respawn queues, phase transitions) belongs
    /// to the <see cref="MatchDirector"/>, and the world only reports what happened.
    /// </para>
    /// <para>
    /// <b>Replication seam.</b> The world never talks to a network. At each point where the
    /// authority must tell clients something, it calls a partial method.
    /// <c>World.Replication.cs</c> implements these methods and sends the messages. In an
    /// offline match, each method returns at once, because the world has no network channel.
    /// </para>
    /// <para>
    /// <b>Allocation.</b> Pools and reusable buffers keep a simulation step from allocating
    /// once the match has warmed up. Lists handed to a replication method are valid only
    /// during that call.
    /// </para>
    /// </remarks>
    public sealed partial class World
    {
        /// <summary>
        /// Dead zone around the local ship inside which the cursor produces no aim direction.
        /// Without it, a cursor resting on the ship normalises a near-zero vector and the
        /// shots spray in whatever direction the last sub-pixel of jitter pointed.
        /// </summary>
        public const float MouseAimDeadZone = 12.0f;

        /// <summary>
        /// The most shots one volley can fire: the largest weapon volley plus the MultiShot
        /// buff's extra shots (<see cref="CreateProjectiles"/>).
        /// </summary>
        internal static readonly int MaxShotsPerVolley =
            Math.Max(WeaponLibrary.LargestShotCount + Ship.MultiShotExtraShots, 1);

        // The tables below get their room before play: at construction when a constant bounds
        // them, in ReserveStorage when the ships and the projectile pools do, or by being
        // filled at setup. A match then adds to them without allocating.
        private readonly Dictionary<int, GameObject> _gameObjects = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, Ship> _ships = new Dictionary<int, Ship>();
        private readonly Dictionary<int, Asteroid> _asteroids = new Dictionary<int, Asteroid>(WorldLayout.MaxAsteroids);

        /// <summary>
        /// The pickup pool, keyed by body id. Which of the thirty-two pickups each body
        /// represents is decided at spawn time, so the pool is sized by how many may be live
        /// at once.
        /// </summary>
        private readonly Dictionary<int, PowerUp> _powerUps = new Dictionary<int, PowerUp>(PickupRules.PowerUpPoolSize);

        /// <summary>Pool bodies currently on the field, keyed by id.</summary>
        private readonly Dictionary<int, PowerUp> _activePowerUps =
            new Dictionary<int, PowerUp>(PickupRules.PowerUpPoolSize);

        /// <summary>Pool bodies available to be spawned.</summary>
        private readonly List<PowerUp> _freePowerUps = new List<PowerUp>(PickupRules.PowerUpPoolSize);
        private readonly Dictionary<int, Projectile> _activeProjectiles = new Dictionary<int, Projectile>();
        private readonly Dictionary<int, Ship> _shipsByPeer = new Dictionary<int, Ship>();
        private readonly Dictionary<ProjectileType, Queue<Projectile>> _projectileCaches =
            new Dictionary<ProjectileType, Queue<Projectile>>
            {
                [ProjectileType.Laser] = new Queue<Projectile>(),
                [ProjectileType.Mine] = new Queue<Projectile>(),
                [ProjectileType.Rocket] = new Queue<Projectile>(),
            };

        /// <summary>
        /// Authority: the size of each projectile pool, set once at setup. A player who leaves
        /// keeps their share, because the authority goes on reusing every pooled body, and the
        /// layout tells the clients these sizes.
        /// </summary>
        private ProjectilePoolSizes _projectilePools;

        /// <summary>
        /// Asteroid bodies not in play. A split takes its fragments from here and a broken
        /// rock goes back, so splitting allocates nothing. The cap on live asteroids sizes it.
        /// </summary>
        private readonly Stack<Asteroid> _freeAsteroids = new Stack<Asteroid>(WorldLayout.MaxAsteroids);

        private readonly List<MineProjectile> _pendingMineDetonations = new List<MineProjectile>();
        private readonly HashSet<int> _announcedDeaths = new HashSet<int>();
        private readonly List<GameObject> _stepBuffer = new List<GameObject>();
        private readonly List<Asteroid> _splitBuffer = new List<Asteroid>(WorldLayout.MaxAsteroids);
        private readonly List<Ship> _destroyedShipBuffer = new List<Ship>();
        private readonly List<Projectile> _volleyBuffer = new List<Projectile>(MaxShotsPerVolley);

        /// <summary>The fragments of one split. The asteroid cap bounds them.</summary>
        private readonly List<AsteroidFragment> _fragmentBuffer = new List<AsteroidFragment>(WorldLayout.MaxAsteroids);
        private readonly List<int> _ownedProjectileIds = new List<int>();

        /// <summary>
        /// Explosion work can nest - a blast destroys a rocket, which blasts in turn - so each
        /// explosion rents its lists rather than sharing one.
        /// </summary>
        private readonly ListPool<ExplosionTarget> _explosionTargetPool = new ListPool<ExplosionTarget>();
        private readonly ListPool<DetonationHit> _detonationHitPool = new ListPool<DetonationHit>();

        // The sort orders, each made once here so that a sort allocates nothing (UniqueIdOrder).
        private readonly Comparison<Ship> _shipOrder = UniqueIdOrder.Instance.Compare;
        private readonly Comparison<Asteroid> _asteroidOrder = UniqueIdOrder.Instance.Compare;
        private readonly Comparison<ExplosionTarget> _targetOrder = ExplosionTargetOrder.Instance.Compare;

        /// <summary>
        /// Ship unique id -> AI driver, for every NPC opponent. Authority-side only, and in
        /// practice only offline: bots are a practice-mode feature.
        /// </summary>
        private readonly Dictionary<int, BotController> _botControllers = new Dictionary<int, BotController>();

        private readonly Random _random;
        private readonly IMatchDiagnostics _diagnostics;
        private readonly GameplayEventDropRule _gameplayEventDropRule;

        private List<PlayerState> _players = new List<PlayerState>();
        private CircleCollisionWorld? _collision;
        private float _powerUpSpawnTimer;
        private bool _processingMineDetonations;
        private bool _simulationRunning;
        private int _localPeerId = MatchPeers.HostPeerId;

        /// <summary>
        /// The last object id handed out. Ids are allocated by the authority and replicated,
        /// so a new world starts again at 1 and nothing outside it shares the counter.
        /// </summary>
        private int _lastObjectId;

        /// <summary>Creates an empty world.</summary>
        /// <param name="randomSeed">
        /// Seed for every random roll of the match. The caller chooses it - from the
        /// platform clock for normal play, or a fixed value for a repeatable run - so the
        /// world itself never reads a clock.
        /// </param>
        /// <param name="diagnostics">Where the world leaves its breadcrumbs.</param>
        public World(
            int randomSeed,
            IMatchDiagnostics diagnostics,
            GameplayEventDropRule gameplayEventDropRule = default)
        {
            _random = new Random(randomSeed);
            _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
            _gameplayEventDropRule = gameplayEventDropRule;

            for (var i = 0; i < WorldLayout.MaxAsteroids; i++)
            {
                var asteroid = new Asteroid();
                asteroid.SetWorld(this);
                asteroid.IsActive = false;
                _freeAsteroids.Push(asteroid);
            }
        }

        /// <summary>Raised when an effect plays, with its source.</summary>
        public event Action<GameplayEventType, Vector2, GameplayEventSource>? GameplayEvent;

        /// <summary>Raised when the local player's ship changes.</summary>
        public event Action<Ship?>? LocalShipChanged;

        /// <summary>
        /// Raised when a ship's health reaches zero, with the killer's peer id or -1. The
        /// match director owns the response; the world only reports it.
        /// </summary>
        public event Action<Ship, int>? ShipDestroyed;

        /// <summary>
        /// Raised on <i>every</i> peer when the local player's ship fires its primary weapon,
        /// for the achievement layer.
        /// </summary>
        public event Action<WeaponType>? LocalWeaponFired;

        /// <summary>
        /// Raised on <i>every</i> peer when the local player's ship collects a pickup, carrying
        /// the pickup that was taken.
        /// </summary>
        public event Action<PowerUpType>? LocalPowerUpCollected;

        /// <summary>
        /// Raised on <i>every</i> peer when an asteroid the local player shot breaks apart.
        /// </summary>
        public event Action? LocalAsteroidDestroyed;

        /// <summary>
        /// Raised on <i>every</i> peer when the local player's ship is destroyed, for the achievement layer: on the
        /// authority as it finds the death, and on a client as the host's message of the death arrives.
        /// </summary>
        public event Action? LocalShipDestroyed;

        public bool IsAuthority { get; private set; }

        public int ShipDestroyedFactsSent { get; private set; }

        public int ShipDestroyedFactsReceived { get; private set; }

        public int ReceivedGameplayEventMessages { get; private set; }

        public int DroppedGameplayEventMessages { get; private set; }

        public Ship? LocalShip { get; private set; }

        public int WorldWidth { get; private set; }

        public int WorldHeight { get; private set; }

        /// <summary>Every simulated entity, keyed by replication id.</summary>
        public IReadOnlyDictionary<int, GameObject> GameObjects => _gameObjects;

        public IReadOnlyDictionary<int, Ship> Ships => _ships;

        public IReadOnlyDictionary<int, Asteroid> Asteroids => _asteroids;

        public IReadOnlyDictionary<int, Projectile> ActiveProjectiles => _activeProjectiles;

        /// <summary>True once the world has been laid out and is safe to simulate.</summary>
        public bool IsBuilt => _collision is not null;

        /// <summary>
        /// Normalised (0..1) Power-Up Frequency, driving both the drop interval and how many
        /// pickups may be live at once. A host-side setting, read fresh at every drop, so the
        /// pause menu can change it during a match.
        /// </summary>
        public float PowerUpFrequency { get; set; } = ProfileDefaults.DefaultPowerUpFrequency;

        /// <summary>Pickups currently uncollected on the field.</summary>
        public int ActivePowerUpCount => _activePowerUps.Count;

        /// <summary>The pickups currently on the field, for the renderer.</summary>
        public IReadOnlyCollection<PowerUp> ActivePowerUps => _activePowerUps.Values;

        // The four views below are read-only. A foreach over an interface type puts its
        // enumerator on the heap, so per-step code and the Unity renderer use these
        // views, which a foreach walks without allocating.

        /// <summary>The ships, enumerable without allocating, for per-step code and the renderer.</summary>
        public Dictionary<int, Ship>.ValueCollection ShipValues => _ships.Values;

        /// <summary>The asteroids, enumerable without allocating, for per-step code and the renderer.</summary>
        public Dictionary<int, Asteroid>.ValueCollection AsteroidValues => _asteroids.Values;

        /// <summary>The projectiles in play, enumerable without allocating, for the renderer.</summary>
        public Dictionary<int, Projectile>.ValueCollection ActiveProjectileValues => _activeProjectiles.Values;

        /// <summary>The pickups on the field, enumerable without allocating, for the renderer.</summary>
        public Dictionary<int, PowerUp>.ValueCollection ActivePowerUpValues => _activePowerUps.Values;

        /// <summary>Applies this step's local input actions to the local ship.</summary>
        /// <param name="mouseWorldPosition">
        /// Where the cursor is in world space while the player holds the mouse to aim, or
        /// <c>null</c> when they do not. The Unity layer resolves the cursor because only it
        /// can see the camera; the dead zone and normalisation stay here.
        /// </param>
        /// <remarks>
        /// The local ship's input object is driven directly, which is what gives local
        /// prediction. Call this before <see cref="MatchDirector.Tick"/>.
        /// </remarks>
        public void SetLocalInput(
            Vector2 movement,
            Vector2 fire,
            bool deployMineHeld,
            Vector2? mouseWorldPosition = null)
        {
            if (LocalShip is null)
            {
                return;
            }

            LocalShip.ShipInput.ProcessLocalInput(
                movement, fire, deployMineHeld, MouseAimDirection(mouseWorldPosition));
        }

        public GameObject? GetGameObject(int uniqueId)
            => _gameObjects.TryGetValue(uniqueId, out var obj) ? obj : null;

        public Ship? GetShipById(int shipId) => _ships.TryGetValue(shipId, out var ship) ? ship : null;

        public Ship? GetShipFor(int peerId) => _shipsByPeer.TryGetValue(peerId, out var ship) ? ship : null;

        internal void Initialize(bool authority, int localPeerId, IEnumerable<PlayerState> playerStates)
        {
            IsAuthority = authority;
            _localPeerId = localPeerId;
            _players = new List<PlayerState>(playerStates);

            _diagnostics.WorldInitialized(authority, _players.Count);

            if (!IsAuthority)
            {
                return;
            }

            ServerInitialize();
            ResetPowerUpSpawnTimer();

            _diagnostics.WorldBuilt(_gameObjects.Count, _ships.Count, _asteroids.Count);
        }

        /// <summary>
        /// Lays the world out once and activates the ships.
        /// </summary>
        /// <remarks>
        /// Called a single time per match, right before the start countdown, so nothing gets
        /// repositioned under the players again.
        /// </remarks>
        internal void StartMatch()
        {
            if (!IsAuthority)
            {
                return;
            }

            Reset();

            foreach (var obj in _gameObjects.Values)
            {
                obj.Start();
            }

            _diagnostics.WorldStarted(_gameObjects.Count);

            // The layout is announced once, after Reset has chosen every spawn point, so
            // clients build their entities from a settled arrangement.
            ReplicateMatchLayout();

            if (LocalShip is not null)
            {
                LocalShipChanged?.Invoke(LocalShip);
            }
        }

        /// <summary>
        /// Repositions asteroids and ships to fresh spawn points, respawns the ships and
        /// recycles projectiles and power-ups.
        /// </summary>
        internal void Reset()
        {
            if (!IsAuthority)
            {
                return;
            }

            // Everything is parked at the origin first so that spawn point selection, which
            // tests against every active body, cannot pick a point that is free only because
            // the body about to move there has not been relocated yet.
            foreach (var asteroid in _asteroids.Values)
            {
                asteroid.Teleport(Vector2.Zero);
            }

            foreach (var ship in _ships.Values)
            {
                ship.Teleport(Vector2.Zero);
            }

            foreach (var asteroid in _asteroids.Values)
            {
                asteroid.Teleport(FindSpawnPoint(asteroid.Radius));
            }

            foreach (var ship in _ships.Values)
            {
                ship.Teleport(FindSpawnPoint(ship.Radius));
                ship.Start();
                ship.IsActive = true;
            }

            ResetProjectileCache();
            ResetPowerUps();
            _announcedDeaths.Clear();
            _collision?.Reset();
        }

        /// <summary>
        /// Advances the whole simulation by one fixed step. The match director calls this
        /// only while the simulation should run, leaving it frozen otherwise.
        /// </summary>
        internal void Tick(float delta)
        {
            ReplicateLocalInput(delta);

            // Before Simulate, so a bot's input is applied on the same step it was decided -
            // like the local player's, which the Unity layer has just pushed.
            TickBots(delta);

            Simulate(delta);

            if (!IsAuthority)
            {
                return;
            }

            TickPowerUps(delta);
            DetectDestroyedShips();
            DetectSplitAsteroids();
        }

        internal void RemoveShipFor(int peerId)
        {
            if (!_shipsByPeer.TryGetValue(peerId, out var ship))
            {
                return;
            }

            _ownedProjectileIds.Clear();

            foreach (var projectile in _activeProjectiles.Values)
            {
                if (projectile.OwnerId == ship.UniqueId)
                {
                    _ownedProjectileIds.Add(projectile.UniqueId);
                }
            }

            foreach (var id in _ownedProjectileIds)
            {
                DestroyGameObjectById(id);
            }

            ship.IsActive = false;
            ship.ShipInput.Reset();
            ship.ClearCollisionExceptions();

            if (ReferenceEquals(LocalShip, ship))
            {
                LocalShip = null;
                LocalShipChanged?.Invoke(null);
            }

            _shipsByPeer.Remove(peerId);
            _ships.Remove(ship.UniqueId);
            _gameObjects.Remove(ship.UniqueId);
            _botControllers.Remove(ship.UniqueId);
        }

        /// <summary>Freezes or thaws every body, without deactivating them.</summary>
        internal void SetSimulationRunning(bool running)
        {
            // Remembered so that an asteroid fragment spawned mid-match starts in the same
            // state as the rock it came from, rather than defaulting to frozen.
            _simulationRunning = running;

            foreach (var obj in _gameObjects.Values)
            {
                obj.SimulationRunning = running;
            }
        }

        /// <summary>
        /// Picks a random unoccupied point inside the barrier.
        /// </summary>
        /// <remarks>
        /// Deliberately a manual overlap test rather than a physics query. It runs during
        /// world construction, before the solver has seen these bodies, and it is
        /// deterministic given the same seed.
        /// </remarks>
        internal Vector2 FindSpawnPoint(float radius)
        {
            if (_collision is null)
            {
                return new Vector2(WorldWidth, WorldHeight) * 0.5f;
            }

            var paddedRadius = radius + WorldLayout.SpawnPointPaddingPixels;
            var spawnPoint = RandomPoint(radius);

            for (var attempt = 1; attempt <= WorldLayout.FindSpawnPointAttempts; attempt++)
            {
                var valid = true;

                foreach (var other in _gameObjects.Values)
                {
                    if (!other.IsActive)
                    {
                        continue;
                    }

                    if (CircleIntersect(spawnPoint, paddedRadius, other.Position, other.Radius))
                    {
                        valid = false;
                        break;
                    }
                }

                if (valid)
                {
                    break;
                }

                spawnPoint = RandomPoint(radius);
            }

            return spawnPoint;
        }

        // --- Projectiles --------------------------------------------------------

        /// <summary>
        /// Fires one volley of <paramref name="weapon"/> from the given ship.
        /// </summary>
        /// <remarks>
        /// One generic routine for all twenty weapons. The arrangement of each volley is
        /// described by the weapon's <see cref="WeaponLibrary"/> entry and executed once here.
        /// </remarks>
        internal void CreateProjectiles(WeaponType weapon, int shipOwnerId, Vector2 direction)
        {
            if (!IsAuthority)
            {
                return;
            }

            var owner = GetShipById(shipOwnerId);

            if (owner is null)
            {
                return;
            }

            var definition = WeaponLibrary.Get(weapon);

            // Buffs are folded into the spec rather than applied to the projectile afterwards,
            // so they ride the spawn message and clients build identical shots.
            var spec = definition.ToShotSpec().WithOwnerBuffs(owner.DamageMultiplier(), owner.ExtraBounces());

            var shotCount = Math.Max(definition.ShotCount + owner.ExtraShots(), 1);
            var spread = definition.Spread;

            if (shotCount > 1)
            {
                spread += owner.ExtraSpread();
            }

            var fullCircle = spread >= CoreMath.Tau - 0.001f;
            var perpendicular = new Vector2(-direction.Y, direction.X);
            _volleyBuffer.Clear();

            for (var i = 0; i < shotCount; i++)
            {
                // `fraction` runs from -0.5 to +0.5 across the volley, so it drives both the
                // angular fan and the lateral spacing from one number and a single shot lands
                // dead centre. A full-circle weapon divides by the shot count instead, or its
                // first and last shots would land on top of each other.
                var fraction = 0.0f;

                if (shotCount > 1)
                {
                    fraction = fullCircle
                        ? ((float)i / shotCount) - 0.5f
                        : ((float)i / (shotCount - 1)) - 0.5f;
                }

                var angle = fraction * spread;

                if (definition.SpreadJitter > 0.0f)
                {
                    angle += (((float)_random.NextDouble() * 2.0f) - 1.0f) * definition.SpreadJitter;
                }

                var shotDirection = Rotate(direction, angle);
                var shot = ConsumeProjectile(definition.ProjectileType, owner, shotDirection, spec);

                if (shot is null)
                {
                    continue;
                }

                var offset = direction * definition.MuzzleOffset;

                if (definition.LateralSpacing > 0.0f)
                {
                    offset += perpendicular * (fraction * 2.0f * definition.LateralSpacing);
                }

                if (offset != Vector2.Zero)
                {
                    shot.Teleport(shot.Position + offset);
                }

                _volleyBuffer.Add(shot);
            }

            if (_volleyBuffer.Count == 0)
            {
                return;
            }

            SpawnVolley(_volleyBuffer);
            owner.ConsumeWeaponAmmo();

            EmitGameplayEvent(
                definition.ProjectileType == ProjectileType.Rocket
                    ? GameplayEventType.RocketFired
                    : GameplayEventType.LaserFired,
                owner.Position);
        }

        /// <summary>
        /// Nearest ship other than the one that fired, ignoring the untargetable. Used by the
        /// guided weapons; a linear scan over a handful of ships is cheaper than any structure.
        /// </summary>
        internal Ship? FindNearestEnemyShip(Vector2 from, int excludeShipId)
        {
            Ship? best = null;
            var bestDistance = float.PositiveInfinity;

            foreach (var ship in _ships.Values)
            {
                if (!ship.IsActive || ship.UniqueId == excludeShipId || ship.IsUntargetable())
                {
                    continue;
                }

                var distance = Vector2.DistanceSquared(from, ship.Position);

                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = ship;
                }
            }

            return best;
        }

        /// <summary>Credits a vampiric shooter with a share of the damage one of its shots dealt.</summary>
        internal void CreditDamageDealt(int shooterId, float damage)
        {
            if (!IsAuthority)
            {
                return;
            }

            GetShipById(shooterId)?.CreditDamageDealt(damage);
        }

        internal bool CreateMine(int shipOwnerId, Vector2 direction)
        {
            if (!IsAuthority)
            {
                return false;
            }

            var owner = GetShipById(shipOwnerId);

            if (owner is null)
            {
                return false;
            }

            var mine = ConsumeProjectile(ProjectileType.Mine, owner, direction, ShotSpec.Default);

            if (mine is null)
            {
                return false;
            }

            var offset = owner.Radius + mine.Radius + ProjectileRules.MineSpawnDistancePixels;
            mine.Teleport(owner.Position + (direction * offset));
            ReplicateProjectileSpawned(mine);
            return true;
        }

        internal void NotifyProjectileDetonated(
            Projectile? projectile,
            Vector2 position,
            IReadOnlyList<DetonationHit> hits)
        {
            if (!IsAuthority || projectile is null)
            {
                return;
            }

            ReplicateProjectileDetonated(projectile, position, hits);

            switch (projectile.ProjectileType)
            {
                case ProjectileType.Laser:
                    EmitGameplayEvent(GameplayEventType.LaserImpact, position);
                    break;
                case ProjectileType.Rocket:
                    EmitGameplayEvent(GameplayEventType.RocketDetonated, position);
                    break;
                case ProjectileType.Mine:
                    EmitGameplayEvent(GameplayEventType.MineDetonated, position);
                    break;
            }
        }

        internal void QueueMineDetonation(MineProjectile? mine)
        {
            if (IsAuthority && mine is not null && mine.TryQueueDetonation())
            {
                _pendingMineDetonations.Add(mine);
            }
        }

        /// <summary>
        /// Applies a detonation's area damage around <paramref name="position"/>, puts the
        /// body the shot struck directly first in the results, and announces them.
        /// </summary>
        /// <param name="directTarget">
        /// The body a rocket struck, which the blast skips because the direct hit already
        /// damaged it; <c>null</c> for a mine.
        /// </param>
        internal void ResolveDetonation(Projectile source, Vector2 position, GameObject? directTarget)
        {
            var hits = _detonationHitPool.Rent();

            ApplyExplosionDamage(
                source,
                position,
                source.DamageAmount,
                source.DamageRadius,
                source.CanDamageOwner,
                directTarget,
                hits);

            if (directTarget is not null)
            {
                hits.Insert(0, CreateDetonationHit(directTarget));
            }

            NotifyProjectileDetonated(source, position, hits);
            _detonationHitPool.Return(hits);
        }

        internal DetonationHit CreateDetonationHit(GameObject obj) => new DetonationHit(
            obj.UniqueId,
            obj.Health,

            // -1 marks "not a ship", so a client applying this cannot mistake a default of
            // zero for a fully depleted shield.
            obj is Ship ship ? ship.Shield : -1.0f,
            obj.Position,
            obj.Velocity,
            obj.IsActive);

        /// <summary>Client: applies the authoritative results of a detonation.</summary>
        internal void ApplyProjectileDetonationResults(IReadOnlyList<DetonationHit> hits)
        {
            for (var i = 0; i < hits.Count; i++)
            {
                var hit = hits[i];
                var obj = GetGameObject(hit.Id);

                if (obj is null)
                {
                    continue;
                }

                obj.Teleport(hit.Position);
                obj.Velocity = hit.Velocity;

                if (obj is Ship ship && hit.Shield >= 0.0f)
                {
                    ship.ApplyAuthoritativeDamageState(hit.Health, hit.Shield);
                }
                else
                {
                    obj.Health = hit.Health;
                }

                if (!hit.IsActive && obj.IsActive)
                {
                    DestroyGameObjectById(hit.Id);
                }
                else
                {
                    obj.IsActive = hit.IsActive;
                }
            }
        }

        /// <summary>Client-side recycle for a shot the authority has stopped tracking.</summary>
        /// <remarks>
        /// This is the path a client takes when a detonation message never arrived, so it
        /// emits no effect and tells nobody.
        /// </remarks>
        internal void RetireOrphanedProjectile(Projectile? projectile)
        {
            if (projectile is null || IsAuthority)
            {
                return;
            }

            projectile.IsActive = false;
            RecycleProjectile(projectile);
        }

        // --- Power-ups ----------------------------------------------------------

        internal void CollectPowerUp(PowerUp? powerUp, Ship? collector)
        {
            if (!IsAuthority
                || powerUp is null
                || collector is null
                || !_activePowerUps.ContainsKey(powerUp.UniqueId))
            {
                return;
            }

            var definition = powerUp.Definition;
            var position = powerUp.Position;
            ApplyPickup(definition, collector);
            RetirePowerUp(powerUp);

            RaiseLocalPowerUpCollected(collector, definition.PowerUpType);
            ReplicatePowerUpCollected(powerUp, collector, position);

            EmitGameplayEvent(PickupEvent(definition), position);
        }

        /// <summary>
        /// Brings a ship back at <paramref name="spawnPoint"/> once its respawn delay has run
        /// out. Every respawn path must come here, so the local-ship notice has one home.
        /// </summary>
        /// <remarks>
        /// The local ship moved somewhere it did not fly to, so the screen hears about it, as in
        /// Godot. The camera would otherwise sweep across the map from the death point, and for
        /// that second another player's ship sits centred in view.
        /// </remarks>
        internal void RespawnShip(Ship ship, Vector2 spawnPoint)
        {
            ship.Teleport(spawnPoint);
            ship.Start();
            ship.IsActive = true;

            if (ReferenceEquals(ship, LocalShip))
            {
                LocalShipChanged?.Invoke(ship);
            }
        }

        // --- Gameplay events ----------------------------------------------------

        /// <summary>
        /// Raises <see cref="LocalWeaponFired"/> if <paramref name="ship"/> is the local
        /// player's. Called by <see cref="Ship"/> as the shot leaves, on every peer.
        /// </summary>
        internal void RaiseLocalWeaponFired(Ship ship, WeaponType weapon)
        {
            if (ReferenceEquals(ship, LocalShip))
            {
                LocalWeaponFired?.Invoke(weapon);
            }
        }

        /// <summary>
        /// Authority-sourced events: played locally and replicated when no reliable fact carries their effects.
        /// </summary>
        internal void EmitGameplayEvent(GameplayEventType eventType, Vector2 position)
        {
            if (!IsAuthority)
            {
                return;
            }

            RaiseGameplayEvent(eventType, position, GameplayEventSource.Local);
            ReplicateGameplayEvent(eventType, position);
        }

        internal void RaiseGameplayEvent(GameplayEventType eventType, Vector2 position, GameplayEventSource source)
            => GameplayEvent?.Invoke(eventType, position, source);

        // --- Object bookkeeping -------------------------------------------------

        internal void DestroyGameObjectById(int uniqueId)
        {
            var obj = GetGameObject(uniqueId);

            if (obj is null)
            {
                return;
            }

            obj.IsActive = false;

            if (obj is Projectile projectile)
            {
                RecycleProjectile(projectile);
            }
        }

        /// <summary>
        /// Takes a projectile out of play. The authority returns the body to its pool, once.
        /// A client keeps the body under the host's id, because the host reuses that body
        /// under the same id; putting it in a pool here would grow the pool for ever.
        /// </summary>
        private void RecycleProjectile(Projectile projectile)
        {
            var wasInPlay = _activeProjectiles.Remove(projectile.UniqueId);
            projectile.ClearCollisionExceptions();

            if (IsAuthority && wasInPlay)
            {
                _projectileCaches[projectile.ProjectileType].Enqueue(projectile);
            }
        }

        private static Vector2 Rotate(Vector2 value, float radians)
        {
            var cosine = MathF.Cos(radians);
            var sine = MathF.Sin(radians);

            return new Vector2(
                (value.X * cosine) - (value.Y * sine),
                (value.X * sine) + (value.Y * cosine));
        }

        private static bool CircleIntersect(Vector2 centre1, float radius1, Vector2 centre2, float radius2)
            => (centre2 - centre1).LengthSquared() <= (radius1 + radius2) * (radius1 + radius2);

        /// <summary>
        /// Aim direction from the local ship to the cursor, or zero when not mouse-aiming.
        /// </summary>
        /// <remarks>
        /// A unit vector on purpose: the ship compares the squared magnitude against its fire
        /// threshold, so a raw ship-to-cursor vector would refuse to fire whenever the cursor
        /// sat close to the ship.
        /// </remarks>
        private Vector2 MouseAimDirection(Vector2? mouseWorldPosition)
        {
            if (LocalShip is null || !mouseWorldPosition.HasValue)
            {
                return Vector2.Zero;
            }

            var toCursor = mouseWorldPosition.Value - LocalShip.Position;

            return toCursor.LengthSquared() < MouseAimDeadZone * MouseAimDeadZone
                ? Vector2.Zero
                : Vector2.Normalize(toCursor);
        }

        /// <summary>
        /// Hands out the next object id. Only the host gives out ids; a client takes
        /// every id from the host's messages, so its bodies never collide with the host's.
        /// </summary>
        private int AllocateObjectId()
        {
            if (!IsAuthority)
            {
                throw new InvalidOperationException("Only the authority gives out object ids.");
            }

            return ++_lastObjectId;
        }

        private void ResetProjectileCache()
        {
            foreach (var projectile in _activeProjectiles.Values)
            {
                projectile.IsActive = false;
                projectile.ClearCollisionExceptions();
                _projectileCaches[projectile.ProjectileType].Enqueue(projectile);
            }

            _activeProjectiles.Clear();
            _pendingMineDetonations.Clear();
            _processingMineDetonations = false;
        }

        /// <summary>
        /// Draws a projectile from its pool and applies the shot spec that makes it this
        /// weapon's shot rather than a plain body.
        /// </summary>
        private Projectile? ConsumeProjectile(
            ProjectileType projectileType,
            Ship ship,
            Vector2 direction,
            ShotSpec spec)
        {
            if (!_projectileCaches.TryGetValue(projectileType, out var cache) || cache.Count == 0)
            {
                return null;
            }

            var projectile = cache.Dequeue();
            projectile.ClearCollisionExceptions();

            // Before SetOwnerAndDirection: the spec's speed scale decides the muzzle velocity
            // that call applies.
            projectile.ApplyShotSpec(spec);

            projectile.SetOwnerAndDirection(ship, direction);
            projectile.IsActive = true;
            projectile.Start();
            _activeProjectiles[projectile.UniqueId] = projectile;
            return projectile;
        }

        /// <summary>
        /// Exempts the shots in a volley from colliding with each other. They leave the muzzle
        /// overlapping, and without this the solver depenetrates them and sprays the spread
        /// apart.
        /// </summary>
        private void SpawnVolley(List<Projectile> volley)
        {
            foreach (var shot in volley)
            {
                foreach (var other in volley)
                {
                    shot.AddCollisionException(other);
                }

                ReplicateProjectileSpawned(shot);
            }
        }

        /// <summary>
        /// Applies area damage around a detonation into <paramref name="results"/>.
        /// </summary>
        /// <remarks>
        /// Targets are collected, then sorted by id, then damaged. The sort keeps the host and
        /// every client in agreement: a chain of mine detonations is order-dependent, and
        /// dictionary iteration order is not a contract.
        /// </remarks>
        private void ApplyExplosionDamage(
            Projectile source,
            Vector2 position,
            float damageAmount,
            float damageRadius,
            bool canDamageOwner,
            GameObject? excludedTarget,
            List<DetonationHit> results)
        {
            if (damageAmount <= 0.0f || damageRadius <= 0.0f)
            {
                return;
            }

            var damageRadiusSquared = damageRadius * damageRadius;
            var targets = _explosionTargetPool.Rent();

            foreach (var gameObject in _gameObjects.Values)
            {
                if (!gameObject.IsActive
                    || ReferenceEquals(gameObject, excludedTarget)
                    || gameObject.ObjectType == GameObjectType.PowerUp
                    || gameObject.Health <= 0.0f)
                {
                    continue;
                }

                if (!canDamageOwner && ReferenceEquals(gameObject, source))
                {
                    continue;
                }

                var direction = gameObject.Position - position;
                var distanceSquared = direction.LengthSquared();

                if (distanceSquared > damageRadiusSquared)
                {
                    continue;
                }

                var distance = MathF.Sqrt(distanceSquared);
                var adjustedDamage = damageAmount * (damageRadius - distance) / damageRadius;

                if (adjustedDamage <= 0.0f)
                {
                    continue;
                }

                var impulse = distanceSquared > 0.0f
                    ? Vector2.Normalize(direction) * adjustedDamage * ProjectileRules.SpeedDamageRatio
                    : Vector2.Zero;

                targets.Add(new ExplosionTarget(gameObject, adjustedDamage, impulse));
            }

            targets.Sort(_targetOrder);

            foreach (var target in targets)
            {
                // Re-checked because an earlier hit in this same loop may have destroyed this
                // target through a chained detonation.
                if (!target.Body.IsActive || target.Body.Health <= 0.0f)
                {
                    continue;
                }

                target.Body.TakeDamage(source, target.Damage);

                if (target.Body.IsActive)
                {
                    target.Body.Velocity += target.Impulse;
                }
            }

            foreach (var target in targets)
            {
                results.Add(CreateDetonationHit(target.Body));
            }

            _explosionTargetPool.Return(targets);
        }

        /// <summary>
        /// Tops the field back up. Several drops sit out there simultaneously, so a match is
        /// not spent shooting the default laser.
        /// </summary>
        /// <remarks>
        /// The drop timer keeps running while the field is full, as Godot's one-shot timer
        /// node does, so the next drop comes as soon as a pickup is taken after the interval
        /// has passed.
        /// </remarks>
        private void TickPowerUps(float delta)
        {
            if (!IsAuthority)
            {
                return;
            }

            _powerUpSpawnTimer = MathF.Max(0.0f, _powerUpSpawnTimer - delta);

            if (_activePowerUps.Count >= PickupRules.MaxActivePowerUps(PowerUpFrequency) || _powerUpSpawnTimer > 0.0f)
            {
                return;
            }

            // Weighted across all thirty-two pickups, so the drop table is balanced in one place.
            SpawnPowerUp(PickupLibrary.RandomType(_random));
            ResetPowerUpSpawnTimer();
        }

        private void ApplyPickup(PowerUpDefinition definition, Ship collector)
        {
            switch (definition.Kind)
            {
                case PickupKind.Weapon when IsAuthority:
                    collector.SetPrimaryWeapon(definition.WeaponGranted);
                    break;

                case PickupKind.Weapon:
                    collector.SetPrimaryWeaponNetworked(definition.WeaponGranted);
                    break;

                case PickupKind.Buff:
                    collector.GrantBuff(definition.BuffGranted, definition.BuffDuration);
                    break;

                case PickupKind.Restore:
                    collector.ApplyRestore(definition.RestoreHealth, definition.RestoreShield);
                    break;
            }
        }

        /// <summary>
        /// The effect a collected pickup plays: buffs and restores have their own, as in Godot.
        /// </summary>
        private static GameplayEventType PickupEvent(PowerUpDefinition definition) => definition.Kind switch
        {
            PickupKind.Buff => GameplayEventType.BuffCollected,
            PickupKind.Restore => GameplayEventType.RestoreCollected,
            _ => GameplayEventType.PowerUpCollected,
        };

        /// <summary>
        /// Returns a collected or cleared pickup body to the pool. Guarded against a double
        /// return, which would later hand one body to two spawns.
        /// </summary>
        private void RetirePowerUp(PowerUp powerUp)
        {
            powerUp.IsActive = false;
            _activePowerUps.Remove(powerUp.UniqueId);

            if (!_freePowerUps.Contains(powerUp))
            {
                _freePowerUps.Add(powerUp);
            }
        }

        /// <summary>
        /// Raises <see cref="LocalPowerUpCollected"/> if <paramref name="collector"/> is the
        /// local player's ship, from the authority's collection path and a client's inbound one.
        /// </summary>
        private void RaiseLocalPowerUpCollected(Ship? collector, PowerUpType powerUp)
        {
            if (collector is not null && ReferenceEquals(collector, LocalShip))
            {
                LocalPowerUpCollected?.Invoke(powerUp);
            }
        }

        private void Simulate(float delta)
        {
            // A client ticks the world before the host's layout arrives, so nothing may exist yet.
            if (_collision is null)
            {
                return;
            }

            _stepBuffer.Clear();

            foreach (var obj in _gameObjects.Values)
            {
                if (obj.IsActive)
                {
                    obj.Tick(delta);
                }

                _stepBuffer.Add(obj);
            }

            _collision.Step(_stepBuffer, delta);
            ProcessPendingMineDetonations();
        }

        private void ProcessPendingMineDetonations()
        {
            if (_processingMineDetonations)
            {
                return;
            }

            _processingMineDetonations = true;

            // A detonation can queue further detonations, so the list is drained rather than
            // iterated; the guard above stops the recursion from re-entering.
            while (_pendingMineDetonations.Count > 0)
            {
                var mine = _pendingMineDetonations[0];
                _pendingMineDetonations.RemoveAt(0);

                if (mine.IsActive)
                {
                    mine.DetonateQueued();
                }
            }

            _processingMineDetonations = false;
        }

        private void DetectDestroyedShips()
        {
            _destroyedShipBuffer.Clear();

            foreach (var ship in _ships.Values)
            {
                if (ship.IsActive && ship.Health > 0.0f)
                {
                    _announcedDeaths.Remove(ship.UniqueId);
                }
                else if (ship.Health <= 0.0f && !_announcedDeaths.Contains(ship.UniqueId))
                {
                    _destroyedShipBuffer.Add(ship);
                }
            }

            if (_destroyedShipBuffer.Count == 0)
            {
                return;
            }

            _destroyedShipBuffer.Sort(_shipOrder);

            foreach (var ship in _destroyedShipBuffer)
            {
                _announcedDeaths.Add(ship.UniqueId);
                var killerPeerId = ResolveKillerPeerId(ship);
                EmitGameplayEvent(GameplayEventType.ShipDestroyed, ship.Position);
                RaiseLocalShipDestroyed(ship);
                ShipDestroyed?.Invoke(ship, killerPeerId);
            }
        }

        /// <summary>
        /// Raises <see cref="LocalShipDestroyed"/> if <paramref name="ship"/> is the local player's ship, from the
        /// authority's detection and a client's inbound message.
        /// </summary>
        internal void RaiseLocalShipDestroyed(Ship ship)
        {
            if (ReferenceEquals(ship, LocalShip))
            {
                LocalShipDestroyed?.Invoke();
            }
        }

        private int ResolveKillerPeerId(Ship ship)
        {
            if (GetGameObject(ship.LastDamagedById) is Projectile damager)
            {
                var killer = GetShipById(damager.OwnerId);

                if (killer is not null)
                {
                    return killer.OwnerPeerId;
                }
            }

            return -1;
        }

        // --- Asteroid splitting -------------------------------------------------

        /// <summary>
        /// Authority-only: breaks apart every asteroid whose health reached zero this step.
        /// </summary>
        /// <remarks>
        /// A poll at the end of the step rather than something the asteroid does directly:
        /// damage arrives from a contact callback and from the explosion hit loop, both of
        /// which are part-way through iterating the bodies. Processing in id order keeps a
        /// multi-rock detonation resolving the same way every time.
        /// </remarks>
        private void DetectSplitAsteroids()
        {
            _splitBuffer.Clear();

            foreach (var asteroid in _asteroids.Values)
            {
                if (asteroid.IsActive && asteroid.Health <= 0.0f)
                {
                    _splitBuffer.Add(asteroid);
                }
            }

            if (_splitBuffer.Count == 0)
            {
                return;
            }

            _splitBuffer.Sort(_asteroidOrder);

            foreach (var asteroid in _splitBuffer)
            {
                SplitAsteroid(asteroid);
            }

            _splitBuffer.Clear();
        }

        private void SplitAsteroid(Asteroid parent)
        {
            // Read before the parent goes back to the pool, where a fragment may reuse it.
            var parentId = parent.UniqueId;
            var position = parent.Position;
            var creditedPeerId = ResolveAsteroidCredit(parent);
            BuildAsteroidFragments(parent, _fragmentBuffer);

            // The parent goes first, before its fragments exist. Its collider still occupies
            // the space they are about to spawn into, and leaving it there would have the
            // solver shove them apart far harder than the split speed intends.
            RemoveObject(parent);

            foreach (var fragment in _fragmentBuffer)
            {
                SpawnAsteroidFragment(fragment);
            }

            RaiseGameplayEvent(GameplayEventType.AsteroidImpact, position, GameplayEventSource.Local);
            NoteAsteroidDestroyed(creditedPeerId);
            ReplicateAsteroidSplit(parentId, position, creditedPeerId, _fragmentBuffer);
        }

        /// <summary>
        /// Rolls the fragments a rock breaks into. Authority-only - every value here is random,
        /// and all of them travel to the clients rather than being re-rolled.
        /// </summary>
        private void BuildAsteroidFragments(Asteroid parent, List<AsteroidFragment> fragments)
        {
            fragments.Clear();
            var childSize = parent.SplitSize();

            if (!childSize.HasValue)
            {
                return;
            }

            var tuning = parent.Tuning;

            // The parent is still counted here, deliberately: a field at the cap degrades by
            // dropping fragments rather than by refusing to break rocks at all.
            var budget = WorldLayout.MaxAsteroids - _asteroids.Count;
            var count = Math.Min(Math.Max(tuning.SplitCount, 0), Math.Max(budget, 0));

            if (count == 0)
            {
                return;
            }

            var childRadius = tuning.RadiusFor(childSize.Value);
            var offsetDistance = childRadius * tuning.SplitSpawnSpread;
            var baseAngle = NextFloat(0.0f, CoreMath.Tau);

            for (var i = 0; i < count; i++)
            {
                var angle = baseAngle
                    + (CoreMath.Tau * i / count)
                    + NextFloat(-tuning.SplitAngleJitter, tuning.SplitAngleJitter);

                var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                var speed = NextFloat(tuning.SplitSpeedMin, tuning.SplitSpeedMax);

                fragments.Add(new AsteroidFragment(
                    AllocateObjectId(),
                    childSize.Value,
                    _random.Next(0, 3),
                    parent.Position + (direction * offsetDistance),

                    // The parent's momentum is inherited, so a fragment field keeps drifting
                    // the way the rock was going instead of stalling at the break point.
                    parent.Velocity + (direction * speed),
                    NextFloat(0.0f, CoreMath.Tau)));
            }
        }

        /// <summary>
        /// Materialises one fragment. Shared by the authority and by a client applying a
        /// split message, so the two paths cannot drift apart.
        /// </summary>
        private void SpawnAsteroidFragment(AsteroidFragment fragment)
        {
            if (_asteroids.ContainsKey(fragment.Id) || _freeAsteroids.Count == 0)
            {
                return;
            }

            var asteroid = _freeAsteroids.Pop();
            asteroid.SetupFragment(fragment.Id, fragment.Size, fragment.Variation, fragment.Rotation);
            asteroid.Teleport(fragment.Position);
            asteroid.Velocity = fragment.Velocity;
            asteroid.IsActive = true;
            asteroid.SimulationRunning = _simulationRunning;

            _asteroids[asteroid.UniqueId] = asteroid;
            _gameObjects[asteroid.UniqueId] = asteroid;
        }

        /// <summary>
        /// Works out whose shot broke a rock, or -1 for nobody. Only projectile damage earns
        /// credit: a rock a ship simply barged into belongs to no one.
        /// </summary>
        private int ResolveAsteroidCredit(Asteroid asteroid)
        {
            if (GetGameObject(asteroid.LastDamagedById) is Projectile damager)
            {
                return GetShipById(damager.OwnerId)?.OwnerPeerId ?? -1;
            }

            return -1;
        }

        /// <summary>
        /// Announces a destroyed rock to the local player, and only when it was theirs. Runs
        /// on the authority and on a client applying a split message.
        /// </summary>
        private void NoteAsteroidDestroyed(int peerId)
        {
            if (peerId >= 0 && peerId == _localPeerId)
            {
                LocalAsteroidDestroyed?.Invoke();
            }
        }

        /// <summary>
        /// Removes an object from the world outright, as opposed to
        /// <see cref="DestroyGameObjectById"/>, which deactivates and recycles it in place.
        /// A broken rock leaves the dictionaries and its body goes back to the asteroid pool.
        /// The collision world rebuilds its body list every step, and ids are never reused,
        /// so nothing it cached can be confused for a later object.
        /// </summary>
        private void RemoveObject(GameObject obj)
        {
            obj.IsActive = false;
            _gameObjects.Remove(obj.UniqueId);

            if (obj is Asteroid asteroid)
            {
                _asteroids.Remove(asteroid.UniqueId);
                asteroid.ClearCollisionExceptions();
                _freeAsteroids.Push(asteroid);
            }
        }

        private void SpawnPowerUp(PowerUpType type)
        {
            if (_freePowerUps.Count == 0)
            {
                return;
            }

            var powerUp = _freePowerUps[0];
            _freePowerUps.RemoveAt(0);

            // Pooled bodies are generic: which pickup they represent is decided here, at spawn
            // time, and replicated.
            powerUp.AssignType(type);
            powerUp.Teleport(FindSpawnPoint(powerUp.Radius));
            powerUp.IsActive = true;
            powerUp.Start();
            _activePowerUps[powerUp.UniqueId] = powerUp;

            ReplicatePowerUpSpawned(powerUp);

            EmitGameplayEvent(GameplayEventType.PowerUpSpawned, powerUp.Position);
        }

        private void ResetPowerUps()
        {
            _activePowerUps.Clear();
            _freePowerUps.Clear();

            foreach (var powerUp in _powerUps.Values)
            {
                powerUp.IsActive = false;
                _freePowerUps.Add(powerUp);
            }

            ResetPowerUpSpawnTimer();
        }

        private void ResetPowerUpSpawnTimer()
            => _powerUpSpawnTimer = PickupRules.PowerUpSpawnIntervalSeconds(PowerUpFrequency);

        private Vector2 RandomPoint(float radius) => new Vector2(
            radius + NextFloat(0.0f, WorldWidth - radius),
            radius + NextFloat(0.0f, WorldHeight - radius));

        private float NextFloat(float min, float max) => min + ((float)_random.NextDouble() * (max - min));

        private void ServerInitialize()
        {
            WorldWidth = WorldLayout.WorldWidthPixels;
            WorldHeight = WorldLayout.WorldHeightPixels;
            _projectilePools = ProjectilePoolSizes.ForPlayers(_players.Count);
            ReserveStorage(_players.Count, _projectilePools);

            InitAsteroids(WorldLayout.AsteroidCount);
            InitShips(_players);
            InitProjectiles();
            InitPowerUps();
            BindLocalShip();
            InitBots();
        }

        /// <summary>
        /// Gives every table, list and pool of this world its room, and makes the collision
        /// world, for the most bodies the world can hold: the asteroid cap, the ships, the
        /// pickup pool and the projectile pools. The authority calls it at setup and a client
        /// when the layout arrives, before any body exists.
        /// </summary>
        /// <remarks>
        /// Sizing changes no iteration order: a dictionary fills its slots in the same order
        /// at any size, and growing one copies its slots in order.
        /// </remarks>
        private void ReserveStorage(int shipCount, ProjectilePoolSizes projectilePools)
        {
            var bodies = WorldLayout.MaxAsteroids + shipCount + PickupRules.PowerUpPoolSize + projectilePools.Total;

            _gameObjects.EnsureCapacity(bodies);
            _ships.EnsureCapacity(shipCount);
            _shipsByPeer.EnsureCapacity(shipCount);
            _botControllers.EnsureCapacity(shipCount);
            _activeProjectiles.EnsureCapacity(projectilePools.Total);
            _announcedDeaths.EnsureCapacity(shipCount);
            ListCapacity.Reserve(_stepBuffer, bodies);
            ListCapacity.Reserve(_destroyedShipBuffer, shipCount);
            ListCapacity.Reserve(_ownedProjectileIds, projectilePools.Total);
            ListCapacity.Reserve(_pendingMineDetonations, projectilePools.Mines);

            // Every dictionary whose Values the world or the renderer reads after setup.
            DictionaryValues.Prepare(_gameObjects);
            DictionaryValues.Prepare(_ships);
            DictionaryValues.Prepare(_asteroids);
            DictionaryValues.Prepare(_powerUps);
            DictionaryValues.Prepare(_activePowerUps);
            DictionaryValues.Prepare(_activeProjectiles);
            DictionaryValues.Prepare(_botControllers);

            // A blast reaches at most every body, and its hits add the body it struck. A rocket
            // that a blast sets off rents a deeper pair of lists, which start small (ListPool).
            _explosionTargetPool.Reserve(bodies);
            _detonationHitPool.Reserve(bodies);

            _collision = new CircleCollisionWorld(WorldWidth, WorldHeight, bodies);
        }

        /// <remarks>
        /// Seeds from <see cref="AsteroidSize.Medium"/> up only, so that every rock on the
        /// field has at least two generations of breaking ahead of it.
        /// </remarks>
        private void InitAsteroids(int count)
        {
            for (var i = 0; i < count && _freeAsteroids.Count > 0; i++)
            {
                var size = (AsteroidSize)_random.Next((int)AsteroidSize.Medium, (int)AsteroidSize.Huge + 1);
                var asteroid = _freeAsteroids.Pop();
                asteroid.Setup(AllocateObjectId(), size, _random);
                asteroid.Teleport(FindSpawnPoint(asteroid.Radius));
                asteroid.IsActive = true;
                asteroid.SimulationRunning = true;
                _asteroids[asteroid.UniqueId] = asteroid;
                _gameObjects[asteroid.UniqueId] = asteroid;
            }
        }

        private void InitShips(List<PlayerState> playerStates)
        {
            foreach (var playerState in playerStates)
            {
                var ship = new Ship();
                ship.SetWorld(this);
                ship.Setup(AllocateObjectId(), playerState);
                ship.Teleport(FindSpawnPoint(ship.Radius));
                _ships[ship.UniqueId] = ship;
                _shipsByPeer[ship.OwnerPeerId] = ship;
                _gameObjects[ship.UniqueId] = ship;
            }
        }

        /// <summary>
        /// Attaches an AI driver to every ship whose player row is flagged as a bot. Bots are
        /// plain ships: the only difference is where their input comes from.
        /// </summary>
        private void InitBots()
        {
            _botControllers.Clear();

            if (!IsAuthority)
            {
                return;
            }

            foreach (var playerState in _players)
            {
                if (!playerState.IsBot
                    || !_shipsByPeer.TryGetValue(playerState.PeerId, out var ship)
                    || ship == LocalShip)
                {
                    continue;
                }

                _botControllers[ship.UniqueId] = new BotController(this, ship, _random);
            }
        }

        /// <summary>Runs every bot's AI for one step.</summary>
        private void TickBots(float delta)
        {
            if (!IsAuthority || _botControllers.Count == 0)
            {
                return;
            }

            foreach (var controller in _botControllers.Values)
            {
                controller.Tick(delta);
            }
        }

        /// <remarks>
        /// Pooled projectiles are created up front, so each needs its own id the moment it
        /// enters the pool. Without one every pooled projectile would collapse onto a single
        /// dictionary entry.
        /// </remarks>
        private void InitProjectiles()
        {
            AddProjectiles(ProjectileType.Laser, _projectilePools.Lasers);
            AddProjectiles(ProjectileType.Mine, _projectilePools.Mines);
            AddProjectiles(ProjectileType.Rocket, _projectilePools.Rockets);
        }

        private void AddProjectiles(ProjectileType type, int count)
        {
            for (var i = 0; i < count; i++)
            {
                var projectile = CreateProjectileBody(type);
                projectile.UniqueId = AllocateObjectId();
                projectile.ReserveAuthoritativeHits();
                _gameObjects[projectile.UniqueId] = projectile;
                _projectileCaches[projectile.ProjectileType].Enqueue(projectile);
            }
        }

        /// <summary>A new, inactive projectile body of one type, with no id yet.</summary>
        private Projectile CreateProjectileBody(ProjectileType type)
        {
            Projectile projectile = type switch
            {
                ProjectileType.Mine => new MineProjectile(),
                ProjectileType.Rocket => new RocketProjectile(),
                _ => new Projectile(ProjectileType.Laser),
            };

            projectile.SetWorld(this);
            projectile.IsActive = false;
            return projectile;
        }

        private void InitPowerUps()
        {
            // A pool of interchangeable bodies rather than one per pickup type, so every one of
            // the thirty-two pickups is reachable and several of one kind can be live.
            for (var i = 0; i < PickupRules.PowerUpPoolSize; i++)
            {
                var powerUp = new PowerUp();
                powerUp.SetWorld(this);
                powerUp.Setup(AllocateObjectId(), PowerUpType.DoubleLaser);
                powerUp.IsActive = false;
                _powerUps[powerUp.UniqueId] = powerUp;
                _gameObjects[powerUp.UniqueId] = powerUp;
                _freePowerUps.Add(powerUp);
            }
        }

        /// <summary>Binds the local player's ship, for prediction and camera follow.</summary>
        private void BindLocalShip() => LocalShip = GetShipFor(_localPeerId);

        // --- Replication seam ---------------------------------------------------
        // The replication layer implements these in another part of this class. Without an
        // implementation the compiler removes every call, arguments included.

        /// <summary>Sends the local ship's input to the host, before the step uses it.</summary>
        partial void ReplicateLocalInput(float delta);

        /// <summary>Announces the finished world layout, once per match.</summary>
        partial void ReplicateMatchLayout();

        /// <summary>Announces a projectile entering the world.</summary>
        partial void ReplicateProjectileSpawned(Projectile projectile);

        /// <summary>Announces a detonation and its resolved damage.</summary>
        partial void ReplicateProjectileDetonated(
            Projectile projectile,
            Vector2 position,
            IReadOnlyList<DetonationHit> hits);

        /// <summary>Announces a pickup appearing.</summary>
        partial void ReplicatePowerUpSpawned(PowerUp powerUp);

        /// <summary>Announces a pickup being collected.</summary>
        partial void ReplicatePowerUpCollected(PowerUp powerUp, Ship collector, Vector2 position);

        /// <summary>Announces an asteroid breaking apart, with every fragment.</summary>
        partial void ReplicateAsteroidSplit(
            int parentId,
            Vector2 position,
            int creditedPeerId,
            IReadOnlyList<AsteroidFragment> fragments);

        /// <summary>Announces a one-shot effect so clients play it too.</summary>
        partial void ReplicateGameplayEvent(GameplayEventType eventType, Vector2 position);

        /// <summary>One body caught in a blast, with the damage and push it takes.</summary>
        private readonly struct ExplosionTarget
        {
            public ExplosionTarget(GameObject body, float damage, Vector2 impulse)
            {
                Body = body;
                Damage = damage;
                Impulse = impulse;
            }

            public GameObject Body { get; }

            public float Damage { get; }

            public Vector2 Impulse { get; }
        }

        /// <summary>
        /// Orders blast targets by body id. Sort through <see cref="_targetOrder"/>, for the
        /// reason that <see cref="UniqueIdOrder"/> gives.
        /// </summary>
        private sealed class ExplosionTargetOrder : IComparer<ExplosionTarget>
        {
            public static readonly ExplosionTargetOrder Instance = new ExplosionTargetOrder();

            public int Compare(ExplosionTarget x, ExplosionTarget y) => x.Body.UniqueId.CompareTo(y.Body.UniqueId);
        }
    }
}
