// The one owner of the game's process flow: the steps of a suspend, the resume in the next update, and the constrain.
// Godot NetRumble keeps this flow in main.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using NetRumble.Platform;
using Debug = UnityEngine.Debug;

namespace NetRumble.Startup
{
    /// <summary>
    /// The one owner of the game's process flow. When the platform suspends the game, it runs the
    /// steps of the suspend at once, in their order. After the resume, it runs the steps of the
    /// resume in the next update. It tells the parts of the game when the game is constrained.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The phase.</b> The game runs, is suspended, or resumes. A suspend counts while the game
    /// runs, and a resume only while the game is suspended. A suspend that comes while the steps of
    /// a resume still wait joins the suspend before it: the game is suspended again, and the steps
    /// of that suspend still hold. The log says when another event comes, and the lifecycle drops
    /// it. While the game is suspended, the start-up skips the work of its services, as on a
    /// console, where no frame runs then.
    /// </para>
    /// <para>
    /// <b>The suspend.</b> Each step runs in the handler, at once, and no step starts a wait,
    /// because the platform can end a suspended game. A suspend has a kind: the platform's suspend,
    /// as on a console, or the sleep of a PC (<see cref="SuspendKind"/>). The steps are the same for
    /// both, and a part that acts in its own way at a sleep gets the kind. The log has a line at the
    /// start, a line for each part of each step with its time, and a line at the end with the whole
    /// time and whether a match ended. When a part throws, the log shows the exception, and the next
    /// part runs.
    /// </para>
    /// <para>
    /// <b>The resume.</b> Its steps run in the first update after the resume, after the PlayFab adapter's
    /// first pump, which ends the online sessions that the suspend dropped. The steps get the kind of
    /// the suspend, the time suspended, and whether the suspend ended a match.
    /// </para>
    /// <para>
    /// The outcome lines of each suspend and resume come from <see cref="LifecycleOutcomes"/>.
    /// </para>
    /// <para>
    /// <b>The constrain.</b> It is a flag apart from the phase, as the platform keeps it, so a
    /// resume does not change it. A part that joins gets the flag at once, and each change after.
    /// </para>
    /// <para>Use the lifecycle on the main thread only.</para>
    /// </remarks>
    internal sealed class GameLifecycle : IDisposable
    {
        private readonly IProcessLifecycle _platform;
        private readonly List<(SuspendStep Step, Func<SuspendKind, SuspendStepResult> Run)> _suspendParts =
            new List<(SuspendStep, Func<SuspendKind, SuspendStepResult>)>();
        private readonly List<(ResumeStep Step, Action<ResumeFacts> Run)> _resumeParts =
            new List<(ResumeStep, Action<ResumeFacts>)>();
        private readonly List<Action<bool>> _constrainParts = new List<Action<bool>>();
        private Phase _phase = Phase.Running;
        private SuspendKind _kind = SuspendKind.Suspend;
        private TimeSpan _timeSuspended;
        private bool _matchEnded;
        private bool _disposed;

        /// <param name="platform">The source of the platform's events: on PC, the window's focus,
        /// Windows' notices of sleep and wake, and the development key.</param>
        public GameLifecycle(IProcessLifecycle platform)
        {
            _platform = platform ?? throw new ArgumentNullException(nameof(platform));
            _platform.Suspending += OnSuspending;
            _platform.Resumed += OnResumed;
            _platform.ConstrainedChanged += OnConstrainedChanged;
        }

        private enum Phase
        {
            /// <summary>The game runs.</summary>
            Running = 1,

            /// <summary>The suspend steps have run, and the game waits for the resume.</summary>
            Suspended,

            /// <summary>The game runs again, and the resume steps run in the next update.</summary>
            Resuming,
        }

        /// <summary>
        /// True from a suspend until the resume. The start-up skips the work of its services then,
        /// as on a console, where no frame runs while the game is suspended.
        /// </summary>
        public bool IsSuspended => _phase == Phase.Suspended;

        /// <summary>
        /// Joins a part of the game to a step of the suspend.
        /// The parts of one step run in the order in which they join.
        /// </summary>
        /// <param name="step">The step.</param>
        /// <param name="part">Does the work of the part at once, without a wait,
        /// and says what it did. It is the same for both kinds of a suspend.</param>
        public void OnSuspend(SuspendStep step, Func<SuspendStepResult> part)
        {
            if (part is null)
            {
                throw new ArgumentNullException(nameof(part));
            }

            OnSuspend(step, _ => part());
        }

        /// <summary>
        /// Joins a part that acts in its own way for each kind of a suspend.
        /// The parts of one step run in the order in which they join.
        /// </summary>
        /// <param name="step">The step.</param>
        /// <param name="part">Takes the kind of the suspend,
        /// does the work of the part at once, without a wait, and says what it did.</param>
        public void OnSuspend(SuspendStep step, Func<SuspendKind, SuspendStepResult> part)
        {
            if (part is null)
            {
                throw new ArgumentNullException(nameof(part));
            }

            _suspendParts.Insert(
                IndexAfter((int)step, _suspendParts.Count, index => (int)_suspendParts[index].Step),
                (step, part));
        }

        /// <summary>
        /// Joins a part of the game to a step of the resume. The parts of one step run in the order in which they join.
        /// </summary>
        /// <param name="step">The step.</param>
        /// <param name="part">Does the work of the part, in the first update after the resume.</param>
        public void OnResume(ResumeStep step, Action<ResumeFacts> part)
        {
            if (part is null)
            {
                throw new ArgumentNullException(nameof(part));
            }

            _resumeParts.Insert(
                IndexAfter((int)step, _resumeParts.Count, index => (int)_resumeParts[index].Step),
                (step, part));
        }

        /// <summary>
        /// Joins a part of the game to the constrain. The part gets the flag now, when it is set, and at each change.
        /// </summary>
        /// <param name="part">Takes true when the game becomes constrained,
        /// and false when it has the player's attention again.</param>
        public void OnConstrain(Action<bool> part)
        {
            _constrainParts.Add(part ?? throw new ArgumentNullException(nameof(part)));

            if (_platform.IsConstrained)
            {
                Apply(part, constrained: true);
            }
        }

        /// <summary>
        /// Runs the steps of the resume once, in the first update after a resume.
        /// Call it once a frame, after the PlayFab adapter's pump.
        /// </summary>
        public void Update()
        {
            if (_phase != Phase.Resuming)
            {
                return;
            }

            // Running first, so a part of the resume finds the game running, and a later suspend counts.
            _phase = Phase.Running;
            var facts = new ResumeFacts(_kind, _timeSuspended, _matchEnded);
            _matchEnded = false;
            RunResume(facts);
        }

        /// <summary>Stops following the platform's events, at the end of the game.</summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _platform.Suspending -= OnSuspending;
            _platform.Resumed -= OnResumed;
            _platform.ConstrainedChanged -= OnConstrainedChanged;
        }

        /// <summary>
        /// The place of a new part: after every part of the same or an earlier step, so the steps keep their order.
        /// </summary>
        private static int IndexAfter(int step, int count, Func<int, int> stepAt)
        {
            var index = count;

            while (index > 0 && stepAt(index - 1) > step)
            {
                index--;
            }

            return index;
        }

        private static string Milliseconds(long startTimestamp)
            => ((Stopwatch.GetTimestamp() - startTimestamp) * 1000.0 / Stopwatch.Frequency)
                .ToString("0.000", CultureInfo.InvariantCulture);

        private static void Apply(Action<bool> part, bool constrained)
        {
            try
            {
                part(constrained);
            }
            catch (Exception failure)
            {
                Debug.LogError("NetRumble lifecycle: a part of the constrain failed, and the other parts still run.");
                Debug.LogException(failure);
            }
        }

        private static TimeSpan Since(long startTimestamp)
            => TimeSpan.FromTicks(
                (long)((Stopwatch.GetTimestamp() - startTimestamp)
                    * ((double)TimeSpan.TicksPerSecond / Stopwatch.Frequency)));

        /// <summary>Runs every step of the suspend at once, in order, and logs each part with its time.</summary>
        private void OnSuspending(SuspendKind kind)
        {
            if (_phase == Phase.Resuming)
            {
                // The steps of the resume have not run, so the game never
                // ran after the last suspend, whose steps still hold.
                _phase = Phase.Suspended;
                Debug.Log(
                    "NetRumble lifecycle: "
                        + "a suspend came before the resume steps ran, so the game stays suspended, "
                        + "and the steps of the last suspend still hold.");
                LifecycleOutcomes.SuspendMerged(_kind);
                return;
            }

            if (_phase != Phase.Running)
            {
                Debug.LogWarning(
                    $"NetRumble lifecycle: a suspend came while the game was {_phase}, so the game drops it.");
                return;
            }

            var started = Stopwatch.GetTimestamp();
            Debug.Log(
                $"NetRumble lifecycle: the platform suspends the game ({kind}). The suspend steps run now, and none of them waits.");
            LifecycleOutcomes.SuspendBegun(kind);
            var matchEnded = false;
            var failedParts = 0;

            foreach (var (step, run) in _suspendParts)
            {
                var partStarted = Stopwatch.GetTimestamp();

                try
                {
                    var result = run(kind);
                    matchEnded |= result.EndedMatch;
                    Debug.Log(
                        $"NetRumble lifecycle: suspend step {step}: {result.Summary} ({Milliseconds(partStarted)} ms).");
                }
                catch (Exception failure)
                {
                    failedParts++;
                    Debug.LogError(
                        $"NetRumble lifecycle: a part of the suspend step {step} failed, and the next part still runs.");
                    Debug.LogException(failure);
                }
            }

            _phase = Phase.Suspended;
            _kind = kind;
            _matchEnded = matchEnded;
            Debug.Log(
                $"NetRumble lifecycle: the suspend steps ended in {Milliseconds(started)} ms. A match ended: {(matchEnded ? "yes" : "no")}.");
            LifecycleOutcomes.SuspendEnded(kind, matchEnded, failedParts, Since(started));
        }

        /// <summary>Notes the resume. Its steps run in the next update, not in this handler.</summary>
        private void OnResumed(TimeSpan timeSuspended)
        {
            if (_phase != Phase.Suspended)
            {
                Debug.LogWarning(
                    $"NetRumble lifecycle: a resume came while the game was {_phase}, so the game drops it.");
                return;
            }

            _phase = Phase.Resuming;
            _timeSuspended = timeSuspended;
            var seconds = timeSuspended.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture);
            Debug.Log(
                $"NetRumble lifecycle: the game resumes after {seconds} s suspended. The resume steps run in the next update.");
            LifecycleOutcomes.ResumeBegun(_kind, timeSuspended);
        }

        private void RunResume(ResumeFacts facts)
        {
            var started = Stopwatch.GetTimestamp();
            var failedParts = 0;

            foreach (var (step, run) in _resumeParts)
            {
                var partStarted = Stopwatch.GetTimestamp();

                try
                {
                    run(facts);
                    Debug.Log($"NetRumble lifecycle: resume step {step} ({Milliseconds(partStarted)} ms).");
                }
                catch (Exception failure)
                {
                    failedParts++;
                    Debug.LogError(
                        $"NetRumble lifecycle: a part of the resume step {step} failed, and the next part still runs.");
                    Debug.LogException(failure);
                }
            }

            Debug.Log($"NetRumble lifecycle: the resume steps ended in {Milliseconds(started)} ms.");
            LifecycleOutcomes.ResumeEnded(facts.Kind, failedParts, Since(started));
        }

        private void OnConstrainedChanged(bool constrained)
        {
            Debug.Log(constrained
                ? "NetRumble lifecycle: the game is constrained. Its audio is muted, and an offline match pauses. "
                    + "Online play goes on."
                : "NetRumble lifecycle: the game has the player's attention again. "
                    + "Its audio and an offline match go on.");

            foreach (var part in _constrainParts)
            {
                Apply(part, constrained);
            }
        }
    }
}
