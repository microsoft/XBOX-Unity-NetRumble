#nullable enable

using System;

namespace NetRumble.Platform
{
    /// <summary>
    /// The thread that made an adapter. Every adapter call checks it, because NetRumble's
    /// rules are single threaded.
    /// </summary>
    /// <remarks>
    /// Start-up code makes the adapters on the game's main thread. Each adapter completes
    /// its tasks and raises its events there, from its own update (<c>IMatchTransport</c>,
    /// <c>IIdentityService</c>, <c>IGameSaveService</c>). A call from another thread is a
    /// bug, so the check throws.
    /// </remarks>
    public readonly struct MainThreadCheck
    {
        private readonly int _threadId;

        private MainThreadCheck(int threadId) => _threadId = threadId;

        /// <summary>Captures the current thread. Call it on the main thread, in the adapter's constructor.</summary>
        public static MainThreadCheck Capture() => new MainThreadCheck(Environment.CurrentManagedThreadId);

        /// <summary>Throws when the caller is not on the captured thread.</summary>
        /// <exception cref="InvalidOperationException">The caller is on another thread.</exception>
        public void Verify()
        {
            if (Environment.CurrentManagedThreadId != _threadId)
            {
                throw new InvalidOperationException("Call this adapter only on the game's main thread.");
            }
        }
    }
}
