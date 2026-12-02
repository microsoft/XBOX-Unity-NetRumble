// The rule of the PC's notices: which suspends the game, which resumes it, which it drops, and when it resumes itself.
#nullable enable

using System;
using NetRumble.Platform;

namespace NetRumble.Startup
{
    /// <summary>Why the rule drops a notice.</summary>
    /// <remarks>Zero is not a reason, so an unset value never reads as one.</remarks>
    internal enum SleepNoticeDrop
    {
        /// <summary>
        /// A wake notice came while the game runs, such as the second wake notice of a wake with a person.
        /// </summary>
        NotSuspended = 1,

        /// <summary>A sleep notice came while a sleep notice already holds the game suspended.</summary>
        NotRunning,

        /// <summary>The other source holds the game suspended: the test key, or Windows' notices.</summary>
        OtherSource,
    }

    /// <summary>What the rule says to do.</summary>
    /// <remarks>Zero is not a kind, so an unset value never reads as one.</remarks>
    internal enum SleepDecisionKind
    {
        /// <summary>Nothing.</summary>
        Nothing = 1,

        /// <summary>Suspend the game, with <see cref="SleepDecision.SuspendKind"/>.</summary>
        Suspend,

        /// <summary>Resume the game, after <see cref="SleepDecision.TimeSuspended"/>.</summary>
        Resume,

        /// <summary>Drop the notice, for <see cref="SleepDecision.Reason"/>.</summary>
        Drop,

        /// <summary>
        /// Resume the game, because no wake notice came after the sleep notice of <see cref="SleepDecision.Source"/>.
        /// </summary>
        ResumeWithoutWake,
    }

    /// <summary>One answer of <see cref="SleepNoticeRule"/>.</summary>
    internal readonly struct SleepDecision
    {
        private SleepDecision(
            SleepDecisionKind kind,
            SuspendKind suspendKind,
            TimeSpan timeSuspended,
            SleepNoticeDrop reason,
            SleepNoticeSource source,
            TimeSpan awake)
        {
            Kind = kind;
            SuspendKind = suspendKind;
            TimeSuspended = timeSuspended;
            Reason = reason;
            Source = source;
            Awake = awake;
        }

        /// <summary>Nothing to do.</summary>
        public static SleepDecision Nothing
            => new SleepDecision(SleepDecisionKind.Nothing, default, TimeSpan.Zero, default, default, TimeSpan.Zero);

        /// <summary>What to do.</summary>
        public SleepDecisionKind Kind { get; }

        /// <summary>The kind of the suspend, for <see cref="SleepDecisionKind.Suspend"/>.</summary>
        public SuspendKind SuspendKind { get; }

        /// <summary>How long the game was suspended, for a resume.</summary>
        public TimeSpan TimeSuspended { get; }

        /// <summary>Why the notice is dropped, for <see cref="SleepDecisionKind.Drop"/>.</summary>
        public SleepNoticeDrop Reason { get; }

        /// <summary>
        /// The source of the sleep notice that no wake notice followed,
        /// for <see cref="SleepDecisionKind.ResumeWithoutWake"/>.
        /// </summary>
        public SleepNoticeSource Source { get; }

        /// <summary>
        /// The time of the frames that ran after that sleep notice,
        /// for <see cref="SleepDecisionKind.ResumeWithoutWake"/>.
        /// </summary>
        public TimeSpan Awake { get; }

        public static SleepDecision Suspend(SuspendKind kind)
            => new SleepDecision(SleepDecisionKind.Suspend, kind, TimeSpan.Zero, default, default, TimeSpan.Zero);

        public static SleepDecision Resume(TimeSpan timeSuspended)
            => new SleepDecision(
                SleepDecisionKind.Resume,
                default,
                NotNegative(timeSuspended),
                default,
                default,
                TimeSpan.Zero);

        public static SleepDecision Drop(SleepNoticeDrop reason)
            => new SleepDecision(SleepDecisionKind.Drop, default, TimeSpan.Zero, reason, default, TimeSpan.Zero);

        public static SleepDecision ResumeWithoutWake(TimeSpan timeSuspended, SleepNoticeSource source, TimeSpan awake)
            => new SleepDecision(
                SleepDecisionKind.ResumeWithoutWake,
                default,
                NotNegative(timeSuspended),
                default,
                source,
                awake);

        private static TimeSpan NotNegative(TimeSpan time) => time > TimeSpan.Zero ? time : TimeSpan.Zero;
    }

    /// <summary>
    /// The rule of the PC's notices. It takes Windows' notices of sleep and wake, the presses of the test key and
    /// the frames, and it says what each one does. It calls no Unity or Windows function, so it can be read alone.
    /// </summary>
    /// <remarks>
    /// <list type="bullet">
    /// <item>A sleep notice suspends the game with the kind <see cref="SuspendKind.Sleep"/>, and the next wake
    /// notice resumes it. A second wake notice, which comes when a person is at the PC, is dropped.</item>
    /// <item>The test key of development builds suspends the game with the kind <see cref="SuspendKind.Suspend"/>, as a
    /// console does, and its next press resumes it.</item>
    /// <item>The source that suspended the game owns the resume: a notice of the other source is dropped.</item>
    /// <item>When <see cref="WakeWaitLimit"/> of frames run after a sleep notice and no wake notice comes,
    /// the game resumes itself: the Sleep did not start, or Windows sent no wake notice.
    /// Each frame counts for at most <see cref="LongestFrame"/>, so the time of a Sleep never counts,
    /// and a wake notice that comes in the first frames after the wake still wins.</item>
    /// </list>
    /// <para>The times come from one clock that counts the time of a sleep too.</para>
    /// </remarks>
    internal sealed class SleepNoticeRule
    {
        /// <summary>
        /// The frames that run after a sleep notice before the game resumes itself.
        /// More than seven times the two seconds that Windows gives a program for the notice.
        /// </summary>
        public static readonly TimeSpan WakeWaitLimit = TimeSpan.FromSeconds(15);

        /// <summary>The most that one frame adds to the time of the frames after a sleep notice.</summary>
        public static readonly TimeSpan LongestFrame = TimeSpan.FromSeconds(1);

        private Holder _holder = Holder.Nobody;
        private SleepNoticeSource _sleepSource;
        private TimeSpan _suspendedAt;
        private TimeSpan _awake;
        private TimeSpan? _lastFrame;

        private enum Holder
        {
            Nobody = 1,
            Notices,
            TestKey,
        }

        /// <summary>A notice of Windows or of the development hook, with the time when it came.</summary>
        public SleepDecision OnNotice(SleepNotice notice, SleepNoticeSource source, TimeSpan at)
        {
            if (notice == SleepNotice.Sleep)
            {
                switch (_holder)
                {
                    case Holder.Nobody:
                        _holder = Holder.Notices;
                        _sleepSource = source;
                        _suspendedAt = at;
                        _awake = TimeSpan.Zero;
                        return SleepDecision.Suspend(SuspendKind.Sleep);

                    case Holder.Notices:
                        return SleepDecision.Drop(SleepNoticeDrop.NotRunning);

                    default:
                        return SleepDecision.Drop(SleepNoticeDrop.OtherSource);
                }
            }

            switch (_holder)
            {
                case Holder.Notices:
                    _holder = Holder.Nobody;
                    return SleepDecision.Resume(at - _suspendedAt);

                case Holder.Nobody:
                    return SleepDecision.Drop(SleepNoticeDrop.NotSuspended);

                default:
                    return SleepDecision.Drop(SleepNoticeDrop.OtherSource);
            }
        }

        /// <summary>A press of the test key of development builds, with its time.</summary>
        public SleepDecision OnTestKey(TimeSpan at)
        {
            switch (_holder)
            {
                case Holder.Nobody:
                    _holder = Holder.TestKey;
                    _suspendedAt = at;
                    return SleepDecision.Suspend(SuspendKind.Suspend);

                case Holder.TestKey:
                    _holder = Holder.Nobody;
                    return SleepDecision.Resume(at - _suspendedAt);

                default:
                    return SleepDecision.Drop(SleepNoticeDrop.OtherSource);
            }
        }

        /// <summary>A frame, with its time. It resumes the game when no wake notice came in time.</summary>
        public SleepDecision OnFrame(TimeSpan now)
        {
            var last = _lastFrame;
            _lastFrame = now;

            if (_holder != Holder.Notices || last is not { } lastFrame)
            {
                return SleepDecision.Nothing;
            }

            var frame = now - lastFrame;
            _awake += frame <= TimeSpan.Zero ? TimeSpan.Zero : frame < LongestFrame ? frame : LongestFrame;

            if (_awake < WakeWaitLimit)
            {
                return SleepDecision.Nothing;
            }

            _holder = Holder.Nobody;
            return SleepDecision.ResumeWithoutWake(now - _suspendedAt, _sleepSource, _awake);
        }
    }
}
