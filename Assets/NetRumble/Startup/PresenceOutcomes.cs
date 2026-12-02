// The outcome lines of the player's rich presence: each write, and the counts of writes to XBOX services at the end.
#nullable enable

using NetRumble.Core.Online;

namespace NetRumble.Startup
{
    /// <summary>
    /// Turns the results of the player's presence into outcome lines,
    /// through <see cref="OutcomeLog"/>. Each method writes the line of one result.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each write gets one line when it ends, with the state that it set and its writer:
    /// <c>xbox</c> for XBOX services. At the end of the game, one line counts the writes to
    /// XBOX services that began and that ended, so a log reader sees a write that never answered.
    /// </para>
    /// <para>
    /// A line never holds an Xbox user ID, a name or the raw detail of a result: it gives the state,
    /// the status and words.
    /// </para>
    /// </remarks>
    internal static class PresenceOutcomes
    {
        private const string PresenceArea = "presence";

        /// <summary>The end of one write of the presence to XBOX services.</summary>
        public static void XboxWriteEnded(PresenceWriteResult result) => WriteEnded("xbox", result);

        /// <summary>
        /// At the end of the game: the writes to XBOX services that began, that ended, and that were still open.
        /// </summary>
        public static void WritesCounted(int begun, int ended)
            => OutcomeLog.Write(
                PresenceArea,
                "writes",
                "counted",
                OutcomeFact.Count("begun", begun),
                OutcomeFact.Count("ended", ended),
                OutcomeFact.Count("open", begun - ended));

        /// <summary>
        /// The end of one write of the presence: it worked, it failed, or it ended for an earlier account.
        /// </summary>
        /// <param name="writer">The word of the writer, such as <c>xbox</c>.</param>
        private static void WriteEnded(string writer, PresenceWriteResult result)
        {
            var state = OutcomeFact.Name("state", result.State.ToString());
            var by = OutcomeFact.Word("writer", writer);

            if (result.ForEarlierAccount)
            {
                OutcomeLog.Write(
                    PresenceArea,
                    "set",
                    "ignored",
                    OutcomeFact.Status(result.Outcome.Status),
                    OutcomeFact.Word("reason", "earlier-account"),
                    state,
                    by);
                return;
            }

            if (!result.Outcome.Succeeded)
            {
                OutcomeLog.Write(PresenceArea, "set", "failed", OutcomeFact.Status(result.Outcome.Status), state, by);
                return;
            }

            OutcomeLog.Write(PresenceArea, "set", "worked", state, by);
        }
    }
}
