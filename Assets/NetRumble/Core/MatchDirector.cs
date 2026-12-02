// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/MatchDirector.cs at ff49202 (MIT).
// Ported from Godot NetRumble match_director.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Numerics;
using NetRumble.Core.Diagnostics;
using NetRumble.Core.Net;
using NetRumble.Core.Objects;
using NetRumble.Core.Tuning;

namespace NetRumble.Core
{
    /// <summary>
    /// Match orchestration, ported from <c>scripts/gameplay/match_director.gd</c>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Owns the <see cref="MatchState"/> machine, the ship respawn queue, scoring rules and
    /// win conditions. <see cref="World"/> underneath stays a pure simulation and is driven
    /// from here. The host runs the full state machine; clients mirror state pushed down by
    /// the host through <see cref="IMatchNetwork"/>.
    /// </para>
    /// <para>
    /// <b>Timers.</b> The GDScript used child <c>Timer</c> nodes for the loading grace
    /// period, the start countdown and every pending respawn. Those are float countdowns
    /// here. Godot runs a parent's <c>_physics_process</c> before its children, so a timer
    /// that expires this step fires <em>after</em> the phase handler has read its remaining
    /// time. <see cref="Tick"/> keeps that order: phase handler first, timers afterwards.
    /// </para>
    /// <para>
    /// <b>Replication seam.</b> Like <see cref="World"/>, the director calls partial methods
    /// where world state must reach the clients. <c>MatchDirector.Replication.cs</c>
    /// implements them. In an offline match they do nothing, because the match network has
    /// no world channel.
    /// </para>
    /// <para>
    /// <b>First match of a Quick Match.</b> The host of a play session's first match takes a
    /// gate (<see cref="IFirstMatchCohort"/>): the match starts only with exactly its chosen
    /// players. A chosen player lost while the players load, or before the match runs, cancels
    /// the match instead of starting it with fewer players. Every other match has no gate.
    /// </para>
    /// </remarks>
    public sealed partial class MatchDirector : IDisposable
    {
        /// <summary>
        /// Seconds between "still loading" breadcrumbs, so a hang at the loading barrier
        /// leaves a trail without one line per step. MonoGame NetRumble's value.
        /// </summary>
        private const float LoadingBreadcrumbInterval = 2.0f;

        private readonly IMatchNetwork _network;
        private readonly IMatchDiagnostics _diagnostics;

        /// <summary>The gate of a Quick Match play session's first match, or null for every other match.</summary>
        private readonly IFirstMatchCohort? _firstMatchCohort;

        /// <summary>One countdown per destroyed ship, keyed by ship id.</summary>
        private readonly Dictionary<int, float> _shipRespawns = new Dictionary<int, float>();

        private readonly List<int> _respawnIds = new List<int>();
        private readonly List<int> _expiredRespawns = new List<int>();
        private readonly List<Ship> _destroyedBuffer = new List<Ship>();

        /// <summary>
        /// The death order, made once so that a sort allocates nothing (<see cref="UniqueIdOrder"/>).
        /// </summary>
        private readonly Comparison<Ship> _shipOrder = UniqueIdOrder.Instance.Compare;

        private bool _isAuthority;
        private bool _externallyPaused;

        /// <summary>
        /// True once a chosen player of the first match was lost before it ran: the match stays cancelled.
        /// </summary>
        private bool _firstMatchCancelled;
        private float _worldUpdateTimer;
        private float _clockBroadcastTimer;
        private float _loadingBreadcrumbTimer;
        private int _lastCountdownBroadcast = -1;

        private PhaseTimer _loadingTimer;
        private PhaseTimer _startingTimer;

        /// <summary>Creates a director bound to a network session.</summary>
        /// <param name="network">Transport, or <see cref="OfflineMatchNetwork"/> for solo play.</param>
        /// <param name="gameMode">
        /// The match rules, usually <see cref="TuningLibrary.Deathmatch"/>. A development
        /// build may pass a copy with a shorter time limit.
        /// </param>
        /// <param name="diagnostics">Where the director leaves its breadcrumbs.</param>
        /// <param name="firstMatchCohort">
        /// The host's gate for the first match of a Quick Match play session, which starts only with
        /// its chosen players; null, the default, for every other match.
        /// </param>
        public MatchDirector(
            IMatchNetwork network,
            GameModeConfig gameMode,
            IMatchDiagnostics diagnostics,
            IFirstMatchCohort? firstMatchCohort = null)
        {
            _network = network ?? throw new ArgumentNullException(nameof(network));
            GameMode = gameMode ?? throw new ArgumentNullException(nameof(gameMode));
            _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
            _firstMatchCohort = firstMatchCohort;

            _network.MatchStateChanged += OnRemoteMatchStateChanged;
            _network.CountdownChanged += OnRemoteCountdownChanged;
            _network.MatchClockReceived += OnRemoteMatchClock;
            _network.MatchCompletedReceived += OnRemoteMatchCompleted;
            _network.MatchCanceledReceived += OnRemoteMatchCanceled;
            _network.ScoreUpdatedReceived += OnRemoteScoreUpdated;
            _network.ShipInputReceived += OnShipInputReceived;
            _network.PlayerLeft += OnPlayerLeft;
        }

        /// <summary>Raised after <see cref="MatchState"/> changes, on every peer.</summary>
        public event Action<MatchState>? MatchStateChanged;

        /// <summary>Raised as a state is entered, after the simulation gate has been applied.</summary>
        public event Action<MatchState>? MatchStateEntered;

        /// <summary>Raised as a state is left, before <see cref="MatchState"/> is reassigned.</summary>
        public event Action<MatchState>? MatchStateExited;

        /// <summary>Raised when the whole-second countdown changes during the start phase.</summary>
        public event Action<int>? CountdownChanged;

        /// <summary>Raised when a player's score changes, with the peer id and the new score.</summary>
        public event Action<int, int>? ScoreChanged;

        /// <summary>
        /// Raised on <i>every</i> peer when a player's score changes, with the peer id, the new score and
        /// the delta that caused it: on the host as it scores, and on a client as the host's update arrives.
        /// A kill gives the killer +1, so the achievement layer counts the local player's kills here, as Godot does.
        /// </summary>
        public event Action<int, int, int>? ScoreUpdated;

        /// <summary>
        /// Raised on every peer when the match ends. The stats write subscribes here, because
        /// the game core has no reference to the platform services.
        /// </summary>
        public event Action<MatchResult>? MatchCompleted;

        /// <summary>
        /// Raised when a player never finished loading and the match was abandoned: on the host when its wait ends,
        /// and on each client when the host's cancel arrives.
        /// </summary>
        public event Action? MatchCanceled;

        /// <summary>The simulation this director drives.</summary>
        public World? World { get; private set; }

        /// <summary>The rules of this match.</summary>
        public GameModeConfig GameMode { get; }

        /// <summary>Current phase of the match.</summary>
        public MatchState MatchState { get; private set; } = MatchState.Loading;

        /// <summary>Seconds the match has been running.</summary>
        public float ElapsedMatchTime { get; private set; }

        /// <summary>Seconds left on the pre-match countdown.</summary>
        public float StartingTimeRemaining { get; private set; }

        /// <summary>True once the match is live.</summary>
        public bool IsRunning => MatchState.HasMatchState(MatchState.Running);

        /// <summary>True while ships may be flown, which includes the pre-match phases.</summary>
        public bool IsPlayable => MatchState.HasMatchState(MatchState.Playable);

        /// <summary>Seconds left before the match's time limit is reached.</summary>
        public float TimeRemaining => MathF.Max(GameMode.TimeLimit - ElapsedMatchTime, 0.0f);

        /// <summary>True while the platform has frozen the match from outside.</summary>
        public bool IsExternallyPaused => _externallyPaused;

        /// <summary>
        /// Freezes or thaws the match from outside the state machine, for the platform
        /// constrain path. This is a pause, not a state transition, so nothing here
        /// touches <see cref="MatchState"/> and no match state is broadcast.
        /// </summary>
        public void SetExternallyPaused(bool paused)
        {
            if (_externallyPaused == paused)
            {
                return;
            }

            _externallyPaused = paused;
            ApplySimulationGate();
        }

        /// <summary>Binds a world and starts the state machine.</summary>
        /// <param name="world">The simulation to drive.</param>
        public void Setup(World world)
        {
            World = world ?? throw new ArgumentNullException(nameof(world));
            _isAuthority = _network.IsHost;

            AttachWorldReplication();
            World.Initialize(_isAuthority, _network.LocalPeerId, _network.SortedPlayers());
            ReserveRespawnTables(World.Ships.Count);

            ResetTimers();

            // The world is announced to clients exactly once, from World.StartMatch, so every
            // peer builds its entities from a single authoritative layout.
            _diagnostics.MatchSetUp(_network.LocalPeerId, _isAuthority, _network.Players.Count);
            SetMatchState(_isAuthority ? MatchState.PlayersJoining : MatchState.Loading);
        }

        /// <summary>
        /// Advances the match by one fixed step. Call this instead of ticking the world
        /// directly - the director decides when the simulation runs.
        /// </summary>
        /// <param name="delta">The fixed time step, in seconds.</param>
        public void Tick(float delta)
        {
            if (World is null || _firstMatchCancelled)
            {
                return;
            }

            // Constrained offline: the world is already frozen by the simulation gate, but the
            // clocks, countdown and respawn logic live here and would otherwise keep advancing
            // behind the Guide. An online match deliberately keeps running.
            if (_externallyPaused && ConstrainFreezesSimulation())
            {
                return;
            }

            if (!_isAuthority)
            {
                // Clients only tick the world so interpolation and local prediction advance;
                // all authoritative outcomes arrive from the host.
                World.Tick(delta);

                // The match clock is host-owned, but it has to keep moving locally between the
                // host's updates or the HUD timer sits frozen on the client.
                if (MatchState.HasMatchState(MatchState.Running))
                {
                    ElapsedMatchTime += delta;
                }

                return;
            }

            if (!MatchState.HasMatchState(MatchState.MatchComplete))
            {
                TickShipDestroyedLogic();
            }

            if (MatchState.HasMatchState(MatchState.PlayersJoining))
            {
                HandlePlayersLoading(delta);
            }
            else if (MatchState.HasMatchState(MatchState.Starting))
            {
                HandleStarting();
            }
            else if (MatchState.HasMatchState(MatchState.Running))
            {
                HandleRunning(delta);
            }

            // A first match cancelled in this step runs no timer and no respawn.
            if (_firstMatchCancelled)
            {
                return;
            }

            // Timers expire after the phase handlers, matching Godot's parent-before-children
            // physics processing order.
            TickPhaseTimers(delta);
            TickShipRespawns(delta);
        }

        public void Dispose()
        {
            _network.MatchStateChanged -= OnRemoteMatchStateChanged;
            _network.CountdownChanged -= OnRemoteCountdownChanged;
            _network.MatchClockReceived -= OnRemoteMatchClock;
            _network.MatchCompletedReceived -= OnRemoteMatchCompleted;
            _network.MatchCanceledReceived -= OnRemoteMatchCanceled;
            _network.ScoreUpdatedReceived -= OnRemoteScoreUpdated;
            _network.ShipInputReceived -= OnShipInputReceived;
            _network.PlayerLeft -= OnPlayerLeft;
            DetachWorldReplication();
        }

        /// <summary>
        /// The XBOX rules ask a constrained title to pause, but a networked match is shared: a
        /// constrained host that stops simulating halts the match for every other player.
        /// Online sessions therefore keep simulating, and only offline play freezes.
        /// </summary>
        private bool ConstrainFreezesSimulation() => _network.IsOffline;

        // --- Input relay --------------------------------------------------------

        private void OnShipInputReceived(int peerId, Vector2 movement, Vector2 fire, bool deployMine, int sequence)
        {
            if (!_isAuthority || World is null)
            {
                return;
            }

            World.GetShipFor(peerId)?.UpdateRemoteInput(movement, fire, deployMine, sequence);
        }

        private void OnPlayerLeft(int peerId)
        {
            if (!_isAuthority)
            {
                CheckForAuthorityLeft(peerId);
                return;
            }

            if (World is null)
            {
                return;
            }

            // A cancelled first match never runs, so a later departure changes nothing in it:
            // no ship goes, and nobody is left standing as its winner.
            if (_firstMatchCancelled)
            {
                return;
            }

            // A chosen player who leaves before the first match runs cancels that match.
            if (_firstMatchCohort is { IsPending: true })
            {
                CancelFirstMatch();
                return;
            }

            var ship = World.GetShipFor(peerId);
            if (ship is not null)
            {
                // Purge any pending respawn so a player who leaves mid-respawn is not
                // resurrected.
                CancelShipRespawn(ship.UniqueId);
            }

            World.RemoveShipFor(peerId);
            CheckForLastPlayerStanding();
        }

        // --- Replication seam ---------------------------------------------------
        // The replication layer implements these in another part of this class. Without an
        // implementation the compiler removes every call, arguments included.

        /// <summary>Connects the world's replication to the network, before the world is built.</summary>
        partial void AttachWorldReplication();

        /// <summary>Disconnects the world's replication when the match is disposed.</summary>
        partial void DetachWorldReplication();

        /// <summary>Sends a world snapshot, at <see cref="NetworkRates.WorldSnapshotsPerSecond"/>.</summary>
        partial void ReplicateWorldSnapshot();

        /// <summary>Announces a ship's death.</summary>
        partial void ReplicateShipDestroyed(Ship ship);

        /// <summary>Announces a ship's respawn at a host-chosen point.</summary>
        partial void ReplicateShipRespawned(Ship ship, Vector2 spawnPoint);

        /// <summary>
        /// A one-shot countdown replacing a Godot <c>Timer</c> node in physics process mode.
        /// A struct, so the director owns the storage outright and there is nothing to free.
        /// </summary>
        private struct PhaseTimer
        {
            private bool _running;

            /// <summary>Seconds left before this timer expires.</summary>
            public float Remaining { get; private set; }

            public void Start(float duration)
            {
                Remaining = duration;
                _running = true;
            }

            public void Stop()
            {
                Remaining = 0.0f;
                _running = false;
            }

            /// <summary>Advances the countdown, returning true on the step it expires.</summary>
            public bool Tick(float delta)
            {
                if (!_running)
                {
                    return false;
                }

                Remaining -= delta;
                if (Remaining > 0.0f)
                {
                    return false;
                }

                // One-shot: stop before reporting, so a handler that restarts the timer is not
                // immediately overwritten.
                Stop();
                return true;
            }
        }
    }
}
