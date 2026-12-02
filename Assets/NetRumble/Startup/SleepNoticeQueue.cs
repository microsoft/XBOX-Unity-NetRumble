// The notices of Windows' sleep and wake, from Windows' thread to the main thread, and the signal that a sleep ran.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace NetRumble.Startup
{
    /// <summary>A notice of Windows' sleep or wake, as it waits for the main thread.</summary>
    /// <remarks>Zero is not a notice, so an unset value never reads as one.</remarks>
    internal enum SleepNotice
    {
        /// <summary>The PC goes to Sleep or to Hibernate. The notice does not say which.</summary>
        Sleep = 1,

        /// <summary>The PC woke. Windows sends it at every wake, also with no person at the PC.</summary>
        WakeAutomatic,

        /// <summary>The PC woke, and a person is at it. Windows sends it after the other wake notice.</summary>
        WakeByUser,
    }

    /// <summary>Where a notice came from.</summary>
    /// <remarks>Zero is not a source, so an unset value never reads as one.</remarks>
    internal enum SleepNoticeSource
    {
        /// <summary>Windows' notice to the game's registration.</summary>
        Windows = 1,

        /// <summary>
        /// The development hook that fakes the notices, for a check of the logic on a PC that must not sleep.
        /// </summary>
        Fake,
    }

    /// <summary>
    /// A notice in the queue: what it says, where it came from, when, and whether it came on the main thread.
    /// </summary>
    internal readonly struct PostedSleepNotice
    {
        public PostedSleepNotice(SleepNotice notice, SleepNoticeSource source, TimeSpan time, bool onMainThread)
        {
            Notice = notice;
            Source = source;
            Time = time;
            OnMainThread = onMainThread;
        }

        /// <summary>What the notice says.</summary>
        public SleepNotice Notice { get; }

        /// <summary>Where it came from.</summary>
        public SleepNoticeSource Source { get; }

        /// <summary>When it came, on the clock of the queue (<see cref="SleepNoticeQueue.Now"/>).</summary>
        public TimeSpan Time { get; }

        /// <summary>True when it came on the main thread, so its poster did not wait.</summary>
        public bool OnMainThread { get; }
    }

    /// <summary>
    /// The one place where the thread of a notice meets the main thread.
    /// A poster adds a notice from any thread. The main thread takes the notices in their order, once a frame.
    /// After a sleep notice, the poster waits until the main thread has handled it,
    /// at most <see cref="HandledWaitLimit"/>, so the steps of the suspend run before the PC sleeps.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Windows gives a program about two seconds for the notice of a sleep, and then it can go on without the program.
    /// So the wait is a little shorter. A notice that comes on the main thread does not wait,
    /// because the main thread cannot handle a notice while it waits.
    /// </para>
    /// <para>
    /// The clock of the queue is the stopwatch of the process, which counts the time of a sleep too. A take allocates
    /// nothing, so the main thread can look every frame.
    /// </para>
    /// </remarks>
    internal sealed class SleepNoticeQueue
    {
        /// <summary>The longest time that a poster waits for the main thread to handle a sleep notice.</summary>
        public static readonly TimeSpan HandledWaitLimit = TimeSpan.FromMilliseconds(1500);

        private readonly object _gate = new object();
        private readonly Queue<PostedSleepNotice> _notices = new Queue<PostedSleepNotice>();
        private readonly int _mainThreadId = Environment.CurrentManagedThreadId;
        private readonly long _started = Stopwatch.GetTimestamp();
        private int _postedSleeps;
        private int _handledSleeps;

        /// <summary>
        /// The time since the queue was made, from the stopwatch of the process. Any thread may read it.
        /// </summary>
        public TimeSpan Now
            => TimeSpan.FromTicks(
                (long)((Stopwatch.GetTimestamp() - _started)
                    * ((double)TimeSpan.TicksPerSecond / Stopwatch.Frequency)));

        /// <summary>
        /// Adds a notice, from any thread. After a sleep notice from another thread, it waits until the main thread has
        /// handled it, at most <see cref="HandledWaitLimit"/>.
        /// </summary>
        public void Post(SleepNotice notice, SleepNoticeSource source)
        {
            var onMainThread = Environment.CurrentManagedThreadId == _mainThreadId;

            lock (_gate)
            {
                _notices.Enqueue(new PostedSleepNotice(notice, source, Now, onMainThread));

                if (notice != SleepNotice.Sleep)
                {
                    return;
                }

                var ticket = ++_postedSleeps;

                if (onMainThread)
                {
                    return;
                }

                var waitUntil = Now + HandledWaitLimit;

                while (_handledSleeps < ticket)
                {
                    var left = waitUntil - Now;

                    if (left <= TimeSpan.Zero)
                    {
                        return;
                    }

                    Monitor.Wait(_gate, left);
                }
            }
        }

        /// <summary>Takes the oldest notice, on the main thread. False when none waits.</summary>
        public bool TryTake(out PostedSleepNotice notice)
        {
            lock (_gate)
            {
                if (_notices.Count == 0)
                {
                    notice = default;
                    return false;
                }

                notice = _notices.Dequeue();
                return true;
            }
        }

        /// <summary>
        /// Tells the poster of the oldest sleep notice that is not handled yet that the main
        /// thread has handled it: it ran the steps of the suspend, or it dropped the notice.
        /// Call it once for each sleep notice that the main thread takes.
        /// </summary>
        public void MarkSleepHandled()
        {
            lock (_gate)
            {
                _handledSleeps++;
                Monitor.PulseAll(_gate);
            }
        }
    }
}
