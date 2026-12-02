// What the achievement reports to XBOX services tell the outcome lines: each report's end, manager step and catch-up.
#nullable enable

using System;
using NetRumble.Platform;

namespace NetRumble.Adapters.Xbox
{
    /// <summary>The path of one report of the percent of an achievement.</summary>
    public enum AchievementReportPath : byte
    {
        /// <summary>The Achievements Manager of XBOX services, after its first sync of the player.</summary>
        Manager,

        /// <summary>The plain call of XBOX services, while the manager has not synced the player.</summary>
        Call,

        /// <summary>
        /// No call: the synced cache of the Achievements Manager holds the achievement unlocked,
        /// or at the percent or more, so the report ends as kept at once.
        /// </summary>
        Cache,
    }

    /// <summary>How one report ended.</summary>
    public enum AchievementReportOutcome : byte
    {
        /// <summary>
        /// XBOX services took the percent. With no connection,
        /// the system keeps it and sends it when the connection comes back.
        /// </summary>
        Worked,

        /// <summary>
        /// XBOX services have this percent or more already,
        /// or the achievement is unlocked, so the report changed nothing.
        /// </summary>
        Kept,

        /// <summary>The report failed, or could not start. The reporter tries it again at a later catch-up.</summary>
        Failed,
    }

    /// <summary>The end of one report: the achievement, its percent, the path, how it ended, and why.</summary>
    public readonly struct AchievementReportEnd
    {
        /// <param name="id">The ID of the achievement on the title, 1 to 10.</param>
        /// <param name="percent">The percent of the report, 1 to 100.</param>
        /// <param name="path">The path of the report.</param>
        /// <param name="outcome">How the report ended.</param>
        /// <param name="code">The HRESULT of the GDK call, or 0 when no GDK call answered.
        /// On the path <see cref="AchievementReportPath.Cache"/>, 0: the read of the cache worked.</param>
        /// <param name="status">Why a report that no GDK call answered could not start, or Ok.</param>
        public AchievementReportEnd(
            int id,
            int percent,
            AchievementReportPath path,
            AchievementReportOutcome outcome,
            int code,
            PlatformStatus status)
        {
            Id = id;
            Percent = percent;
            Path = path;
            Outcome = outcome;
            Code = code;
            Status = status;
        }

        /// <summary>
        /// The ID of the achievement on the title, 1 to 10. A constant of the title, never an identity.
        /// </summary>
        public int Id { get; }

        /// <summary>The percent of the report, 1 to 100. 100 unlocks the achievement.</summary>
        public int Percent { get; }

        /// <summary>The path of the report.</summary>
        public AchievementReportPath Path { get; }

        /// <summary>How the report ended.</summary>
        public AchievementReportOutcome Outcome { get; }

        /// <summary>
        /// The HRESULT of the GDK call that ended the report, or 0 when no GDK call answered.
        /// On the path <see cref="AchievementReportPath.Cache"/>, 0: the read of the cache worked.
        /// </summary>
        public int Code { get; }

        /// <summary>
        /// Why a report that no GDK call answered could not start, such as no services context; Ok otherwise.
        /// </summary>
        public PlatformStatus Status { get; }
    }

    /// <summary>A step of the Achievements Manager of XBOX services for the game's player.</summary>
    public enum AchievementManagerStepKind : byte
    {
        /// <summary>The manager took the player, and its first sync of the player's achievements runs.</summary>
        Added,

        /// <summary>
        /// The manager refused the player. The reports stay on the plain call until the next trigger.
        /// </summary>
        AddFailed,

        /// <summary>The first sync ended, so the reports use the manager.</summary>
        Synced,

        /// <summary>The work of the manager failed, so the reporter took the player out of it.</summary>
        Failed,

        /// <summary>
        /// The first sync did not end within its limit, so the reporter took the player out of the manager.
        /// </summary>
        TimedOut,

        /// <summary>
        /// The reporter took the player out of the manager:
        /// another player came, the user's handle closes, or the game ends.
        /// </summary>
        Removed,

        /// <summary>
        /// The game ends while the first sync of the player still runs.
        /// The reporter takes the player out of the manager next.
        /// </summary>
        SyncNotEnded,
    }

    /// <summary>Why the reporter took the player out of the Achievements Manager.</summary>
    public enum AchievementManagerRemoval : byte
    {
        /// <summary>No removal; the step is not <see cref="AchievementManagerStepKind.Removed"/>.</summary>
        None,

        /// <summary>
        /// The main menu opened for another player, or the XBOX user is no longer the player of the menu.
        /// </summary>
        PlayerChanged,

        /// <summary>The game removes the XBOX user, so the handle of the user closes.</summary>
        UserClosing,

        /// <summary>The game ends, and XBOX services clean up next.</summary>
        End,
    }

    /// <summary>One step of the Achievements Manager, with its HRESULT and the time since the add.</summary>
    public readonly struct AchievementManagerStep
    {
        /// <param name="kind">The step.</param>
        /// <param name="code">The HRESULT of a failed step, or 0.</param>
        /// <param name="sinceAdd">The time from the add to the end of the first sync,
        /// or to its failure; zero for the other steps.</param>
        /// <param name="removal">Why the reporter took the player out of the manager,
        /// for <see cref="AchievementManagerStepKind.Removed"/>.</param>
        public AchievementManagerStep(
            AchievementManagerStepKind kind,
            int code,
            TimeSpan sinceAdd,
            AchievementManagerRemoval removal)
        {
            Kind = kind;
            Code = code;
            SinceAdd = sinceAdd;
            Removal = removal;
        }

        /// <summary>The step.</summary>
        public AchievementManagerStepKind Kind { get; }

        /// <summary>The HRESULT of a failed step, or 0.</summary>
        public int Code { get; }

        /// <summary>
        /// The time from the add to the end of the first sync, or to its failure; zero for the other steps.
        /// </summary>
        public TimeSpan SinceAdd { get; }

        /// <summary>
        /// Why the reporter took the player out of the manager, for <see cref="AchievementManagerStepKind.Removed"/>.
        /// </summary>
        public AchievementManagerRemoval Removal { get; }
    }

    /// <summary>What started a catch-up, which reports achievements again.</summary>
    public enum AchievementCatchUpTrigger : byte
    {
        /// <summary>The manager ended its first sync of the player.</summary>
        ManagerSynced,

        /// <summary>The connection gate stopped saying that the device is surely offline.</summary>
        Connection,

        /// <summary>A match ended with its results, and the last report of an achievement had failed.</summary>
        MatchEnd,
    }
}
