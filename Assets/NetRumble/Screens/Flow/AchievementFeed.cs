// Tells the achievement counters what the local player does in each match of a play flow, and keeps each match.
// Ported from Godot NetRumble services.gd, world.gd and match_director.gd.
#nullable enable

using System;
using NetRumble.Core;
using NetRumble.Core.Net;
using NetRumble.Core.Tuning;
using NetRumble.Game.Gameplay;
using NetRumble.Game.Profile;
using NetRumble.Platform.Identity;

namespace NetRumble.Screens.Flow
{
    /// <summary>
    /// Tells the signed-in player's achievement counters what the local player does in each match of one play flow, and
    /// keeps each match that ends with results in them, Practice too, as Godot NetRumble does.
    /// </summary>
    /// <remarks>
    /// <para>
    /// For each match, the feed follows what only the local player's device knows:
    /// the world's weapon fired, pickup collected, asteroid broken and ship destroyed of the local player,
    /// and the director's start of the match and its score updates, where a kill gives the local player +1.
    /// A buff counts by its buff type, through the pickup library. The world and the director raise these
    /// on every peer, so a client counts its own player, and a host never counts for another player.
    /// </para>
    /// <para>
    /// When the flow shows the results of a match, the feed gives the counters the local player's place, the number of
    /// players and the number of human players, once, and then writes the counters to the player's saves, as Godot does
    /// after each match. A match that a player never finished loading has no results, so it adds no finished match.
    /// </para>
    /// <para>
    /// The counters take a count only while they belong to the flow's player and that player's saves are ready
    /// (<see cref="AchievementStore.TrackerFor"/>), so nothing counts for another player or during a suspend.
    /// </para>
    /// </remarks>
    internal sealed class AchievementFeed : IDisposable
    {
        private readonly PlayFlow _flow;
        private readonly PlatformUser _player;
        private readonly AchievementStore _store;
        private MatchSession? _session;
        private int _localPeerId;
        private MatchOutcome? _recorded;

        /// <param name="flow">The play flow, whose matches the feed follows.</param>
        /// <param name="player">The signed-in player, whose counters take the counts.</param>
        /// <param name="store">The store of the counters, which writes them to the player's saves.</param>
        public AchievementFeed(PlayFlow flow, PlatformUser player, AchievementStore store)
        {
            _flow = flow ?? throw new ArgumentNullException(nameof(flow));
            _player = player ?? throw new ArgumentNullException(nameof(player));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _flow.Changed += OnFlowChanged;
        }

        /// <summary>Stops following the flow and its match.</summary>
        public void Dispose()
        {
            _flow.Changed -= OnFlowChanged;
            Follow(null);
        }

        private void OnFlowChanged()
        {
            Follow(_flow.Match);

            if (_flow.State != PlayFlowState.Results
                || _flow.Outcome is not { Result: { } result } outcome
                || ReferenceEquals(outcome, _recorded))
            {
                return;
            }

            _recorded = outcome;
            RecordFinishedMatch(result);
        }

        // Moves the feed to the flow's match, or to none.
        private void Follow(MatchSession? session)
        {
            if (ReferenceEquals(session, _session))
            {
                return;
            }

            if (_session is { } old)
            {
                old.World.LocalWeaponFired -= OnWeaponFired;
                old.World.LocalPowerUpCollected -= OnPowerUpCollected;
                old.World.LocalAsteroidDestroyed -= OnAsteroidDestroyed;
                old.World.LocalShipDestroyed -= OnLocalShipDestroyed;
                old.Director.MatchStateChanged -= OnMatchStateChanged;
                old.Director.ScoreUpdated -= OnScoreUpdated;
            }

            _session = session;

            if (session is null)
            {
                return;
            }

            _localPeerId = session.Network.LocalPeerId;
            session.World.LocalWeaponFired += OnWeaponFired;
            session.World.LocalPowerUpCollected += OnPowerUpCollected;
            session.World.LocalAsteroidDestroyed += OnAsteroidDestroyed;
            session.World.LocalShipDestroyed += OnLocalShipDestroyed;
            session.Director.MatchStateChanged += OnMatchStateChanged;
            session.Director.ScoreUpdated += OnScoreUpdated;
        }

        private AchievementTracker? Tracker() => _store.TrackerFor(_player);

        private void OnMatchStateChanged(MatchState state)
        {
            if (state.HasMatchState(MatchState.Running))
            {
                Tracker()?.BeginMatch();
            }
        }

        // A kill is the only score that gives a point, and the update names the peer that it belongs to.
        private void OnScoreUpdated(int peerId, int score, int delta)
        {
            if (delta > 0 && peerId == _localPeerId)
            {
                Tracker()?.NoteKill();
            }
        }

        private void OnLocalShipDestroyed() => Tracker()?.NoteDeath();

        private void OnWeaponFired(WeaponType weapon) => Tracker()?.NoteWeaponFired(weapon);

        private void OnPowerUpCollected(PowerUpType powerUp)
        {
            var definition = PickupLibrary.Get(powerUp);

            if (definition.Kind == PickupKind.Buff)
            {
                Tracker()?.NoteBuffCollected(definition.BuffGranted);
            }
        }

        private void OnAsteroidDestroyed() => Tracker()?.NoteAsteroidDestroyed();

        private void RecordFinishedMatch(MatchResult result)
        {
            if (Tracker() is not { } tracker
                || _flow.LocalPeerId is not { } localPeerId
                || result.StandingFor(localPeerId) is not { } standing)
            {
                return;
            }

            tracker.NoteMatchCompleted(_flow.Rules.ModeType, standing.Placement, result.Standings.Count, HumanCount());
            _store.Save();
        }

        // The players who are not bots, as Godot's match director counts them.
        private int HumanCount()
        {
            var count = 0;

            foreach (var player in _flow.Players)
            {
                if (!player.IsBot)
                {
                    count++;
                }
            }

            return count;
        }
    }
}
