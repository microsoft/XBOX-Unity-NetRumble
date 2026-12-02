// The score posts of a session without a leaderboard service: a post goes nowhere, and no submission shows.
#nullable enable

using System;

namespace NetRumble.Platform.Leaderboards
{
    /// <summary>
    /// The score posts of a session without a leaderboard service, such as a session in
    /// which the PlayFab adapter does not run. A post goes nowhere, and the last submission stays
    /// <see cref="ScoreSubmissionState.None"/>, so the Leaderboards screen shows no notice of it.
    /// </summary>
    /// <remarks>Such a session has no online play either, so no match of it posts a score.</remarks>
    public sealed class NoScorePosts : IScorePoster, IScoreSubmissions
    {
        /// <inheritdoc />
        public ScoreSubmission Last => default;

        /// <inheritdoc />
        /// <remarks>The last submission never changes, so this event never comes.</remarks>
        public event Action? Changed
        {
            add { }
            remove { }
        }

        /// <inheritdoc />
        public void Post(long score)
        {
        }
    }
}
