#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core;
using NetRumble.Core.Diagnostics;
using NetRumble.Core.Net;
using NetRumble.Core.Objects;
using NetRumble.Core.Tuning;
using NUnit.Framework;

namespace NetRumble.Tests.EditMode
{
    /// <summary>The host's match rules, in an offline match against one bot.</summary>
    public sealed class MatchRulesTests
    {
        private const float Step = 1.0f / MatchTiming.SimulationTicksPerSecond;
        private const float LethalDamage = 10_000.0f;

        private readonly List<(int PeerId, int Score, int Delta)> _scoreUpdates = new();

        private OfflineMatchNetwork _network = null!;
        private World _world = null!;
        private MatchDirector _director = null!;
        private MatchResult? _result;

        private PlayerState Local => _network.LocalPlayer!;

        private PlayerState Bot => _network.BotPlayers()[0];

        [TearDown]
        public void TearDown() => _director?.Dispose();

        [Test]
        public void KillGivesTheKillerOnePoint()
        {
            StartMatch(TuningLibrary.Deathmatch);
            var killer = ShipOf(Bot);

            Kill(ShipOf(Local), ShotFrom(killer));

            Assert.That(Bot.Score, Is.EqualTo(1));
            Assert.That(Local.Score, Is.EqualTo(0));
            Assert.That(_scoreUpdates, Is.EqualTo(new[] { (Bot.PeerId, 1, 1) }));
        }

        [Test]
        public void DeathDoesNotPushAScoreBelowZero()
        {
            StartMatch(TuningLibrary.Deathmatch);
            var ship = ShipOf(Local);

            Kill(ship, ship);

            Assert.That(Local.Score, Is.EqualTo(0));
            Assert.That(_scoreUpdates, Is.Empty);
        }

        [Test]
        public void ShipRespawnsAfterTheDelay()
        {
            StartMatch(TuningLibrary.Deathmatch);
            var ship = ShipOf(Local);

            Kill(ship, ship);
            Assert.That(ship.IsActive, Is.False);

            TickFor(MatchTiming.ShipRespawnDelaySeconds - 0.1f);
            Assert.That(ship.IsActive, Is.False);

            TickFor(0.2f);
            Assert.That(ship.IsActive, Is.True);
            Assert.That(ship.Health, Is.GreaterThan(0.0f));
        }

        [Test]
        public void TimeLimitEndsTheMatch()
        {
            const float timeLimit = 2.0f;
            StartMatch(TuningLibrary.Deathmatch.WithTimeLimit(timeLimit));

            TickFor(timeLimit - 0.1f);
            Assert.That(_result, Is.Null);

            TickFor(0.2f);
            Assert.That(_result, Is.Not.Null);
            Assert.That(_result!.Reason, Is.EqualTo(MatchEndReason.TimeLimit));
            Assert.That(_director.MatchState, Is.EqualTo(MatchState.MatchComplete));
        }

        // NUnit reuses one fixture instance for every test, so each test starts from here.
        private void StartMatch(GameModeConfig gameMode)
        {
            _scoreUpdates.Clear();
            _result = null;

            _network = new OfflineMatchNetwork(new PlayerState { DisplayName = "Player" });
            _network.SyncPracticeBots(1);
            _world = new World(randomSeed: 1, NullMatchDiagnostics.Instance);
            _director = new MatchDirector(_network, gameMode, NullMatchDiagnostics.Instance);
            _director.ScoreUpdated += (peerId, score, delta) => _scoreUpdates.Add((peerId, score, delta));
            _director.MatchCompleted += result => _result = result;
            _director.Setup(_world);

            var maxTicks = (int)((MatchTiming.SimulationDelayStartingSeconds + 1.0f) / Step);

            for (var tick = 0; !_director.IsRunning; tick++)
            {
                Assert.That(tick, Is.LessThan(maxTicks), "The match did not start.");
                _director.Tick(Step);
            }
        }

        private void TickFor(float seconds)
        {
            for (var elapsed = 0.0f; elapsed < seconds; elapsed += Step)
            {
                _director.Tick(Step);
            }
        }

        private Ship ShipOf(PlayerState player) => _world.GetShipFor(player.PeerId)!;

        // A pooled shot that the owner fired, as the scoring rule reads it.
        private Projectile ShotFrom(Ship owner)
        {
            foreach (var body in _world.GameObjects.Values)
            {
                if (body is Projectile { IsActive: false } shot)
                {
                    shot.SetOwnerShip(owner);
                    return shot;
                }
            }

            throw new InvalidOperationException("The world has no pooled projectile.");
        }

        // The director scores a death on its next step.
        private void Kill(Ship victim, GameObject source)
        {
            victim.SetInvulnerable(false);
            victim.TakeDamage(source, LethalDamage);
            _director.Tick(Step);
        }
    }
}
