// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/MatchDirector.cs at ff49202 (MIT).
// Ported from Godot NetRumble match_director.gd.
#nullable enable

namespace NetRumble.Core
{
    public sealed partial class MatchDirector
    {
        private void HandlePlayersLoading(float delta)
        {
            // Players can keep flying while others finish loading.
            World!.Tick(delta);

            // The first match of a Quick Match play session starts only with exactly its chosen
            // players, all of them loaded. The roster alone is not the proof, so the gate reads the
            // lobby and the network again at each step, also the step that starts the match.
            if (IsFirstMatchCohortLost())
            {
                CancelFirstMatch();
                return;
            }

            if (!EveryPlayerInGame())
            {
                // This barrier blocks the whole match on a single missing in-game flag, so
                // the breadcrumb names each missing peer, at an interval rather than per step.
                _loadingBreadcrumbTimer += delta;

                if (_loadingBreadcrumbTimer >= LoadingBreadcrumbInterval)
                {
                    _loadingBreadcrumbTimer = 0.0f;
                    ReportPlayersStillLoading();
                }

                return;
            }

            _diagnostics.AllPlayersLoaded(_network.Players.Count);

            // Single round setup: the world picks every spawn point once here, hands the
            // finished layout to the clients, and nothing is repositioned again until the
            // match is over. The countdown then runs on that final layout.
            World.StartMatch();
            SetMatchState(MatchState.Starting);
        }

        private bool EveryPlayerInGame()
        {
            foreach (var player in _network.Players)
            {
                if (!player.InGame)
                {
                    return false;
                }
            }

            return true;
        }

        // The first match still holds its chosen players, and one of them is no longer here.
        private bool IsFirstMatchCohortLost() => _firstMatchCohort is { IsPending: true } cohort && !cohort.IsIntact();

        /// <summary>
        /// A chosen player of the first match was lost before the match ran. The match is cancelled,
        /// never started with fewer players: its timers stop, the simulation freezes, and the gate
        /// reports the loss, so that the Quick Match ends with the reason.
        /// </summary>
        private void CancelFirstMatch()
        {
            _firstMatchCancelled = true;
            _loadingTimer.Stop();
            _startingTimer.Stop();
            ApplySimulationGate();
            _firstMatchCohort?.Fail();
        }

        private void ReportPlayersStillLoading()
        {
            foreach (var player in _network.Players)
            {
                if (!player.InGame)
                {
                    _diagnostics.PlayerStillLoading(player.PeerId, _network.Players.Count);
                }
            }
        }

        private void HandleStarting()
        {
            StartingTimeRemaining = _startingTimer.Remaining;
            BroadcastCountdown(StartingTimeRemaining);
        }

        private void HandleRunning(float delta)
        {
            ElapsedMatchTime += delta;
            World!.Tick(delta);

            _worldUpdateTimer += delta;
            if (_worldUpdateTimer >= 1.0f / NetworkRates.WorldSnapshotsPerSecond)
            {
                _worldUpdateTimer = 0.0f;
                ReplicateWorldSnapshot();
            }

            _clockBroadcastTimer += delta;
            if (_clockBroadcastTimer >= 1.0f / NetworkRates.MatchClockBroadcastsPerSecond)
            {
                _clockBroadcastTimer = 0.0f;
                _network.BroadcastMatchClock(ElapsedMatchTime);
            }

            CheckForMatchTimeLimitMet();
        }
    }
}
