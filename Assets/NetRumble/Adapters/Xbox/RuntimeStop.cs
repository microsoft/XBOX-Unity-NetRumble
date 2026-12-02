// How a stop of the Xbox Gaming Runtime went, which the host of the runtime tells the start-up for its outcome line.
#nullable enable

namespace NetRumble.Adapters.Xbox
{
    /// <summary>How a stop of the Gaming Runtime went.</summary>
    public enum RuntimeStopOutcome : byte
    {
        /// <summary>The host closed the GDK task queue and stopped the runtime.</summary>
        Stopped = 1,

        /// <summary>The host never started the runtime, so it had nothing to stop.</summary>
        NotRunning = 2,

        /// <summary>
        /// The runtime is still needed: GDK calls of the game have not called back, or a runtime of
        /// the PlayFab adapter still holds the process. So the stop waits. In the Editor, the stop comes later.
        /// </summary>
        Waits = 3,

        /// <summary>
        /// The runtime is still needed as the game quits, or a script reload
        /// came while GDK calls ran, so it stays open until the process ends.
        /// </summary>
        KeptOpen = 4,
    }

    /// <summary>
    /// One report of a stop of the Gaming Runtime: how it went, how many GDK calls of
    /// the game still ran, and whether a runtime of the PlayFab adapter still held the process.
    /// </summary>
    public readonly struct RuntimeStop
    {
        internal RuntimeStop(RuntimeStopOutcome outcome, int runningCalls, bool playFabAdapterHoldsRuntime)
        {
            Outcome = outcome;
            RunningCalls = runningCalls;
            PlayFabAdapterHoldsRuntime = playFabAdapterHoldsRuntime;
        }

        /// <summary>How the stop went.</summary>
        public RuntimeStopOutcome Outcome { get; }

        /// <summary>The GDK calls of the game that had not called back, or 0.</summary>
        public int RunningCalls { get; }

        /// <summary>
        /// True when a runtime of the PlayFab adapter still held the process, so the game could not stop the runtime.
        /// </summary>
        public bool PlayFabAdapterHoldsRuntime { get; }
    }
}
