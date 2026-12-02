// The outcome lines of the process lifecycle: sleep and wake, life cycle events, suspends, resumes and connection.
#nullable enable

using System;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Startup
{
    /// <summary>
    /// Turns the events of the process lifecycle into outcome lines, through <see cref="OutcomeLog"/>. Each method
    /// writes the line of one event, so that a log reader judges a sleep, a suspend and the resume.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The lines hold words, counts and times only. A notice is a word such as <c>sleep</c> or <c>wake-automatic</c>,
    /// its source is <c>windows</c>, <c>fake</c> or <c>test-key</c>, and the kind of a suspend is <c>suspend</c>
    /// or <c>sleep</c>. A console player writes the lines of its events in place of the lines of the notices:
    /// <c>suspend</c>, <c>resume</c>, <c>constrain</c> or <c>unconstrain</c>.
    /// Call it on the main thread.
    /// </para>
    /// </remarks>
    internal static class LifecycleOutcomes
    {
        internal const string Area = "lifecycle";
        private const string ConnectivityArea = "connectivity";
        private const string KeyPress = "key-press";
        private const string TestKey = "test-key";

        /// <summary>The state of the registration for Windows' notices of sleep and wake, once at the start.</summary>
        public static void SleepNoticesRegistered(SleepNoticesState state, int code)
        {
            switch (state)
            {
                case SleepNoticesState.Registered:
                    OutcomeLog.Write(Area, "sleep-notices", "registered");
                    return;

                case SleepNoticesState.Refused:
                    OutcomeLog.Write(Area, "sleep-notices", "not-registered", Reason(state), OutcomeFact.Code(code));
                    return;

                default:
                    OutcomeLog.Write(Area, "sleep-notices", "not-registered", Reason(state));
                    return;
            }
        }

        /// <summary>The main thread took a notice of sleep or wake.</summary>
        public static void NoticeReceived(SleepNotice notice, SleepNoticeSource source, bool onMainThread)
            => OutcomeLog.Write(
                Area,
                "notice",
                "received",
                NoticeFact(notice),
                SourceFact(source),
                ThreadFact(onMainThread));

        /// <summary>The test key of development builds was pressed.</summary>
        public static void KeyPressReceived()
            => OutcomeLog.Write(
                Area,
                "notice",
                "received",
                OutcomeFact.Word("notice", KeyPress),
                OutcomeFact.Word("source", TestKey),
                ThreadFact(onMainThread: true));

        /// <summary>
        /// The steps of the suspend of a sleep notice have run: how long after the notice they ended.
        /// </summary>
        public static void NoticeHandled(SleepNoticeSource source, TimeSpan afterNotice)
            => OutcomeLog.Write(
                Area,
                "notice",
                "handled",
                NoticeFact(SleepNotice.Sleep),
                SourceFact(source),
                Milliseconds("after-notice-ms", afterNotice));

        /// <summary>The rule dropped a notice of sleep or wake.</summary>
        public static void NoticeDropped(SleepNotice notice, SleepNoticeSource source, SleepNoticeDrop reason)
            => OutcomeLog.Write(Area, "notice", "dropped", NoticeFact(notice), SourceFact(source), DropFact(reason));

        /// <summary>The rule dropped a press of the test key.</summary>
        public static void KeyPressDropped(SleepNoticeDrop reason)
            => OutcomeLog.Write(
                Area,
                "notice",
                "dropped",
                OutcomeFact.Word("notice", KeyPress),
                OutcomeFact.Word("source", TestKey),
                DropFact(reason));

        /// <summary>
        /// No wake notice came after a sleep notice,
        /// and the game resumed itself after the frames of <paramref name="awake"/>.
        /// </summary>
        public static void WakeMissing(SleepNoticeSource source, TimeSpan awake)
            => OutcomeLog.Write(
                Area,
                "notice",
                "missing",
                OutcomeFact.Word("notice", "wake"),
                SourceFact(source),
                Milliseconds("awake-ms", awake));

        /// <summary>
        /// The console's source follows Unity's events of the game life cycle,
        /// once at the end of the start-up, with the constrain that it found.
        /// </summary>
        public static void ConsoleEventsListening(bool constrained)
            => OutcomeLog.Write(Area, "console-events", "listening", YesNo("constrained", constrained));

        /// <summary>
        /// Unity raised the console's suspend: whether its engine was in the middle of a load, so the event came late.
        /// </summary>
        public static void ConsoleSuspendReceived(bool midLoad, bool onMainThread)
            => OutcomeLog.Write(
                Area,
                "console-event",
                "received",
                ConsoleEventFact(ConsoleEvent.Suspend),
                YesNo("mid-load", midLoad),
                ThreadFact(onMainThread));

        /// <summary>
        /// Unity raised another event of the console's game life cycle: the resume, the constrain or the unconstrain.
        /// </summary>
        public static void ConsoleEventReceived(ConsoleEvent consoleEvent, bool onMainThread)
            => OutcomeLog.Write(
                Area,
                "console-event",
                "received",
                ConsoleEventFact(consoleEvent),
                ThreadFact(onMainThread));

        /// <summary>
        /// The steps of the console's suspend have run, and the game tells
        /// Unity that the console may suspend it: the time from the event.
        /// </summary>
        public static void ConsoleSuspendReady(TimeSpan afterEvent)
            => OutcomeLog.Write(
                Area,
                "console-event",
                "ready",
                ConsoleEventFact(ConsoleEvent.Suspend),
                Milliseconds("after-event-ms", afterEvent));

        private static OutcomeFact ConsoleEventFact(ConsoleEvent consoleEvent)
            => OutcomeFact.Word("event", OutcomeLog.WordOf(consoleEvent.ToString()));

        private static OutcomeFact YesNo(string key, bool value) => OutcomeFact.Word(key, value ? "yes" : "no");

        /// <summary>The steps of a suspend begin.</summary>
        public static void SuspendBegun(SuspendKind kind) => OutcomeLog.Write(Area, "suspend", "begun", KindFact(kind));

        /// <summary>
        /// A suspend came while the steps of the last resume still waited, so the steps of the last suspend still hold.
        /// </summary>
        public static void SuspendMerged(SuspendKind kind)
            => OutcomeLog.Write(Area, "suspend", "merged", KindFact(kind));

        /// <summary>The steps of a suspend have run.</summary>
        public static void SuspendEnded(SuspendKind kind, bool matchEnded, int failedParts, TimeSpan duration)
            => OutcomeLog.Write(
                Area,
                "suspend",
                "ended",
                KindFact(kind),
                OutcomeFact.Word("match-ended", matchEnded ? "yes" : "no"),
                OutcomeFact.Count("failed-parts", failedParts),
                OutcomeFact.Milliseconds(duration));

        /// <summary>The step of a suspend for the PlayFab adapter: it took the suspend, or not, with its
        /// status.</summary>
        public static void PlayFabAdapterSuspended(PlatformResult result)
        {
            if (result.Succeeded)
            {
                OutcomeLog.Write(Area, "playfab-adapter", "suspended");
                return;
            }

            OutcomeLog.Write(Area, "playfab-adapter", "not-suspended", OutcomeFact.Status(result.Status));
        }

        /// <summary>A sleep paused the match of Practice, which goes on after the wake.</summary>
        public static void PracticePaused() => OutcomeLog.Write(Area, "practice", "paused");

        /// <summary>The match of Practice that a sleep paused goes on.</summary>
        public static void PracticeResumed() => OutcomeLog.Write(Area, "practice", "resumed");

        /// <summary>The game resumes, after the time suspended. Its steps run in the next update.</summary>
        public static void ResumeBegun(SuspendKind kind, TimeSpan timeSuspended)
            => OutcomeLog.Write(Area, "resume", "begun", KindFact(kind), Milliseconds("suspended-ms", timeSuspended));

        /// <summary>
        /// The screens that the step of the resume chose, and whether the main menu says that a match ended.
        /// </summary>
        public static void ResumeRouted(ResumeRouteChoice route, bool notice)
            => OutcomeLog.Write(
                Area,
                "resume-route",
                OutcomeLog.WordOf(route.ToString()),
                OutcomeFact.Word("notice", notice ? "yes" : "no"));

        /// <summary>The steps of a resume have run.</summary>
        public static void ResumeEnded(SuspendKind kind, int failedParts, TimeSpan duration)
            => OutcomeLog.Write(
                Area,
                "resume",
                "ended",
                KindFact(kind),
                OutcomeFact.Count("failed-parts", failedParts),
                OutcomeFact.Milliseconds(duration));

        /// <summary>The device's connection changed, as the PlayFab adapter's gate reads it.</summary>
        public static void ConnectivityChanged(ConnectivityStatus status)
            => OutcomeLog.Write(ConnectivityArea, "status", "changed", OutcomeFact.Name("status", status.ToString()));


        private static OutcomeFact NoticeFact(SleepNotice notice)
            => OutcomeFact.Word("notice", OutcomeLog.WordOf(notice.ToString()));

        private static OutcomeFact SourceFact(SleepNoticeSource source)
            => OutcomeFact.Word("source", OutcomeLog.WordOf(source.ToString()));

        private static OutcomeFact DropFact(SleepNoticeDrop reason)
            => OutcomeFact.Word("reason", OutcomeLog.WordOf(reason.ToString()));

        private static OutcomeFact KindFact(SuspendKind kind)
            => OutcomeFact.Word("kind", OutcomeLog.WordOf(kind.ToString()));

        private static OutcomeFact ThreadFact(bool onMainThread)
            => OutcomeFact.Word("thread", onMainThread ? "main" : "other");

        private static OutcomeFact Reason(SleepNoticesState state)
            => OutcomeFact.Word("reason", OutcomeLog.WordOf(state.ToString()));

        /// <summary>A duration in whole milliseconds under its own key, at most the largest count of a line.</summary>
        internal static OutcomeFact Milliseconds(string key, TimeSpan duration)
            => OutcomeFact.Count(
                key,
                (int)Math.Min(int.MaxValue, Math.Max(0d, Math.Round(duration.TotalMilliseconds))));
    }
}
