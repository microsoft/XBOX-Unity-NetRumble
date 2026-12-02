// NetRumble's seams for score posts: each finished online match, and the last submission for the Leaderboards screen.
// Ported from Godot NetRumble leaderboard_service.gd and services.gd.
#nullable enable

using System;
using System.Globalization;

namespace NetRumble.Platform.Leaderboards
{
    /// <summary>Where the last score submission of the signed-in player is.</summary>
    /// <remarks>Zero is <see cref="None"/>, so an unset value never says that a score went anywhere.</remarks>
    public enum ScoreSubmissionState : byte
    {
        /// <summary>The player has posted no score in this session.</summary>
        None = 0,

        /// <summary>The score waits, or the poster checks the player's best score, or the post runs.</summary>
        Pending = 1,

        /// <summary>The leaderboard took the score. A read of the leaderboard can take a moment to show it.</summary>
        Submitted = 2,

        /// <summary>The score is not higher than the player's best score, so the poster did not post it.</summary>
        NotHigher = 3,

        /// <summary>The score did not reach the leaderboard. The poster never posts it later.</summary>
        Failed = 4,
    }

    /// <summary>
    /// The last score submission of the signed-in player: where it is, its score, and the best score that it met.
    /// </summary>
    public readonly struct ScoreSubmission
    {
        /// <param name="state">Where the submission is.</param>
        /// <param name="score">The score of the submission.</param>
        /// <param name="best">The player's best score that the poster knew,
        /// for <see cref="ScoreSubmissionState.NotHigher"/>; else 0.</param>
        public ScoreSubmission(ScoreSubmissionState state, long score, long best)
        {
            State = state;
            Score = score;
            Best = best;
        }

        /// <summary>
        /// Where the submission is. <see cref="ScoreSubmissionState.None"/> when the player has posted no score.
        /// </summary>
        public ScoreSubmissionState State { get; }

        /// <summary>The score of the submission.</summary>
        public long Score { get; }

        /// <summary>
        /// The player's best score that the poster knew, for <see cref="ScoreSubmissionState.NotHigher"/>; else 0.
        /// </summary>
        public long Best { get; }

        /// <summary>A text for a log line: the state and the numbers.</summary>
        public override string ToString()
            => State
                + ", score "
                + Score.ToString(CultureInfo.InvariantCulture)
                + ", best "
                + Best.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// NetRumble's seam for the posts of scores: the final score of the local player of each finished online
    /// match goes to the game's leaderboard, only when it is higher than the player's best score there.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. Only online matches post: Practice never does. A post needs the player's
    /// sign-in to the leaderboard's service, and it never starts one: a post is not a choice of the player.
    /// </para>
    /// <para>
    /// <see cref="Post"/> returns at once, and starts no work of a service in the call. The poster checks
    /// the player's best score first, one post at a time, and a later post waits for the one that runs.
    /// A post that fails, or that waits when the player changes, is dropped: the poster never sends it later.
    /// </para>
    /// <para>Call it on the game's main thread.</para>
    /// </remarks>
    public interface IScorePoster
    {
        /// <summary>Posts the final score of the local player of a finished online match.</summary>
        void Post(long score);
    }

    /// <summary>
    /// NetRumble's seam for the last score submission of the signed-in player, for the Leaderboards screen.
    /// </summary>
    /// <remarks>
    /// Call every member on the game's main thread. The poster raises <see cref="Changed"/> there,
    /// from its own update, and never while a call into it runs.
    /// </remarks>
    public interface IScoreSubmissions
    {
        /// <summary>
        /// The last submission of the signed-in player, or a submission with
        /// <see cref="ScoreSubmissionState.None"/> when that player has posted no score in this session.
        /// </summary>
        ScoreSubmission Last { get; }

        /// <summary>The last submission changed.</summary>
        event Action? Changed;
    }
}
