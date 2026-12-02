// One match of the play flow: it makes the session, runs it on the match host, reports the local load, keeps its end.
#nullable enable

using System;
using NetRumble.Core;
using NetRumble.Core.Net;
using NetRumble.Game.Gameplay;
using NetRumble.Game.Input;

namespace NetRumble.Screens.Flow
{
    /// <summary>One match of the play flow: its session on the match host, and how the match ended.</summary>
    /// <remarks>
    /// <para>
    /// The director reports the states and the end of the match during a simulation step. So the run
    /// only keeps what it hears, and the flow reads it in its own update. Nothing tears the match
    /// down in the middle of its own step.
    /// </para>
    /// <para>
    /// The run reports the local player's load once the match is built, as Godot's gameplay screen does once
    /// its scene is built. Online, the host's director waits for each player's report before the round
    /// starts. Offline, the local player counts as loaded from the start.
    /// </para>
    /// </remarks>
    internal sealed class MatchRun : IDisposable
    {
        private readonly MatchHost _host;
        private bool _disposed;

        /// <param name="host">The match host. The run gives it the session, and stops it at the end.</param>
        /// <param name="setup">The network, the rules, the seed and the diagnostics of the match.</param>
        /// <param name="stage">What outlives the match: the content, the sounds and the parent object.</param>
        /// <param name="controls">The local player's Match actions. The flow turns them on.</param>
        public MatchRun(MatchHost host, MatchSetup setup, MatchStage stage, GameInputActions.MatchActions controls)
        {
            if (host == null)
            {
                throw new ArgumentNullException(nameof(host));
            }

            _host = host;
            Session = new MatchSession(setup, stage, controls);
            Session.Director.MatchStateChanged += OnMatchStateChanged;
            Session.Director.MatchCompleted += OnMatchCompleted;
            Session.Director.MatchCanceled += OnMatchCanceled;
            host.Run(Session);

            // Last: the host sends the layout as soon as every player has loaded, so this world must already take it.
            Session.Network.PublishLocalLoaded();
        }

        /// <summary>The running match.</summary>
        public MatchSession Session { get; }

        /// <summary>True once the match has left its loading states: it counts down, runs or is over.</summary>
        public bool HasLoaded { get; private set; }

        /// <summary>How the match ended, or null while it has not ended.</summary>
        public MatchOutcome? Outcome { get; private set; }

        /// <summary>
        /// Freezes the match from outside it, or thaws it: the platform's constrain freezes an offline match.
        /// It is no state of the match, so the flow sees no change.
        /// </summary>
        public void SetExternallyPaused(bool paused) => Session.Director.SetExternallyPaused(paused);

        /// <summary>
        /// Gives the match the power-up frequency from 0 to 1. The match reads it at each new wait for a pickup.
        /// </summary>
        public void SetPowerUpFrequency(float frequency) => Session.World.PowerUpFrequency = frequency;

        /// <summary>Stops the match, and lets go of its session.</summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Session.Director.MatchStateChanged -= OnMatchStateChanged;
            Session.Director.MatchCompleted -= OnMatchCompleted;
            Session.Director.MatchCanceled -= OnMatchCanceled;

            // Unity may have destroyed the host already, for example when the game quits.
            if (_host != null)
            {
                _host.Stop();
            }
            else
            {
                Session.Dispose();
            }
        }

        private void OnMatchStateChanged(MatchState state)
        {
            if (state.HasMatchState(MatchState.Starting)
                || state.HasMatchState(MatchState.Running)
                || state.HasMatchState(MatchState.MatchComplete))
            {
                HasLoaded = true;
            }
        }

        private void OnMatchCompleted(MatchResult result) => Outcome ??= MatchOutcome.Completed(result);

        private void OnMatchCanceled() => Outcome ??= MatchOutcome.Canceled;
    }
}
