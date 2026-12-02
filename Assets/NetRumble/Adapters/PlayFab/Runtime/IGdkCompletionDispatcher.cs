namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// Runs the GDK completion callbacks that are ready on the game's
    /// GDK task queue, while the PlayFab adapter runtime shuts down.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The default task queue of Unity's GDK package runs a completion callback only when the game dispatches
    /// its completion port, with <c>SDK.XTaskQueueDispatch</c>, or when the game closes the queue. A subsystem
    /// that waits for a GDK callback at shutdown, such as the Party owner, ends only after that callback has run.
    /// The game's own dispatch, for example in a coroutine, stops with Play Mode. So the runtime calls this dispatcher
    /// during its shutdown, once per check, on the main thread, also in Edit Mode after Play Mode has stopped.
    /// While the runtime runs, the game dispatches by itself, and the runtime never calls it.
    /// </para>
    /// <para>
    /// The PlayFab adapter never dispatches a GDK queue by itself. Only the game knows whether its queue
    /// exists and is still open, and <c>XTaskQueueDispatch</c> needs a valid queue handle.
    /// Unity's GDK package 1.7.0 has no public call that says whether its default queue exists or is open.
    /// </para>
    /// <para>An implementation follows these rules:</para>
    /// <list type="bullet">
    /// <item><description>It runs the completion callbacks that are ready now on the game's GDK queue,
    /// for example with <c>SDK.XTaskQueueDispatch(0)</c> until the call returns false or a cap is reached.
    /// It never waits: it always uses the timeout 0.</description></item>
    /// <item><description>It does nothing when the game never created its queue,
    /// or when the game has closed the queue or has begun to close it.</description></item>
    /// <item><description>It stays valid after Play Mode stops and in Edit Mode.
    /// Use a plain C# object or an asset, never a component in a scene.</description></item>
    /// <item><description>It may also run callbacks of the game,
    /// because the game and the PlayFab adapter share the completion port.</description></item>
    /// <item><description>It does not throw. The runtime catches an exception,
    /// logs its HRESULT, and keeps calling.</description></item>
    /// </list>
    /// <para>
    /// A game that never creates the default queue of Unity's GDK package gives no queue to its GDK calls.
    /// Then they use the process task queue, which runs the callbacks on the thread pool by default.
    /// Nothing needs to dispatch them, so such a game gives a dispatcher that does nothing.
    /// </para>
    /// </remarks>
    public interface IGdkCompletionDispatcher
    {
        /// <summary>
        /// Runs the GDK completion callbacks that are ready now. It never waits.
        /// </summary>
        void DispatchReadyCompletions();
    }
}
