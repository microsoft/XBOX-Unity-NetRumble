namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// The states of a <see cref="KitRuntime"/>.
    /// </summary>
    /// <remarks>
    /// A runtime moves only forward: from <see cref="Running"/> to
    /// <see cref="ShuttingDown"/>, then to <see cref="ShutDown"/>.
    /// </remarks>
    public enum KitRuntimeState
    {
        /// <summary>
        /// The runtime runs. PlayFab services are open, and the pump moves each subsystem forward.
        /// </summary>
        Running = 0,

        /// <summary>
        /// The runtime shuts its subsystems down in reverse start order and closes PlayFab services.
        /// It stays in this state while its native work still runs after the time limit. Then it keeps
        /// waiting by itself, once a frame, and it keeps its ownership. Do not stop the Gaming Runtime yet.
        /// </summary>
        ShuttingDown = 1,

        /// <summary>
        /// The runtime has done all that it can to close what it owns, and its native work has ended.
        /// <see cref="KitRuntime.Shutdown"/> returns the outcome of the shutdown.
        /// When it is success, everything closed, and the game may stop the Gaming Runtime.
        /// </summary>
        ShutDown = 2,
    }
}
