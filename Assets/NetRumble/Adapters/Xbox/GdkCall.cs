// The record of one GDK call of the game, from its start until its callback has closed what the call owns.
#nullable enable

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// The record of one GDK call that the game started on the task queue of <see cref="GamingRuntimeHost"/>,
    /// or on a task queue that an adapter owns and dispatches itself, such as the queue of the reports.
    /// The host keeps it until the callback of the call has run.
    /// </summary>
    /// <remarks>
    /// A step of the game can end before its GDK call does: a sign-out or a deadline ends the step
    /// at once, and the call goes on. The record stays open until the call itself has called back,
    /// so the host never stops the Gaming Runtime under a call that can still run. The callback ends
    /// the record last, after it has closed every handle that the call owns.
    /// </remarks>
    internal sealed class GdkCall
    {
        /// <summary>True once the callback of the call has run and ended the record.</summary>
        public bool HasEnded { get; private set; }

        /// <summary>
        /// Ends the record. Only the callback of the call calls it, as its last step. The callback
        /// runs on the main thread: inside the dispatch of its queue, or inside the call when the call
        /// cannot start.
        /// </summary>
        public void End() => HasEnded = true;
    }
}
