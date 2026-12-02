using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// A fixed-size table of operations. A feature starts its operations here and gives their handles to the game.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The feature calls <see cref="Start"/> when a command starts work, and <see cref="Complete"/> when the SDK
    /// gives the result. In its pump step, it calls <see cref="ExpireDeadlines"/>, so that each late operation ends
    /// as timed out. When its session ends, it calls <see cref="EndAll"/>. At shutdown, it calls <see cref="Close"/>.
    /// </para>
    /// <para>
    /// The first end of an operation wins: completion, cancel, deadline, end of session or shutdown.
    /// So the game sees exactly one final result. A result that arrives later is refused,
    /// and the feature cleans up what it belongs to. The capacity comes from the caller. A full table returns
    /// <see cref="KitErrorCode.PoolFull"/> and never grows by itself. Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class OperationTable
    {
        private readonly SlotAllocator _slots;
        private Entry[] _entries;
        private int _pendingCount;
        private bool _closed;

        /// <summary>
        /// Makes an empty table.
        /// </summary>
        /// <param name="capacity">The number of operations that can be live at once, from 1 to
        /// <see cref="SlotAllocator.MaxCapacity"/>. An operation is live until the game releases its handle.</param>
        /// <remarks>
        /// The table allocates its arrays here, at setup or during warm-up.
        /// </remarks>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> is outside the range.</exception>
        public OperationTable(int capacity)
        {
            _slots = new SlotAllocator(capacity);
            _entries = new Entry[capacity];
        }

        /// <summary>
        /// Gets the number of operations that can be live at once.
        /// </summary>
        /// <remarks>
        /// It also counts each slot that retired after 4,294,967,295 uses.
        /// The table never uses such a slot again, so the number of usable slots can be less than this value.
        /// See <see cref="SlotAllocator"/>.
        /// </remarks>
        public int Capacity
        {
            [HotPath]
            get => _slots.Capacity;
        }

        /// <summary>
        /// Gets the number of live operations: the running ones,
        /// and the ended ones whose handles the game has not released.
        /// </summary>
        public int Count
        {
            [HotPath]
            get => _slots.Count;
        }

        /// <summary>
        /// Gets the number of running operations.
        /// </summary>
        public int PendingCount
        {
            [HotPath]
            get => _pendingCount;
        }

        /// <summary>
        /// Starts an operation.
        /// </summary>
        /// <param name="deadline">The instant when the operation ends as timed out, if it has not ended before.</param>
        /// <param name="handle">The handle of the operation, or the default handle when the start failed.</param>
        /// <returns>
        /// Success, <see cref="KitErrorCode.PoolFull"/> when no slot is free,
        /// or <see cref="KitErrorCode.ShutDown"/> after <see cref="Close"/>.
        /// </returns>
        [HotPath]
        public KitResult Start(MonotonicTime deadline, out OperationHandle handle)
        {
            handle = default;
            if (_closed)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            KitResult acquired = _slots.Acquire(out SlotId slot);
            if (acquired.Failed)
            {
                return acquired;
            }

            ref Entry entry = ref _entries[slot.Index];
            entry.Slot = slot;
            entry.Deadline = deadline;
            entry.Result = KitResult.Success;
            entry.Pending = true;
            entry.Released = false;
            _pendingCount++;
            handle = new OperationHandle(this, slot);
            return KitResult.Success;
        }

        /// <summary>
        /// Gives a running operation its final result. The feature calls it when the SDK reports the result.
        /// </summary>
        /// <param name="handle">The handle that <see cref="Start"/> gave.</param>
        /// <param name="result">The final result.</param>
        /// <returns>
        /// Success when the result is now the final result. <see cref="KitErrorCode.OperationEnded"/> when the
        /// operation had ended already, for example by cancel or deadline. <see cref="KitErrorCode.InvalidHandle"/>
        /// when the handle is from another table, or the slot serves another operation now.
        /// For both failures, the result never reaches the game, so clean up the work that it belongs to.
        /// </returns>
        /// <remarks>
        /// When the game has released the handle, the slot comes free here, and the result is dropped.
        /// </remarks>
        [HotPath]
        public KitResult Complete(OperationHandle handle, KitResult result)
        {
            if (!ReferenceEquals(handle.Table, this) || !_slots.IsLive(handle.Slot))
            {
                return KitResult.Failure(KitErrorCode.InvalidHandle);
            }

            return TryEnd(handle.Slot.Index, result)
                ? KitResult.Success
                : KitResult.Failure(KitErrorCode.OperationEnded);
        }

        /// <summary>
        /// Tells whether an operation still runs: no completion, cancel,
        /// deadline, end of session or shutdown has ended it yet.
        /// </summary>
        /// <param name="handle">The handle that <see cref="Start"/> gave, or a copy of it.
        /// It still works here after the game released the handle.</param>
        /// <returns>
        /// True while the operation runs, also after the game released its handle.
        /// False when the operation has ended. Also false for the default handle, for a handle of another table,
        /// and for a handle whose slot serves another operation now.
        /// </returns>
        /// <remarks>
        /// The feature that started the operation uses it to follow the operation.
        /// <see cref="OperationHandle.Status"/> cannot do this: after the game releases the handle,
        /// it reads <see cref="OperationStatus.Invalid"/>, both while the operation still runs and after it has ended.
        /// </remarks>
        [HotPath]
        public bool IsRunning(OperationHandle handle) =>
            ReferenceEquals(handle.Table, this) && _slots.IsLive(handle.Slot) && _entries[handle.Slot.Index].Pending;

        /// <summary>
        /// Ends each running operation whose deadline has passed, with the result <see cref="KitErrorCode.TimedOut"/>.
        /// </summary>
        /// <param name="now">The current instant, from the same clock as the deadlines.</param>
        [HotPath]
        public void ExpireDeadlines(MonotonicTime now)
        {
            if (_pendingCount == 0)
            {
                return;
            }

            KitResult timedOut = KitResult.Failure(KitErrorCode.TimedOut);
            Entry[] entries = _entries;
            for (int index = 0; index < entries.Length; index++)
            {
                if (entries[index].Pending && entries[index].Deadline <= now)
                {
                    TryEnd(index, timedOut);
                }
            }
        }

        /// <summary>
        /// Ends every running operation with the same failure, for example when a session ends.
        /// </summary>
        /// <param name="reason">The error code of the final results.</param>
        /// <returns>
        /// Success, or <see cref="KitErrorCode.InvalidArgument"/> when
        /// <paramref name="reason"/> is <see cref="KitErrorCode.None"/>.
        /// </returns>
        /// <remarks>
        /// The handles stay readable, so the game sees each final result.
        /// A result that the SDK gives later for one of these operations is refused.
        /// </remarks>
        [HotPath]
        public KitResult EndAll(KitErrorCode reason)
        {
            if (reason == KitErrorCode.None)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (_pendingCount == 0)
            {
                return KitResult.Success;
            }

            KitResult ended = KitResult.Failure(reason);
            Entry[] entries = _entries;
            for (int index = 0; index < entries.Length; index++)
            {
                if (entries[index].Pending)
                {
                    TryEnd(index, ended);
                }
            }

            return KitResult.Success;
        }

        /// <summary>
        /// Closes the table at shutdown. Every running operation ends with <see cref="KitErrorCode.ShutDown"/>,
        /// and every later <see cref="Start"/> fails with <see cref="KitErrorCode.ShutDown"/>.
        /// </summary>
        /// <remarks>
        /// The handles stay readable, so the game sees each final result.
        /// A result that the SDK gives after this call never reaches the game.
        /// </remarks>
        public void Close()
        {
            _closed = true;
            EndAll(KitErrorCode.ShutDown);
        }

        /// <summary>
        /// Adds slots, because the game asked the pool of operations to grow.
        /// </summary>
        /// <param name="additionalCapacity">The number of slots to add.
        /// The new capacity must not be more than <see cref="SlotAllocator.MaxCapacity"/>.</param>
        /// <returns>
        /// Success, or <see cref="KitErrorCode.InvalidArgument"/> when the number is not valid. Then nothing changes.
        /// </returns>
        /// <remarks>
        /// This method allocates a new array, so call it only when the game asks the pool to grow.
        /// Handles that the table gave before stay valid.
        /// </remarks>
        public KitResult Grow(int additionalCapacity)
        {
            if (!_slots.CanGrowBy(additionalCapacity))
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            var entries = new Entry[_entries.Length + additionalCapacity];
            Array.Copy(_entries, entries, _entries.Length);
            KitResult grown = _slots.Grow(additionalCapacity);
            if (grown.Failed)
            {
                return grown;
            }

            _entries = entries;
            return KitResult.Success;
        }

        internal OperationStatus StatusOf(SlotId slot)
        {
            if (!IsHandleLive(slot))
            {
                return OperationStatus.Invalid;
            }

            return _entries[slot.Index].Pending ? OperationStatus.Pending : OperationStatus.Completed;
        }

        internal bool TryGetResult(SlotId slot, out KitResult result)
        {
            if (!IsHandleLive(slot))
            {
                result = KitResult.Failure(KitErrorCode.InvalidHandle);
                return false;
            }

            ref Entry entry = ref _entries[slot.Index];
            if (entry.Pending)
            {
                result = KitResult.Failure(KitErrorCode.InvalidState);
                return false;
            }

            result = entry.Result;
            return true;
        }

        internal KitResult Cancel(SlotId slot)
        {
            if (!IsHandleLive(slot))
            {
                return KitResult.Failure(KitErrorCode.InvalidHandle);
            }

            return TryEnd(slot.Index, KitResult.Failure(KitErrorCode.Canceled))
                ? KitResult.Success
                : KitResult.Failure(KitErrorCode.OperationEnded);
        }

        internal KitResult Release(SlotId slot)
        {
            if (!IsHandleLive(slot))
            {
                return KitResult.Failure(KitErrorCode.InvalidHandle);
            }

            ref Entry entry = ref _entries[slot.Index];
            if (entry.Pending)
            {
                // The operation goes on. TryEnd frees the slot when it ends.
                entry.Released = true;
                return KitResult.Success;
            }

            return _slots.Release(slot);
        }

        // A handle is live while its slot serves its operation and the game has not released it.
        private bool IsHandleLive(SlotId slot) => _slots.IsLive(slot) && !_entries[slot.Index].Released;

        // Gives a running operation its final result. Returns false when the operation had ended already.
        private bool TryEnd(int index, KitResult result)
        {
            ref Entry entry = ref _entries[index];
            if (!entry.Pending)
            {
                return false;
            }

            entry.Pending = false;
            entry.Result = result;
            _pendingCount--;
            if (entry.Released)
            {
                _slots.Release(entry.Slot);
            }

            return true;
        }

        private struct Entry
        {
            public SlotId Slot;
            public MonotonicTime Deadline;
            public KitResult Result;
            public bool Pending;
            public bool Released;
        }
    }
}
