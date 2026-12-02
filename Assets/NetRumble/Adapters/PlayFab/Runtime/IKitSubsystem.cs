namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// A part of the PlayFab adapter that the pump moves forward each
    /// frame and shuts down in order, for example the Party owner.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The Runtime assembly owns the pump and the lifecycle.
    /// It calls these members on the main thread only, in this order:
    /// </para>
    /// <list type="number">
    /// <item><description>It starts the subsystems in the order of their dependencies:
    /// a subsystem starts after the subsystems that it uses.</description></item>
    /// <item><description>Each frame, it calls <see cref="Pump"/> once
    /// on each running subsystem, in start order.</description></item>
    /// <item><description>At shutdown, it shuts the subsystems down one at a time, in reverse start order.
    /// So package handles close before the PlayFab services that they use.</description></item>
    /// <item><description>For each subsystem, it calls <see cref="BeginShutdown"/> once.
    /// Then it calls <see cref="Pump"/> on each subsystem that is not shut down yet,
    /// until <see cref="IsShutDown"/> is true or the time limit of the shutdown passes.</description></item>
    /// <item><description>When the time limit passes, it calls <see cref="ForceShutdown"/> once. After that call,
    /// it never calls <see cref="Pump"/>, <see cref="BeginShutdown"/> or <see cref="ForceShutdown"/> again. It goes on
    /// with the next subsystem, but it keeps reading <see cref="IsShutDown"/> until it is true.</description></item>
    /// <item><description>After a subsystem reports <see cref="IsShutDown"/>,
    /// the runtime calls no member of it again.</description></item>
    /// <item><description>The runtime closes PlayFab services only when every subsystem reports
    /// <see cref="IsShutDown"/> and every task of the PlayFab SDK has ended, so package handles close first,
    /// also after a forced shutdown. Until that close has ended, the runtime keeps its ownership:
    /// its place in the process, its hooks into the host, and its hold on script reloads and quits.
    /// Only then the shutdown ends, and the game may shut down the Gaming Runtime.</description></item>
    /// </list>
    /// </remarks>
    public interface IKitSubsystem
    {
        /// <summary>
        /// Gets a value that is true when the subsystem has finished its shutdown
        /// and no native callback can still reach its managed code. It stays true.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Keep it false while a native call that the subsystem started can still call back,
        /// also after <see cref="ForceShutdown"/>. Until then, the runtime keeps its ownership,
        /// so Unity does not unload the code that the callback reaches.
        /// </para>
        /// <para>
        /// The runtime reads it on the main thread, in each frame of the shutdown, until it is true. When a callback
        /// arrives on another thread, make the value safe to read from the main thread. The read must not block.
        /// </para>
        /// </remarks>
        bool IsShutDown { get; }

        /// <summary>
        /// Moves the subsystem forward by one step.
        /// </summary>
        /// <param name="now">The current instant, from the clock of the deadlines.</param>
        /// <remarks>
        /// <para>
        /// The pump calls it once each frame while the subsystem runs, and again and again while it shuts down. Here
        /// the subsystem processes the state changes of the SDK, ends operations, expires deadlines and raises events.
        /// </para>
        /// <para>
        /// Data from the SDK is valid only during this call, so copy what you keep.
        /// It runs every frame, so it must not allocate in steady state.
        /// </para>
        /// </remarks>
        [HotPath]
        void Pump(MonotonicTime now);

        /// <summary>
        /// Starts the shutdown of the subsystem. The pump calls it once.
        /// </summary>
        /// <remarks>
        /// It must not block or wait. From this call on, the subsystem does these things:
        /// it refuses new work with <c>KitErrorCode.ShutDown</c>;
        /// it ends each running operation with <c>KitErrorCode.ShutDown</c>, so the game sees each final result;
        /// it closes its listener registries, so no event reaches the game any more;
        /// and it starts to close its native handles.
        /// </remarks>
        void BeginShutdown();

        /// <summary>
        /// Ends the shutdown at once, because its time limit passed. The pump calls it at most once.
        /// </summary>
        /// <remarks>
        /// The subsystem closes what it can without waiting, and it logs what it could not close.
        /// It ignores every later callback or result safely, so none reaches the game.
        /// When a later result holds a native handle, such as a PlayFab entity, the subsystem still closes that handle.
        /// It keeps <see cref="IsShutDown"/> false until no native callback can reach its managed code any more,
        /// and until it has closed those handles, because PlayFab services close after it.
        /// </remarks>
        void ForceShutdown();
    }
}
