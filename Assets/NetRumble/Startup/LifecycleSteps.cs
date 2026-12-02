// The ordered steps of the suspend and of the resume, and the facts that a suspend leaves for the resume.
#nullable enable

using System;
using NetRumble.Platform;

namespace NetRumble.Startup
{
    /// <summary>
    /// The steps of a suspend, in the order in which they run. A part of the game joins a step
    /// with <c>GameLifecycle.OnSuspend</c>. The steps are the same for both kinds of a suspend
    /// (<see cref="SuspendKind"/>).
    /// </summary>
    /// <remarks>
    /// The saves come first, because they are the only work that must survive when the platform
    /// ends a suspended game. The online sessions end before the PlayFab adapter drops its own, so each
    /// flow hands its work to the shared cleanup while it still can. Zero is not a step, so an
    /// unset value never reads as one.
    /// </remarks>
    internal enum SuspendStep
    {
        /// <summary>Commit the player's saves while they are still bound.</summary>
        CommitSaves = 1,

        /// <summary>
        /// End the match and every online flow that runs, without a wait.
        /// At the sleep of a PC, an offline match pauses instead of ending.
        /// </summary>
        EndMatches,

        /// <summary>Tell the PlayFab adapter, which drops its online sessions at once.</summary>
        SuspendPlayFabAdapter,

        /// <summary>
        /// End the sign-in that runs, and let go of the saves. At the sleep of a PC, saves that are ready stay bound.
        /// </summary>
        EndSignIn,

        /// <summary>Stop every sound.</summary>
        StopAudio,
    }

    /// <summary>
    /// The steps of a resume, in the order in which they run, in the first update after the
    /// resume. A part of the game joins a step with <see cref="GameLifecycle.OnResume"/>.
    /// </summary>
    /// <remarks>Zero is not a step, so an unset value never reads as one.</remarks>
    internal enum ResumeStep
    {
        /// <summary>Check that the player's XBOX account is still signed in.</summary>
        CheckAccount = 1,

        /// <summary>Start the audio again, from a known state.</summary>
        RestartAudio,

        /// <summary>Show the screens that make sense after the suspend.</summary>
        ShowScreens,
    }

    /// <summary>
    /// What one part of the game did in a step of the suspend: words for the log, and whether a match ended.
    /// </summary>
    internal readonly struct SuspendStepResult
    {
        private SuspendStepResult(string summary, bool endedMatch)
        {
            Summary = summary;
            EndedMatch = endedMatch;
        }

        /// <summary>What the part did, in a few words for the log. It names no player and no ID.</summary>
        public string Summary { get; }

        /// <summary>True when the part ended a match that ran, so the player hears why after the resume.</summary>
        public bool EndedMatch { get; }

        /// <summary>The part did its work, and no match ended.</summary>
        public static SuspendStepResult Done(string summary)
            => new SuspendStepResult(Checked(summary), endedMatch: false);

        /// <summary>The part ended a match that ran.</summary>
        public static SuspendStepResult MatchEnded(string summary)
            => new SuspendStepResult(Checked(summary), endedMatch: true);

        private static string Checked(string summary)
            => string.IsNullOrWhiteSpace(summary)
                ? throw new ArgumentException("A step says what it did, for the log.", nameof(summary))
                : summary;
    }

    /// <summary>What the parts of the game need to know at a resume.</summary>
    internal readonly struct ResumeFacts
    {
        public ResumeFacts(SuspendKind kind, TimeSpan timeSuspended, bool matchEnded)
        {
            Kind = kind;
            TimeSuspended = timeSuspended;
            MatchEnded = matchEnded;
        }

        /// <summary>The kind of the suspend that ends: the platform's suspend, or the sleep of a PC.</summary>
        public SuspendKind Kind { get; }

        /// <summary>How long the game was suspended.</summary>
        public TimeSpan TimeSuspended { get; }

        /// <summary>True when the suspend ended a match, so the player hears why.</summary>
        public bool MatchEnded { get; }
    }
}
