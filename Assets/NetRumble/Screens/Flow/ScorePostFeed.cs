// Posts the local player's final score of each online match that ends with results to the game's leaderboard.
// Ported from Godot NetRumble services.gd.
#nullable enable

using System;
using NetRumble.Platform.Leaderboards;

namespace NetRumble.Screens.Flow
{
    /// <summary>
    /// Posts the local player's final score of each match of one online play flow that ends with results to the game's
    /// leaderboard, once, when the flow shows the results.
    /// </summary>
    /// <remarks>
    /// Only the flows of online play make this feed, so Practice never posts, as in Godot NetRumble.
    /// A match that a player never finished loading has no results, so it posts nothing.
    /// Each device posts the score of its own player only. The poster decides whether the score goes:
    /// it posts only a score that is higher than the player's best score.
    /// </remarks>
    internal sealed class ScorePostFeed : IDisposable
    {
        private readonly PlayFlow _flow;
        private readonly IScorePoster _poster;
        private MatchOutcome? _posted;

        /// <param name="flow">The online play flow, whose matches end with results.</param>
        /// <param name="poster">The posts of the scores to the game's leaderboard.</param>
        public ScorePostFeed(PlayFlow flow, IScorePoster poster)
        {
            _flow = flow ?? throw new ArgumentNullException(nameof(flow));
            _poster = poster ?? throw new ArgumentNullException(nameof(poster));
            _flow.Changed += OnFlowChanged;
        }

        /// <summary>Stops following the flow.</summary>
        public void Dispose() => _flow.Changed -= OnFlowChanged;

        private void OnFlowChanged()
        {
            if (_flow.State != PlayFlowState.Results
                || _flow.Outcome is not { Result: { } result } outcome
                || ReferenceEquals(outcome, _posted))
            {
                return;
            }

            _posted = outcome;

            if (_flow.LocalPeerId is { } localPeerId && result.StandingFor(localPeerId) is { } standing)
            {
                _poster.Post(standing.Score);
            }
        }
    }
}
