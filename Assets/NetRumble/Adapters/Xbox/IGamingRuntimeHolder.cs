// Work outside the Xbox Gaming Runtime's host that can still need it, such as a PlayFab adapter runtime that outlives
// it.
#nullable enable

namespace NetRumble.Adapters.Xbox
{
    /// <summary>
    /// Work outside <see cref="GamingRuntimeHost"/> that can still need the Xbox Gaming Runtime, also when no object
    /// of this session owns that work. The host neither starts nor stops the runtime while that work holds it.
    /// </summary>
    /// <remarks>
    /// The PlayFab adapter implements it for the PlayFab adapter, whose runtime can go on waiting for its native
    /// work after its own session has ended, and can still get callbacks through the Gaming Runtime then.
    /// This assembly uses no PlayFab type, so the host asks through this interface. Use it on the main thread only.
    /// </remarks>
    public interface IGamingRuntimeHolder
    {
        /// <summary>True while that work runs, or can still get callbacks through the Gaming Runtime.</summary>
        bool HoldsRuntime { get; }
    }
}
