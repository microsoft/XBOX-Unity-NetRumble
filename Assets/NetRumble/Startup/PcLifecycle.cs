// The PC's source of the game's process events: window focus, Windows' sleep and wake notices, and F9 in development.
#nullable enable

using System;
using NetRumble.Platform;
using UnityEngine;

namespace NetRumble.Startup
{
    /// <summary>
    /// The PC's source of the platform's process events. The window's focus constrains the game
    /// (<see cref="FocusLifecycle"/>). Windows' notice that the PC goes to Sleep or Hibernate suspends
    /// the game with the kind <see cref="SuspendKind.Sleep"/>, and its notice of the wake resumes it.
    /// In development builds and the Editor, F9 suspends the game with the kind
    /// <see cref="SuspendKind.Suspend"/>, as a console does, and F9 again resumes it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The notices come on a thread that Windows chooses, so they wait in a queue (<see cref="SleepNoticeQueue"/>).
    /// Once a frame, this source takes them on the main thread, and <see cref="SleepNoticeRule"/> says
    /// what each one does. The steps of a suspend run in the handlers of <see cref="Suspending"/>,
    /// before this source marks the sleep notice handled, so the poster's wait ends only after them,
    /// and they run before the PC sleeps unless the main thread is late.
    /// </para>
    /// <para>
    /// When the frames of 15 s run after a sleep notice and no wake notice comes, this source resumes the game itself,
    /// so a Sleep that never started, or a lost wake notice, does not leave the game suspended.
    /// </para>
    /// <para>
    /// Between the two presses of F9, frames still run on PC, but the start-up skips the work of its services,
    /// as a console runs no frame. So the events of the XBOX account and the PlayFab adapter's
    /// work wait for the resume. The time suspended is the time between the presses.
    /// </para>
    /// <para>
    /// It writes the outcome lines of the notices (<see cref="LifecycleOutcomes"/>). Call <see cref="Update"/> once a
    /// frame on the main thread, also while the game is suspended, so that a wake notice or F9 can resume the game.
    /// </para>
    /// </remarks>
    internal sealed class PcLifecycle : IProcessLifecycle, IDisposable
    {
        private readonly FocusLifecycle _focus;
        private readonly SleepNoticeQueue _notices;
        private readonly SleepNoticeRule _rule = new SleepNoticeRule();

        // Null until a development build gives the F9 test key.
        private Func<bool>? _testKeyPressed;

        /// <param name="focus">The window's focus, which constrains the game.</param>
        /// <param name="notices">The queue of Windows' notices of sleep and wake,
        /// and in development builds of the fake ones.</param>
        public PcLifecycle(FocusLifecycle focus, SleepNoticeQueue notices)
        {
            _focus = focus ?? throw new ArgumentNullException(nameof(focus));
            _notices = notices ?? throw new ArgumentNullException(nameof(notices));
            _focus.ConstrainedChanged += OnConstrainedChanged;
        }

        /// <inheritdoc />
        public event Action<SuspendKind>? Suspending;

        /// <inheritdoc />
        public event Action<TimeSpan>? Resumed;

        /// <inheritdoc />
        public event Action<bool>? ConstrainedChanged;

        /// <inheritdoc />
        public bool IsConstrained => _focus.IsConstrained;

        /// <summary>
        /// Lets a test key suspend and resume the game, as a console does. Call it once, before the first update.
        /// </summary>
        /// <param name="pressed">True in the frame of a press of the key.</param>
        public void UseTestKey(Func<bool> pressed)
            => _testKeyPressed = pressed ?? throw new ArgumentNullException(nameof(pressed));

        /// <summary>
        /// Takes the test key and the notices that wait,
        /// and resumes the game when no wake notice came in time. Call it once a frame.
        /// </summary>
        public void Update()
        {
            var now = _notices.Now;

            if (_testKeyPressed?.Invoke() == true)
            {
                LifecycleOutcomes.KeyPressReceived();
                TakeKeyPress(_rule.OnTestKey(now));
            }

            while (_notices.TryTake(out var posted))
            {
                Take(posted);
            }

            var frame = _rule.OnFrame(now);

            if (frame.Kind == SleepDecisionKind.ResumeWithoutWake)
            {
                LifecycleOutcomes.WakeMissing(frame.Source, frame.Awake);
                Debug.LogWarning(
                    "NetRumble lifecycle: "
                        + "no wake notice came after the notice of a sleep, so the game resumes itself.");
                Resumed?.Invoke(frame.TimeSuspended);
            }
        }

        public void Dispose()
        {
            _focus.ConstrainedChanged -= OnConstrainedChanged;
        }

        /// <summary>
        /// Does what the rule says for one notice. A sleep notice is marked handled after the steps of its suspend.
        /// </summary>
        private void Take(PostedSleepNotice posted)
        {
            LifecycleOutcomes.NoticeReceived(posted.Notice, posted.Source, posted.OnMainThread);

            try
            {
                var decision = _rule.OnNotice(posted.Notice, posted.Source, posted.Time);

                switch (decision.Kind)
                {
                    case SleepDecisionKind.Suspend:
                        Debug.Log(
                            "NetRumble lifecycle: "
                                + "the PC goes to Sleep or Hibernate, so the game runs the steps of a suspend now.");
                        Suspending?.Invoke(decision.SuspendKind);
                        LifecycleOutcomes.NoticeHandled(posted.Source, _notices.Now - posted.Time);
                        break;

                    case SleepDecisionKind.Resume:
                        Debug.Log("NetRumble lifecycle: the PC woke, so the game resumes.");
                        Resumed?.Invoke(decision.TimeSuspended);
                        break;

                    case SleepDecisionKind.Drop:
                        LifecycleOutcomes.NoticeDropped(posted.Notice, posted.Source, decision.Reason);
                        break;
                }
            }
            finally
            {
                // The poster waits for this mark, also when a handler failed.
                if (posted.Notice == SleepNotice.Sleep)
                {
                    _notices.MarkSleepHandled();
                }
            }
        }

        /// <summary>Does what the rule says for a press of F9.</summary>
        private void TakeKeyPress(SleepDecision decision)
        {
            switch (decision.Kind)
            {
                case SleepDecisionKind.Suspend:
                    Debug.Log(
                        "NetRumble lifecycle: F9 suspends the game, as a console does. Press F9 again to resume it. "
                            + "(Development builds only.)");
                    Suspending?.Invoke(decision.SuspendKind);
                    break;

                case SleepDecisionKind.Resume:
                    Debug.Log("NetRumble lifecycle: F9 resumes the game. (Development builds only.)");
                    Resumed?.Invoke(decision.TimeSuspended);
                    break;

                case SleepDecisionKind.Drop:
                    LifecycleOutcomes.KeyPressDropped(decision.Reason);
                    break;
            }
        }

        private void OnConstrainedChanged(bool constrained) => ConstrainedChanged?.Invoke(constrained);
    }
}
