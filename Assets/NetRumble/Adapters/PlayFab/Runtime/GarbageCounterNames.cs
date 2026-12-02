namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// The names of Unity's garbage counters, for code that reads them with <c>Unity.Profiling.ProfilerRecorder</c>,
    /// such as a measurement overlay.
    /// </summary>
    /// <remarks>
    /// Read them in the category <c>ProfilerCategory.Memory</c>.
    /// Unity publishes these counters in the Editor and in development players only.
    /// </remarks>
    public static class GarbageCounterNames
    {
        /// <summary>
        /// The bytes of managed memory that the current frame allocated.
        /// </summary>
        public const string AllocatedInFrame = "GC Allocated In Frame";

        /// <summary>
        /// The number of managed allocations in the current frame.
        /// </summary>
        public const string AllocationCountInFrame = "GC Allocation In Frame Count";
    }
}