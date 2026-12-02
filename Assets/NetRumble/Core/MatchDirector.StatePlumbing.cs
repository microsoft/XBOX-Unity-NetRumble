// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/MatchDirector.cs at ff49202 (MIT).
// Ported from Godot NetRumble match_director.gd.
#nullable enable

using System;
using NetRumble.Core.Net;

namespace NetRumble.Core
{
    public sealed partial class MatchDirector
    {
        private void SetMatchState(MatchState state)
        {
            if (MatchState == state)
            {
                return;
            }

            _diagnostics.MatchStateChanged(_network.LocalPeerId, MatchState, state, mirroredFromHost: false);

            var previous = MatchState;
            ExitMatchState(previous);
            MatchStateExited?.Invoke(previous);

            MatchState = state;
            ApplySimulationGate();

            if (_isAuthority)
            {
                _network.SetMatchState(state);
            }

            MatchStateChanged?.Invoke(state);
            EnterMatchState(state);
            MatchStateEntered?.Invoke(state);
        }

        private void EnterMatchState(MatchState state)
        {
            if (state.HasMatchState(MatchState.Running))
            {
                // Both peers restart the clock here; the host then keeps the client's copy
                // honest through BroadcastMatchClock.
                ElapsedMatchTime = 0.0f;
                _clockBroadcastTimer = 0.0f;
            }

            if (!_isAuthority)
            {
                return;
            }

            if (state.HasMatchState(MatchState.PlayersJoining))
            {
                _loadingTimer.Start(MatchTiming.SimulationDelayPlayersLoadingSeconds);
            }
            else if (state.HasMatchState(MatchState.Starting))
            {
                StartingTimeRemaining = MatchTiming.SimulationDelayStartingSeconds;
                _startingTimer.Start(MatchTiming.SimulationDelayStartingSeconds);
                BroadcastCountdown(StartingTimeRemaining);
            }
        }

        private void ExitMatchState(MatchState state)
        {
            if (state.HasMatchState(MatchState.PlayersJoining))
            {
                _loadingTimer.Stop();
            }
            else if (state.HasMatchState(MatchState.Starting))
            {
                _startingTimer.Stop();
                StartingTimeRemaining = 0.0f;
            }
        }

        private void ResetTimers()
        {
            ElapsedMatchTime = 0.0f;
            StartingTimeRemaining = 0.0f;
            _worldUpdateTimer = 0.0f;
            _clockBroadcastTimer = 0.0f;
            _loadingBreadcrumbTimer = 0.0f;
            _lastCountdownBroadcast = -1;

            _loadingTimer.Stop();
            _startingTimer.Stop();
            _shipRespawns.Clear();
        }

        private void TickPhaseTimers(float delta)
        {
            if (_loadingTimer.Tick(delta))
            {
                OnLoadingTimeout();
            }

            if (_startingTimer.Tick(delta))
            {
                OnStartingTimeout();
            }
        }

        private void OnLoadingTimeout()
        {
            if (!_isAuthority || !MatchState.HasMatchState(MatchState.PlayersJoining))
            {
                return;
            }

            // A player never finished loading. Move to a terminal state so this branch cannot
            // re-fire and spam the cancellation every step.
            SetMatchState(MatchState.MatchComplete);

            // The clients get no result for a match that never ran, so they hear of the cancel itself.
            _network.BroadcastMatchCanceled();
            MatchCanceled?.Invoke();
        }

        private void OnStartingTimeout()
        {
            if (!_isAuthority || !MatchState.HasMatchState(MatchState.Starting))
            {
                return;
            }

            // Checked again on the last edge before play: the chosen players must still be exactly whole.
            var chosenPlayers = _firstMatchCohort is { IsPending: true };
            if (chosenPlayers && !_firstMatchCohort!.IsIntact())
            {
                CancelFirstMatch();
                return;
            }

            // The ships already sit on their final spawn points; going live only has to thaw
            // the simulation, which ApplySimulationGate does.
            SetMatchState(MatchState.Running);

            // The hold on the chosen players ends once the first match runs; from now on a player
            // who leaves follows the ordinary rules.
            if (chosenPlayers)
            {
                _firstMatchCohort!.Consume();
            }
        }

        private bool StateRunsSimulation() =>
            MatchState.HasMatchState(MatchState.PlayersJoining)
            || MatchState.HasMatchState(MatchState.Running);

        /// <summary>
        /// The bodies are driven by the collision solver, so between match phases they have to
        /// be frozen explicitly rather than simply not being ticked.
        /// </summary>
        private void ApplySimulationGate()
        {
            if (World is null)
            {
                return;
            }

            // A cancelled first match stays frozen until its session closes it.
            if (_firstMatchCancelled)
            {
                World.SetSimulationRunning(false);
                return;
            }

            // The constrain freeze outranks the match phase, but only offline: freezing one
            // peer of a live session desyncs it, and freezing the host stops the match for all.
            if (_externallyPaused && ConstrainFreezesSimulation())
            {
                World.SetSimulationRunning(false);
                return;
            }

            if (!_isAuthority)
            {
                // Clients keep simulating so prediction stays warm, but they hold still
                // through the start countdown, or the local ship drifts from the host.
                World.SetSimulationRunning(!MatchState.HasMatchState(MatchState.Starting));
                return;
            }

            World.SetSimulationRunning(StateRunsSimulation());
        }

        private void OnRemoteCountdownChanged(int secondsRemaining)
        {
            if (!_isAuthority)
            {
                CountdownChanged?.Invoke(secondsRemaining);
            }
        }

        private void OnRemoteMatchClock(float elapsed)
        {
            if (!_isAuthority)
            {
                ElapsedMatchTime = elapsed;
            }
        }

        private void OnRemoteMatchStateChanged(MatchState state)
        {
            if (_isAuthority)
            {
                return;
            }

            _diagnostics.MatchStateChanged(_network.LocalPeerId, MatchState, state, mirroredFromHost: true);

            var previous = MatchState;
            ExitMatchState(previous);
            MatchStateExited?.Invoke(previous);

            MatchState = state;
            ApplySimulationGate();

            MatchStateChanged?.Invoke(state);
            EnterMatchState(state);
            MatchStateEntered?.Invoke(state);
        }

        private void OnRemoteMatchCompleted(MatchResult result)
        {
            if (_isAuthority)
            {
                return;
            }

            MirrorMatchEnd();
            MatchCompleted?.Invoke(result);
            MatchStateEntered?.Invoke(MatchState);
        }

        // The host canceled the match before it ran, so this client ends it as the host does: with no result.
        private void OnRemoteMatchCanceled()
        {
            if (_isAuthority)
            {
                return;
            }

            MirrorMatchEnd();
            MatchCanceled?.Invoke();
            MatchStateEntered?.Invoke(MatchState);
        }

        /// <summary>
        /// A client leaves its state for the host's end of the match, and its simulation gate follows.
        /// </summary>
        private void MirrorMatchEnd()
        {
            var previous = MatchState;
            ExitMatchState(previous);
            MatchStateExited?.Invoke(previous);

            MatchState = MatchState.MatchComplete;
            ApplySimulationGate();
        }

        // The host raises ScoreUpdated as it scores, so only a client takes the host's update.
        private void OnRemoteScoreUpdated(int peerId, int score, int delta)
        {
            if (_isAuthority)
            {
                return;
            }

            ScoreUpdated?.Invoke(peerId, score, delta);
        }

        private void BroadcastCountdown(float secondsRemaining)
        {
            var whole = (int)MathF.Ceiling(MathF.Max(secondsRemaining, 0.0f));
            if (whole == _lastCountdownBroadcast)
            {
                return;
            }

            _lastCountdownBroadcast = whole;
            _network.BroadcastCountdown(whole);
            CountdownChanged?.Invoke(whole);
        }
    }
}
