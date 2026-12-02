// The end of the game's own process at once, for KeptRuntimeExit. Its Windows player adapter is WindowsProcessEnd.
#nullable enable

namespace NetRumble.Platform
{
    /// <summary>Ends the game's own process at once.</summary>
    /// <remarks>
    /// The start-up of a Windows player uses it only after its own end,
    /// when the Gaming Runtime stays open at the quit. Only a Windows player has an adapter.
    /// </remarks>
    public interface IProcessEnd
    {
        /// <summary>
        /// Ends the process now, with <paramref name="exitCode"/>.
        /// No later code of the game, of Unity or of a native library runs after it.
        /// </summary>
        /// <param name="exitCode">The exit code of the process.</param>
        /// <exception cref="System.InvalidOperationException">The platform did not end the process.</exception>
        void EndNow(int exitCode);
    }
}