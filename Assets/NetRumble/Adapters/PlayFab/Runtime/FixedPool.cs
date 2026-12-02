using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// A fixed-size pool of reusable objects.
    /// </summary>
    /// <typeparam name="T">The type of the pooled items.</typeparam>
    /// <remarks>
    /// The capacity comes from the caller.
    /// The pool creates all of its items when it is made, so it allocates at setup or during warm-up.
    /// A full pool returns <see cref="KitErrorCode.PoolFull"/>, and it never grows by itself.
    /// It grows only in <see cref="Grow"/>, when the game asks.
    /// The pool does not reset items. Reset an item before you return it.
    /// Use it on the main thread only.
    /// </remarks>
    public sealed class FixedPool<T>
        where T : class
    {
        private readonly SlotAllocator _slots;
        private readonly Func<T> _create;
        private T[] _items;

        /// <summary>
        /// Makes a pool and creates all of its items.
        /// </summary>
        /// <param name="capacity">The number of items, from 1 to <see cref="SlotAllocator.MaxCapacity"/>.</param>
        /// <param name="create">Creates one item.
        /// The pool calls it here and in <see cref="Grow"/>, never in steady state.</param>
        /// <exception cref="ArgumentNullException"><paramref name="create"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> is outside the range.</exception>
        /// <exception cref="InvalidOperationException"><paramref name="create"/> returned null.</exception>
        public FixedPool(int capacity, Func<T> create)
        {
            _create = create ?? throw new ArgumentNullException(nameof(create));
            _slots = new SlotAllocator(capacity);
            _items = new T[capacity];
            CreateItems(_items, 0, capacity);
        }

        /// <summary>
        /// Gets the number of items in the pool.
        /// </summary>
        /// <remarks>
        /// It also counts each item whose slot retired after 4,294,967,295 uses. The pool never lends such an item
        /// again, so the number of items that it can lend can be less than this value. See <see cref="SlotAllocator"/>.
        /// </remarks>
        public int Capacity
        {
            [HotPath]
            get => _slots.Capacity;
        }

        /// <summary>
        /// Gets the number of lent items.
        /// </summary>
        public int Count
        {
            [HotPath]
            get => _slots.Count;
        }

        /// <summary>
        /// Lends a free item.
        /// </summary>
        /// <param name="lease">The lease of the item, or the default value when no item is free.</param>
        /// <returns>Success, or <see cref="KitErrorCode.PoolFull"/> when no item is free.</returns>
        [HotPath]
        public KitResult Rent(out PoolLease<T> lease)
        {
            KitResult acquired = _slots.Acquire(out SlotId slot);
            if (acquired.Failed)
            {
                lease = default;
                return acquired;
            }

            lease = new PoolLease<T>(slot, _items[slot.Index]);
            return KitResult.Success;
        }

        /// <summary>
        /// Takes a lent item back.
        /// </summary>
        /// <param name="lease">The lease that <see cref="Rent"/> gave.</param>
        /// <returns>
        /// Success, or <see cref="KitErrorCode.InvalidHandle"/> when the
        /// lease is not live, for example when it came back already.
        /// </returns>
        [HotPath]
        public KitResult Return(in PoolLease<T> lease)
        {
            SlotId slot = lease.Slot;
            if (!_slots.IsLive(slot) || !ReferenceEquals(_items[slot.Index], lease.Item))
            {
                return KitResult.Failure(KitErrorCode.InvalidHandle);
            }

            return _slots.Release(slot);
        }

        /// <summary>
        /// Adds new items, because the game asked the pool to grow.
        /// </summary>
        /// <param name="additionalCapacity">The number of items to add.
        /// The new capacity must not be more than <see cref="SlotAllocator.MaxCapacity"/>.</param>
        /// <returns>
        /// Success, or <see cref="KitErrorCode.InvalidArgument"/> when the number is not valid. Then nothing changes.
        /// </returns>
        /// <remarks>
        /// This method allocates the new items and a new array, so call it only when the game asks the pool to grow.
        /// Leases that the pool gave before stay valid.
        /// </remarks>
        /// <exception cref="InvalidOperationException">The function that creates items returned null.</exception>
        public KitResult Grow(int additionalCapacity)
        {
            if (!_slots.CanGrowBy(additionalCapacity))
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            int capacity = _items.Length;
            var items = new T[capacity + additionalCapacity];
            Array.Copy(_items, items, capacity);
            CreateItems(items, capacity, items.Length);
            KitResult grown = _slots.Grow(additionalCapacity);
            if (grown.Failed)
            {
                return grown;
            }

            _items = items;
            return KitResult.Success;
        }

        private void CreateItems(T[] items, int first, int end)
        {
            for (int index = first; index < end; index++)
            {
                items[index] = _create()
                    ?? throw new InvalidOperationException("The function that creates pool items returned null.");
            }
        }
    }
}
