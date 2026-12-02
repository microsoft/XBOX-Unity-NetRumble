// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/MatchDirector.cs at ff49202 (MIT).
// Ported from Godot NetRumble match_director.gd.
#nullable enable

using System;
using NetRumble.Core.Collections;
using NetRumble.Core.Objects;

namespace NetRumble.Core
{
    public sealed partial class MatchDirector
    {
        private void TickShipDestroyedLogic()
        {
            _destroyedBuffer.Clear();

            foreach (var ship in World!.ShipValues)
            {
                if (ship.IsActive && ship.Health <= 0.0f)
                {
                    _destroyedBuffer.Add(ship);
                }
            }

            if (_destroyedBuffer.Count == 0)
            {
                return;
            }

            // Deterministic ordering so host and clients agree on scoring order.
            _destroyedBuffer.Sort(_shipOrder);

            var scoreDeaths = MatchState.HasMatchState(MatchState.Running);

            foreach (var ship in _destroyedBuffer)
            {
                ship.Die();
                ReplicateShipDestroyed(ship);

                if (scoreDeaths)
                {
                    UpdateScore(ship);
                }
            }

            if (scoreDeaths)
            {
                CheckForMatchScoreMet();
            }

            foreach (var ship in _destroyedBuffer)
            {
                if (!MatchState.HasMatchState(MatchState.MatchComplete))
                {
                    QueueShipRespawn(ship);
                }
            }
        }

        /// <summary>
        /// Killing yourself, or dying to anything that is not another player's projectile,
        /// costs a point instead of awarding one.
        /// </summary>
        private void UpdateScore(Ship ship)
        {
            Ship? killer = null;

            if (World!.GetGameObject(ship.LastDamagedById) is Projectile damager)
            {
                killer = World.GetShipById(damager.OwnerId);
            }

            if (killer is not null && !ReferenceEquals(killer, ship))
            {
                ApplyScoreDelta(killer.OwnerPeerId, 1);
            }
            else
            {
                ApplyScoreDelta(ship.OwnerPeerId, -1);
            }
        }

        private void ApplyScoreDelta(int peerId, int delta)
        {
            if (!_network.Players.TryGetValue(peerId, out var state))
            {
                return;
            }

            // Deaths cannot push a score below zero.
            if (delta < 0 && state.Score <= 0)
            {
                return;
            }

            state.Score = Math.Max(state.Score + delta, 0);
            _network.BroadcastScoreUpdated(peerId, state.Score, delta);
            ScoreChanged?.Invoke(peerId, state.Score);
            ScoreUpdated?.Invoke(peerId, state.Score, delta);
        }

        private void QueueShipRespawn(Ship ship) =>
            _shipRespawns[ship.UniqueId] = MatchTiming.ShipRespawnDelaySeconds;

        /// <summary>
        /// Gives the death and respawn tables room for every ship, so a death allocates
        /// nothing. Only the authority uses them, and a client's world has no ships at setup.
        /// </summary>
        private void ReserveRespawnTables(int shipCount)
        {
            _shipRespawns.EnsureCapacity(shipCount);
            ListCapacity.Reserve(_respawnIds, shipCount);
            ListCapacity.Reserve(_expiredRespawns, shipCount);
            ListCapacity.Reserve(_destroyedBuffer, shipCount);
        }

        private void TickShipRespawns(float delta)
        {
            if (_shipRespawns.Count == 0)
            {
                return;
            }

            // Respawn countdowns are frozen between match phases, as the GDScript paused each
            // respawn Timer whenever the simulation gate closed. Without this a player
            // destroyed just before the match ends would respawn during the results screen.
            if (!StateRunsSimulation())
            {
                return;
            }

            // The ids are copied first because Unity's class library, unlike .NET Core,
            // refuses a dictionary write while that dictionary is being enumerated.
            _respawnIds.Clear();

            foreach (var pair in _shipRespawns)
            {
                _respawnIds.Add(pair.Key);
            }

            _expiredRespawns.Clear();

            foreach (var shipId in _respawnIds)
            {
                var remaining = _shipRespawns[shipId] - delta;
                _shipRespawns[shipId] = remaining;

                if (remaining <= 0.0f)
                {
                    _expiredRespawns.Add(shipId);
                }
            }

            foreach (var shipId in _expiredRespawns)
            {
                _shipRespawns.Remove(shipId);
                RespawnShip(shipId);
            }
        }

        private void RespawnShip(int shipId)
        {
            if (World is null || MatchState.HasMatchState(MatchState.MatchComplete))
            {
                return;
            }

            var ship = World.GetShipById(shipId);
            if (ship is null)
            {
                return;
            }

            var spawnPoint = World.FindSpawnPoint(ship.Radius);
            World.RespawnShip(ship, spawnPoint);

            ReplicateShipRespawned(ship, spawnPoint);
        }

        private void CancelShipRespawn(int shipId) => _shipRespawns.Remove(shipId);
    }
}
