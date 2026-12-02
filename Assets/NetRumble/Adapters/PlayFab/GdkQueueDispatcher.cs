// Lets the PlayFab adapter run the ready GDK callbacks of NetRumble's task queue while the PlayFab adapter shuts down.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.Xbox;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// The GDK completion dispatcher that the PlayFab adapter calls while it shuts down. It runs the GDK
    /// callbacks that are ready on the task queue of <see cref="GamingRuntimeHost"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// While the PlayFab adapter runs, the start-up dispatches the queue once a frame, and the PlayFab adapter never
    /// calls this dispatcher. At its shutdown, the PlayFab adapter can wait for a GDK callback, and in the
    /// Editor that wait can go on after Play Mode has stopped, when the start-up no longer runs. So
    /// the PlayFab adapter calls this dispatcher once for each check of its shutdown, on the main thread.
    /// </para>
    /// <para>
    /// The dispatch of the host already follows the PlayFab adapter's rules for a dispatcher: it never
    /// waits, it runs at most a fixed number of callbacks, and it does nothing while the queue does
    /// not run, also after the host has begun to close it. This class is a plain object, so it stays
    /// valid after Play Mode stops. The game and the PlayFab adapter share the queue, so a dispatch can also
    /// run the game's own callbacks.
    /// </para>
    /// </remarks>
    internal sealed class GdkQueueDispatcher : IGdkCompletionDispatcher
    {
        private readonly GamingRuntimeHost _runtime;

        /// <param name="runtime">The host of the Gaming Runtime, which owns the GDK task queue.</param>
        public GdkQueueDispatcher(GamingRuntimeHost runtime)
        {
            _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        }

        /// <inheritdoc />
        public void DispatchReadyCompletions() => _runtime.DispatchCompletions();
    }
}
