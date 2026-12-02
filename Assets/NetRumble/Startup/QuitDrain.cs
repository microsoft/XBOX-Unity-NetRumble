// The quit drain of a PC player: the first quit request waits while the game ends its work, within one deadline.
// Godot NetRumble drains its work before it quits in main.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using NetRumble.Core;
using NetRumble.Screens;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace NetRumble.Startup
{
    /// <summary>The stages of the quit drain, in the order in which they run.</summary>
    /// <remarks>Zero is not a stage, so an unset value never reads as one.</remarks>
    internal enum QuitStage
    {
        /// <summary>Stop every sound.</summary>
        StopAudio = 1,

        /// <summary>Commit the player's saves.</summary>
        CommitSaves,

        /// <summary>
        /// Retire the online flows, and wait while the shared cleanup
        /// still holds the player's work and can still end it.
        /// </summary>
        OnlineWork,

        /// <summary>Retire the player's activity on the platform.</summary>
        Activity,

        /// <summary>End the chat and the Party exit of the player.</summary>
        Chat,
    }

    /// <summary>
    /// The quit drain of a PC player. The first quit request waits while the game ends its work,
    /// stage by stage, within one deadline, and then the game quits. A second request quits at
    /// once.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>One deadline.</b> The first request arms one deadline of
    /// <see cref="OnlineTimeBudgets.ShutdownDrainSeconds"/>. Every stage spends the same deadline,
    /// and nothing renews it, so the window goes away within that time. At the deadline, the log
    /// says so, and the game quits anyway.
    /// </para>
    /// <para>
    /// <b>The stages.</b> Each stage begins its parts at once, and it waits while a part says that
    /// work is left. The next stage begins only after it. The audio and the saves have no wait.
    /// The online work waits for the shared cleanup. The later tasks join the parts of the
    /// activity and the chat.
    /// </para>
    /// <para>
    /// <b>The order of the quit handlers.</b> Unity asks the quit handlers one at a time, and it
    /// stops at the first one that refuses. The PlayFab adapter has its own handler, which shuts the PlayFab
    /// adapter down, so the start-up makes the drain before the PlayFab adapter starts. When the drain lets the
    /// quit through, the PlayFab adapter shuts down, and then Unity destroys the start-up, which ends the
    /// sign-in and the XBOX side in their order.
    /// </para>
    /// <para>
    /// <b>Where it applies.</b> A PC player. In the Editor, Play Mode ends without a drain, and a
    /// console has no quit: the platform owns leaving the game. Use it on the main thread only.
    /// </para>
    /// </remarks>
    internal sealed class QuitDrain : IDisposable
    {
        private static readonly TimeSpan DrainTimeLimit = TimeSpan.FromSeconds(OnlineTimeBudgets.ShutdownDrainSeconds);

        private readonly List<(QuitStage Stage, Action Begin, Func<bool> HasWorkLeft)> _parts =
            new List<(QuitStage, Action, Func<bool>)>();
        private readonly bool _follows;
        private bool _draining;
        private bool _letsQuit;
        private TimeSpan _deadline;
        private long _startedAt;
        private int _stageStart;
        private bool _stageBegun;

        /// <param name="exit">Quit, which the platform offers or not.</param>
        public QuitDrain(GameExit exit)
        {
            if (exit is null)
            {
                throw new ArgumentNullException(nameof(exit));
            }

            // In the Editor, Play Mode ends without a quit request, and a console offers no quit.
            _follows = exit.IsOffered && !Application.isEditor;

            if (_follows)
            {
                Application.wantsToQuit += OnWantsToQuit;
            }
        }

        /// <summary>
        /// Joins a part of the game to a stage of the drain.
        /// The parts of one stage run in the order in which they join.
        /// </summary>
        /// <param name="stage">The stage.</param>
        /// <param name="begin">Starts the work of the part at once, without a wait.</param>
        /// <param name="hasWorkLeft">True while the work of the part goes on,
        /// or null when the part ends at once.</param>
        public void Join(QuitStage stage, Action begin, Func<bool>? hasWorkLeft = null)
        {
            if (begin is null)
            {
                throw new ArgumentNullException(nameof(begin));
            }

            var index = _parts.Count;

            while (index > 0 && _parts[index - 1].Stage > stage)
            {
                index--;
            }

            _parts.Insert(index, (stage, begin, hasWorkLeft ?? NoWorkLeft));
        }

        /// <summary>
        /// Takes the next stages of the drain, and quits when they have
        /// ended or the deadline has passed. Call it once a frame.
        /// </summary>
        /// <param name="now">The time since the game started, from a clock that never goes back.</param>
        public void Update(TimeSpan now)
        {
            if (!_draining)
            {
                return;
            }

            while (_stageStart < _parts.Count)
            {
                var stage = _parts[_stageStart].Stage;
                var stageEnd = _stageStart;

                while (stageEnd < _parts.Count && _parts[stageEnd].Stage == stage)
                {
                    stageEnd++;
                }

                if (!_stageBegun)
                {
                    BeginStage(_stageStart, stageEnd);
                    _stageBegun = true;
                }

                if (HasWorkLeft(_stageStart, stageEnd))
                {
                    if (now < _deadline)
                    {
                        return;
                    }

                    Debug.LogWarning(
                        $"NetRumble quit: the shutdown drain timed out after {OnlineTimeBudgets.ShutdownDrainSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s in the stage {stage}, so the game quits anyway.");
                    QuitNow();
                    return;
                }

                Debug.Log(
                    $"NetRumble quit: the stage {stage} has ended, {Milliseconds(_startedAt)} ms after the quit request.");
                _stageStart = stageEnd;
                _stageBegun = false;
            }

            Debug.Log($"NetRumble quit: the drain has ended in {Milliseconds(_startedAt)} ms, so the game quits now.");
            QuitNow();
        }

        /// <summary>Stops following the quit requests, at the end of the game.</summary>
        public void Dispose()
        {
            if (_follows)
            {
                Application.wantsToQuit -= OnWantsToQuit;
            }
        }

        private static bool NoWorkLeft() => false;

        private static string Milliseconds(long startTimestamp)
            => ((Stopwatch.GetTimestamp() - startTimestamp) * 1000.0 / Stopwatch.Frequency)
                .ToString("0", CultureInfo.InvariantCulture);

        /// <summary>
        /// The handler of Unity's quit request: the first request starts the drain, and a later one quits at once.
        /// </summary>
        private bool OnWantsToQuit()
        {
            if (_letsQuit)
            {
                return true;
            }

            if (_draining)
            {
                Debug.Log("NetRumble quit: a second quit request, so the game quits at once.");
                _letsQuit = true;
                _draining = false;
                return true;
            }

            _draining = true;
            _startedAt = Stopwatch.GetTimestamp();
            _deadline = TimeSpan.FromSeconds(Time.realtimeSinceStartupAsDouble) + DrainTimeLimit;
            _stageStart = 0;
            _stageBegun = false;
            Debug.Log(
                $"NetRumble quit: the player asked to quit. The game ends its work first, within {OnlineTimeBudgets.ShutdownDrainSeconds.ToString("0.#", CultureInfo.InvariantCulture)} s, and then it quits.");
            return false;
        }

        private void BeginStage(int start, int end)
        {
            for (var index = start; index < end; index++)
            {
                var (stage, begin, _) = _parts[index];

                try
                {
                    begin();
                }
                catch (Exception failure)
                {
                    Debug.LogError($"NetRumble quit: a part of the stage {stage} failed, and the drain goes on.");
                    Debug.LogException(failure);
                }
            }
        }

        private bool HasWorkLeft(int start, int end)
        {
            for (var index = start; index < end; index++)
            {
                var (stage, _, hasWorkLeft) = _parts[index];

                try
                {
                    if (hasWorkLeft())
                    {
                        return true;
                    }
                }
                catch (Exception failure)
                {
                    // A part that cannot tell holds nothing back: the quit must not hang on it.
                    Debug.LogError(
                        $"NetRumble quit: a part of the stage {stage} could not tell whether work is left, so the drain goes on without it.");
                    Debug.LogException(failure);
                }
            }

            return false;
        }

        /// <summary>Lets the next quit request through, and asks Unity to quit again.</summary>
        private void QuitNow()
        {
            _draining = false;
            _letsQuit = true;
            Application.Quit();
        }
    }
}
