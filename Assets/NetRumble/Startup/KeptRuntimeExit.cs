// The bounded end of a Windows player whose Gaming Runtime stays open at the quit: one line, then the process ends.
#nullable enable

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using NetRumble.Adapters.PlayFab;
using NetRumble.Adapters.Xbox;
using NetRumble.Platform;

namespace NetRumble.Startup
{
    /// <summary>
    /// Ends a Windows player at once after the start-up's own end, when the Gaming Runtime stays open: the stop of
    /// the runtime kept it open, or the PlayFab adapter's shutdown kept the XBOX side open, so the runtime's stop never
    /// ran.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The host of the Gaming Runtime keeps the runtime and the GDK task queue open while a
    /// GDK call of the game has not called back (<see cref="RuntimeStopOutcome.KeptOpen"/>),
    /// for example a cleanup of XBOX services with no answer within its 5 seconds. A shutdown of the PlayFab adapter
    /// that does not let the XBOX side stop (<see cref="PlayFabShutdown.LetsXboxSideStop"/>) keeps them open too,
    /// because the start-up then never stops the XBOX side and the runtime. Then nothing closes the queue,
    /// so the thread of Unity's GDK package that dispatches it keeps running, and the end of the IL2CPP runtime
    /// after the game's end waits for its managed threads with no time limit. So the process may never end.
    /// </para>
    /// <para>
    /// So, right after <c>shutdown quit done</c>, it writes <c>shutdown process terminating
    /// reason=gaming-runtime-kept</c>, and it ends the process with the exit code 0 through <see cref="IProcessEnd"/>.
    /// The game's own end has run then. The end skips what Unity does after the game's end:
    /// the end of Unity's modules, such as the lines of the physics and of the Input System that a normal end writes;
    /// in a development build, the end of the player connection with its report of the memory;
    /// the end of the IL2CPP runtime; and the notice of the end of the process to each native library.
    /// After a shutdown of the PlayFab adapter whose native work still runs, it also ends that work.
    /// It also skips the end of a component that Unity destroys after the start-up's component: only the host of a
    /// match, whose match the play flow has ended before. It does not skip the save of PlayerPrefs, which Unity makes
    /// during <c>OnApplicationQuit</c>, before any component's end, and the game writes no PlayerPrefs in a player.
    /// </para>
    /// <para>
    /// A stop that stopped the runtime, or that had nothing to stop, after a shutdown of the PlayFab
    /// adapter that let the XBOX side stop, changes nothing, and Unity ends the player as before.
    /// </para>
    /// </remarks>
    internal sealed class KeptRuntimeExit
    {
        // The game's own end has run, so the process ends as a quit that worked.
        private const int ExitCode = 0;

        private readonly IProcessEnd _process;
        private bool _runtimeKept;

        /// <param name="process">Ends the process at once.</param>
        /// <exception cref="ArgumentNullException"><paramref name="process"/> is null.</exception>
        public KeptRuntimeExit(IProcessEnd process)
        {
            _process = process ?? throw new ArgumentNullException(nameof(process));
        }

        /// <summary>
        /// Records a report of the stop of the Gaming Runtime.
        /// <see cref="PlatformHosts"/> adds it to the host's <c>StopReported</c>.
        /// </summary>
        public void Record(RuntimeStop stop)
        {
            if (stop.Outcome == RuntimeStopOutcome.KeptOpen)
            {
                _runtimeKept = true;
            }
        }

        /// <summary>
        /// Records the end of the PlayFab adapter's shutdown.
        /// <see cref="PlatformHosts"/> adds it to the host's <c>ShutdownEnded</c>.
        /// A shutdown that does not let the XBOX side stop keeps the runtime open.
        /// </summary>
        public void Record(PlayFabShutdown shutdown)
        {
            if (!shutdown.LetsXboxSideStop)
            {
                _runtimeKept = true;
            }
        }

        /// <summary>
        /// Ends the process at once, after its line, when the runtime stays open; else it does nothing.
        /// Call it last in the owner's end. The game calls it right after <c>shutdown quit done</c>.
        /// </summary>
        /// <exception cref="InvalidOperationException">Windows did not end the process.</exception>
        public void EndIfKept()
        {
            if (!_runtimeKept)
            {
                return;
            }

            PlatformOutcomes.ProcessTerminating();
            _process.EndNow(ExitCode);
        }
    }
}
#endif