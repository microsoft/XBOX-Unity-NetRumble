namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// A clock that never goes back. The PlayFab adapter uses it for the deadlines of operations.
    /// </summary>
    /// <remarks>
    /// Core reads no clock by itself, so the caller injects one.
    /// The Runtime assembly provides the clock for Unity.
    /// </remarks>
    public interface IMonotonicClock
    {
        /// <summary>
        /// Gets the current instant.
        /// </summary>
        /// <remarks>
        /// The PlayFab adapter reads it in steady state, so an implementation must not allocate.
        /// </remarks>
        MonotonicTime Now
        {
            [HotPath]
            get;
        }
    }
}
