namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// The status of an operation, as its handle sees it.
    /// </summary>
    public enum OperationStatus
    {
        /// <summary>
        /// The handle refers to no live operation. It is the default handle, or it was released.
        /// </summary>
        Invalid = 0,

        /// <summary>
        /// The operation is still running.
        /// </summary>
        Pending = 1,

        /// <summary>
        /// The operation has ended. Its final result does not change any more.
        /// </summary>
        Completed = 2,
    }
}
