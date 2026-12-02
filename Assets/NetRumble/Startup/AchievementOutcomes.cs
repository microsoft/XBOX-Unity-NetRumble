// The outcome lines of the achievements: each percent, report to XBOX services, Achievements Manager step and catch-up.
#nullable enable

using System;
using NetRumble.Adapters.Xbox;
using NetRumble.Game.Profile;

namespace NetRumble.Startup
{
    /// <summary>
    /// Turns the announcements of the achievement tracker and the events of
    /// the XBOX reporter into outcome lines, through <see cref="OutcomeLog"/>.
    /// </summary>
    /// <remarks>
    /// A line gives the ID of the achievement on the title, 1 to 10, its percent, 1 to 100, the path of a report,
    /// its HRESULT, and counts and times. All are fixed numbers and words of the title, never an identity.
    /// An announcement comes when a percent rises above the last percent that the tracker announced in the session,
    /// and for each achievement above 0 percent when the main menu loads a player's counters.
    /// </remarks>
    internal static class AchievementOutcomes
    {
        private const string Area = "achievements";

        /// <summary>The tracker announced the percent of an achievement.</summary>
        public static void ProgressChanged(AchievementId id, int percent)
            => OutcomeLog.Write(
                Area,
                "progress",
                "announced",
                OutcomeFact.Count("id", (int)id),
                OutcomeFact.Count("percent", percent));

        /// <summary>
        /// Writes a line for each report, each step of the Achievements Manager and each catch-up of the reporter.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="reporter"/> is null.</exception>
        public static void Follow(XboxAchievementReporter reporter)
        {
            if (reporter is null)
            {
                throw new ArgumentNullException(nameof(reporter));
            }

            reporter.ReportEnded += ReportEnded;
            reporter.ManagerStepped += ManagerStepped;
            reporter.CaughtUp += CaughtUp;
        }

        private static void ReportEnded(AchievementReportEnd end)
        {
            var id = OutcomeFact.Count("id", end.Id);
            var percent = OutcomeFact.Count("percent", end.Percent);
            var path = OutcomeFact.Word("path", PathWord(end.Path));
            var outcome = end.Outcome switch
            {
                AchievementReportOutcome.Worked => "worked",
                AchievementReportOutcome.Kept => "kept",
                _ => "failed",
            };

            // A report that no GDK call answered says why it could not start, in place of an HRESULT.
            var reason = end.Code == 0 && end.Outcome == AchievementReportOutcome.Failed
                ? OutcomeFact.Status(end.Status)
                : OutcomeFact.Code(end.Code);
            OutcomeLog.Write(Area, "report", outcome, id, percent, path, reason);
        }

        private static void ManagerStepped(AchievementManagerStep step)
        {
            switch (step.Kind)
            {
                case AchievementManagerStepKind.Added:
                    OutcomeLog.Write(Area, "manager-add", "worked");
                    break;

                case AchievementManagerStepKind.AddFailed:
                    OutcomeLog.Write(Area, "manager-add", "failed", OutcomeFact.Code(step.Code));
                    break;

                case AchievementManagerStepKind.Synced:
                    OutcomeLog.Write(Area, "manager-sync", "worked", OutcomeFact.Milliseconds(step.SinceAdd));
                    break;

                case AchievementManagerStepKind.Failed:
                    OutcomeLog.Write(
                        Area,
                        "manager-sync",
                        "failed",
                        OutcomeFact.Code(step.Code),
                        OutcomeFact.Milliseconds(step.SinceAdd));
                    break;

                case AchievementManagerStepKind.TimedOut:
                    OutcomeLog.Write(Area, "manager-sync", "timed-out", OutcomeFact.Milliseconds(step.SinceAdd));
                    break;

                case AchievementManagerStepKind.Removed:
                    OutcomeLog.Write(
                        Area,
                        "manager-removal",
                        "worked",
                        OutcomeFact.Word("reason", RemovalWord(step.Removal)));
                    break;

                case AchievementManagerStepKind.SyncNotEnded:
                    OutcomeLog.Write(Area, "manager-sync", "not-ended");
                    break;
            }
        }

        private static void CaughtUp(AchievementCatchUpTrigger trigger, int reported)
            => OutcomeLog.Write(
                Area,
                "catch-up",
                "worked",
                OutcomeFact.Count("reported", reported),
                OutcomeFact.Word("trigger", TriggerWord(trigger)));

        private static string RemovalWord(AchievementManagerRemoval removal) => removal switch
        {
            AchievementManagerRemoval.PlayerChanged => "player-changed",
            AchievementManagerRemoval.UserClosing => "user-closing",
            AchievementManagerRemoval.End => "end",
            _ => "none",
        };

        private static string TriggerWord(AchievementCatchUpTrigger trigger) => trigger switch
        {
            AchievementCatchUpTrigger.ManagerSynced => "manager-synced",
            AchievementCatchUpTrigger.Connection => "connection",
            _ => "match-end",
        };

        private static string PathWord(AchievementReportPath path) => path switch
        {
            AchievementReportPath.Manager => "manager",
            AchievementReportPath.Cache => "cache",
            _ => "call",
        };
    }
}
