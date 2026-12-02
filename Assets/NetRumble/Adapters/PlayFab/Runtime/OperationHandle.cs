using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// A handle to one PlayFab adapter operation.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Poll <see cref="Status"/> or <see cref="TryGetResult"/> to wait for the operation.
    /// Call <see cref="Cancel"/> to cancel it, and <see cref="Release"/> when you no longer need it.
    /// </para>
    /// <para>
    /// Every operation ends with exactly one final result: a success, a failure, canceled, timed out or shut down.
    /// The result stays readable until you release the handle, so you cannot miss it.
    /// Release every handle. An operation that you never release keeps its slot,
    /// and the table returns <see cref="KitErrorCode.PoolFull"/> when no slot is free.
    /// </para>
    /// <para>
    /// A released or stale handle never reads the result of another operation, because each use of a slot has its own
    /// generation. The handle is a small value type, so a copy allocates nothing. Use it on the main thread only.
    /// </para>
    /// </remarks>
    public readonly struct OperationHandle : IEquatable<OperationHandle>
    {
        private readonly OperationTable _table;
        private readonly SlotId _slot;

        internal OperationHandle(OperationTable table, SlotId slot)
        {
            _table = table;
            _slot = slot;
        }

        /// <summary>
        /// Gets the status of the operation.
        /// </summary>
        /// <remarks>
        /// After <see cref="Release"/>, it reads <see cref="OperationStatus.Invalid"/>, also while the operation still
        /// runs. A feature that must know whether its operation still runs uses <see cref="OperationTable.IsRunning"/>.
        /// </remarks>
        public OperationStatus Status
        {
            [HotPath]
            get => _table == null ? OperationStatus.Invalid : _table.StatusOf(_slot);
        }

        internal OperationTable Table => _table;

        internal SlotId Slot => _slot;

        /// <summary>
        /// Gets the final result of the operation, when it has ended.
        /// </summary>
        /// <param name="result">
        /// The final result when the method returns true.
        /// Otherwise a failure that says why: <see cref="KitErrorCode.InvalidState"/> while the operation runs,
        /// or <see cref="KitErrorCode.InvalidHandle"/> for a handle that is not valid.
        /// </param>
        /// <returns>True when the operation has ended.</returns>
        [HotPath]
        public bool TryGetResult(out KitResult result)
        {
            if (_table == null)
            {
                result = KitResult.Failure(KitErrorCode.InvalidHandle);
                return false;
            }

            return _table.TryGetResult(_slot, out result);
        }

        /// <summary>
        /// Cancels the operation. Its final result becomes <see cref="KitErrorCode.Canceled"/>.
        /// </summary>
        /// <returns>
        /// Success when the operation was still running.
        /// <see cref="KitErrorCode.OperationEnded"/> when it had ended already: its final result does not change.
        /// <see cref="KitErrorCode.InvalidHandle"/> for a handle that is not valid.
        /// </returns>
        /// <remarks>
        /// Cancel is safe at any time, also in the frame where the result arrives.
        /// The feature then stops or cleans up its work in the SDK.
        /// </remarks>
        [HotPath]
        public KitResult Cancel() => _table == null
            ? KitResult.Failure(KitErrorCode.InvalidHandle)
            : _table.Cancel(_slot);

        /// <summary>
        /// Releases the handle, so that its slot can serve another operation.
        /// </summary>
        /// <returns>
        /// Success, or <see cref="KitErrorCode.InvalidHandle"/> for a handle
        /// that is not valid, for example one that was released already.
        /// </returns>
        /// <remarks>
        /// After this call, the handle and every copy of it are not valid.
        /// When the operation still runs, it goes on, and its slot comes free when it ends. Its result is then dropped.
        /// Call <see cref="Cancel"/> first to stop the operation too.
        /// </remarks>
        [HotPath]
        public KitResult Release() => _table == null
            ? KitResult.Failure(KitErrorCode.InvalidHandle)
            : _table.Release(_slot);

        /// <summary>
        /// Tells whether two handles are equal.
        /// </summary>
        /// <param name="left">The first handle.</param>
        /// <param name="right">The second handle.</param>
        /// <returns>True when both handles refer to the same use of the same slot of the same table.</returns>
        [HotPath]
        public static bool operator ==(OperationHandle left, OperationHandle right) => left.Equals(right);

        /// <summary>
        /// Tells whether two handles differ.
        /// </summary>
        /// <param name="left">The first handle.</param>
        /// <param name="right">The second handle.</param>
        /// <returns>True when the handles refer to different operations.</returns>
        [HotPath]
        public static bool operator !=(OperationHandle left, OperationHandle right) => !left.Equals(right);

        /// <summary>
        /// Tells whether this handle equals another handle.
        /// </summary>
        /// <param name="other">The other handle.</param>
        /// <returns>True when both handles refer to the same use of the same slot of the same table.</returns>
        [HotPath]
        public bool Equals(OperationHandle other) => ReferenceEquals(_table, other._table) && _slot.Equals(other._slot);

        /// <summary>
        /// Tells whether this handle equals an object.
        /// </summary>
        /// <param name="obj">The object.</param>
        /// <returns>True when the object is an equal handle.</returns>
        [HotPath]
        public override bool Equals(object obj) => obj is OperationHandle other && Equals(other);

        /// <summary>
        /// Gets a hash code for the handle.
        /// </summary>
        /// <returns>The hash code.</returns>
        [HotPath]
        public override int GetHashCode() => _slot.GetHashCode();
    }
}
