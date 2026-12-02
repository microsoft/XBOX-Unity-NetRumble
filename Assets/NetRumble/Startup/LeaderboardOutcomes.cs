// The outcome lines of the leaderboard: its start, each read, the Xbox ID checks of its rows, and each score post.
#nullable enable

using NetRumble.Adapters.PlayFab;
using NetRumble.Platform;
using NetRumble.Platform.Leaderboards;

namespace NetRumble.Startup
{
    /// <summary>
    /// Writes the outcome lines of the leaderboard through <see cref="OutcomeLog"/>:
    /// the start of the PlayFab adapter's leaderboards, the end of each read of the top rows,
    /// the end of the checks of the rows' Xbox IDs, and the end of each post of a score.
    /// </summary>
    /// <remarks>
    /// A line gives counts of rows, fixed words, a platform status, and the PlayFab adapter's error code with its
    /// HRESULT, never a name, a score or an ID.
    /// </remarks>
    internal static class LeaderboardOutcomes
    {
        private const string Area = "leaderboard";

        /// <summary>The start of the PlayFab adapter's leaderboards, after the PlayFab adapter's own start.</summary>
        public static void Started(PlatformResult result)
        {
            if (result.Succeeded)
            {
                OutcomeLog.Write("startup", "leaderboards", "worked");
                return;
            }

            OutcomeLog.Write("startup", "leaderboards", "failed", OutcomeFact.Status(result.Status));
        }

        /// <summary>A read of the top rows ended: the rows that the screen got, or the reason of the failure.</summary>
        public static void ReadEnded(LeaderboardReadEnd end)
        {
            if (end.Status == PlatformStatus.Ok)
            {
                OutcomeLog.Write(
                    Area,
                    "read",
                    "worked",
                    OutcomeFact.Count("rows", end.Rows),
                    OutcomeFact.Count("left-out", end.LeftOut),
                    OutcomeFact.Count("skipped", end.Skipped));
                return;
            }

            if (end.KitError is { } kitError)
            {
                OutcomeLog.Write(
                    Area,
                    "read",
                    "failed",
                    OutcomeFact.Status(end.Status),
                    OutcomeFact.Name("kit", kitError),
                    OutcomeFact.Code(end.Code));
                return;
            }

            if (end.Skipped > 0)
            {
                OutcomeLog.Write(
                    Area,
                    "read",
                    "failed",
                    OutcomeFact.Status(end.Status),
                    OutcomeFact.Count("skipped", end.Skipped));
                return;
            }

            OutcomeLog.Write(Area, "read", "failed", OutcomeFact.Status(end.Status));
        }

        /// <summary>
        /// The checks of the Xbox IDs of the rows of a read ended:
        /// the rows that got View Profile, and the claims that did not.
        /// </summary>
        public static void ProfilesChecked(ProfileChecksEnd end)
            => OutcomeLog.Write(
                Area,
                "profiles",
                "checked",
                OutcomeFact.Count("confirmed", end.Confirmed),
                OutcomeFact.Count("rejected", end.Rejected),
                OutcomeFact.Count("failed", end.Failed));

        /// <summary>
        /// A read within the wait of the reads got the answer of the last read again,
        /// with no call: the rows of that answer, none after a failure, and its status.
        /// </summary>
        public static void ReadKept(LeaderboardReadEnd end)
            => OutcomeLog.Write(
                Area,
                "read",
                "kept",
                OutcomeFact.Count("rows", end.Rows),
                OutcomeFact.Status(end.Status));

        /// <summary>
        /// A post of a score ended: submitted, not higher than the player's best score, or failed, with its stage.
        /// </summary>
        public static void PostEnded(ScorePostEnd end)
        {
            if (end.State == ScoreSubmissionState.Submitted)
            {
                OutcomeLog.Write(Area, "post", "submitted");
                return;
            }

            var stage = OutcomeFact.Word("stage", StageWord(end.Stage));

            if (end.State == ScoreSubmissionState.NotHigher)
            {
                OutcomeLog.Write(Area, "post", "not-higher", stage);
                return;
            }

            if (end.KitError is { } kitError)
            {
                OutcomeLog.Write(
                    Area,
                    "post",
                    "failed",
                    stage,
                    OutcomeFact.Status(end.Status),
                    OutcomeFact.Name("kit", kitError),
                    OutcomeFact.Code(end.Code));
                return;
            }

            OutcomeLog.Write(Area, "post", "failed", stage, OutcomeFact.Status(end.Status));
        }

        private static string StageWord(ScorePostStage stage) => stage switch
        {
            ScorePostStage.Check => "check",
            ScorePostStage.Wait => "wait",
            ScorePostStage.Known => "known",
            ScorePostStage.Read => "read",
            _ => "post",
        };
    }
}
