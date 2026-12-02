// The outcome lines of the player's activity and recent players: writes, their counts, and each batch add and send.
#nullable enable

using NetRumble.Core.Online;
using NetRumble.Platform;

namespace NetRumble.Startup
{
    /// <summary>
    /// Turns the results of the player's activity and of the recent players into outcome lines, through
    /// <see cref="OutcomeLog"/>. Each method writes the line of one result or event.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each write of the activity gets one line when it ends, with its attempt:
    /// 1 for the first write of a wanted state, 2 and more for each try after a failed answer. At the end of the game,
    /// one line counts the writes that began and that ended, so a log reader sees a write that never answered.
    /// </para>
    /// <para>
    /// A line never holds a connection string, a group ID, an Xbox user ID or a name:
    /// the activity's lines give the restriction and the numbers of players, and the recent players'
    /// lines give counts and statuses.
    /// </para>
    /// </remarks>
    internal static class ActivityOutcomes
    {
        private const string ActivityArea = "activity";
        private const string RecentPlayersArea = "recent-players";

        /// <summary>
        /// The end of one write of the activity: a publish with its restriction and
        /// its numbers of players, a clear with its reason, a failure with its status,
        /// or the answer of a write for an earlier account, which the publisher ignored.
        /// </summary>
        public static void WriteEnded(ActivityWriteResult result)
        {
            var step = result.Kind == ActivityWriteKind.Publish ? "publish" : "clear";
            var attempt = OutcomeFact.Count("attempt", result.Attempt);

            if (result.ForEarlierAccount)
            {
                OutcomeLog.Write(
                    ActivityArea,
                    step,
                    "ignored",
                    OutcomeFact.Status(result.Outcome.Status),
                    OutcomeFact.Word("reason", "earlier-account"),
                    attempt);
                return;
            }

            if (!result.Outcome.Succeeded)
            {
                OutcomeLog.Write(ActivityArea, step, "failed", OutcomeFact.Status(result.Outcome.Status), attempt);
                return;
            }

            if (result.Kind == ActivityWriteKind.Publish)
            {
                OutcomeLog.Write(
                    ActivityArea,
                    step,
                    "worked",
                    OutcomeFact.Name("audience", result.JoinRestriction.ToString()),
                    OutcomeFact.Count("players", result.CurrentPlayers),
                    OutcomeFact.Count("max-players", result.MaxPlayers),
                    attempt);
                return;
            }

            OutcomeLog.Write(
                ActivityArea,
                step,
                "worked",
                OutcomeFact.Word("reason", OutcomeLog.WordOf(result.ClearReason.ToString())),
                attempt);
        }

        /// <summary>
        /// At the end of the game: the writes of the activity that began, that ended, and that were still open.
        /// </summary>
        public static void WritesCounted(int begun, int ended)
            => OutcomeLog.Write(
                ActivityArea,
                "writes",
                "counted",
                OutcomeFact.Count("begun", begun),
                OutcomeFact.Count("ended", ended),
                OutcomeFact.Count("open", begun - ended));

        /// <summary>
        /// Other players of the session went into the batch of recent players: how many in one pass. Never an ID.
        /// </summary>
        public static void RecentPlayersAdded(int count)
            => OutcomeLog.Write(RecentPlayersArea, "batch", "added", OutcomeFact.Count("count", count));

        /// <summary>A send of the batch of recent players ended, with its status.</summary>
        public static void RecentPlayersFlushEnded(PlatformResult result)
            => OutcomeLog.Write(RecentPlayersArea, "flush", "ended", OutcomeFact.Status(result.Status));
    }
}
