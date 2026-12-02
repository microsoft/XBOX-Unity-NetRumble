// The outcome lines of actions on another player: the end of each report and profile card, with no ID, name or reason.
#nullable enable

using NetRumble.Adapters.Xbox;

namespace NetRumble.Startup
{
    /// <summary>
    /// Writes the outcome lines of the actions on another player: the end of each report, and of each profile card.
    /// A line holds the status, the HRESULT and the time, never an Xbox ID, a name or the reason of a report.
    /// </summary>
    internal static class PlayerActionOutcomes
    {
        private const string ReportArea = "report";
        internal const string ProfileCardArea = "profile-card";

        /// <summary>
        /// A report ended, such as <c>report send worked ms=1250</c>
        /// or <c>report send failed status=TimedOut ms=30000</c>.
        /// </summary>
        public static void ReportEnded(XboxCallEnd end) => XboxCallOutcome.Write(ReportArea, "send", end);

        /// <summary>A profile card ended, such as <c>profile-card show worked ms=4200</c>.</summary>
        public static void ProfileCardEnded(XboxCallEnd end) => XboxCallOutcome.Write(ProfileCardArea, "show", end);
    }
}
