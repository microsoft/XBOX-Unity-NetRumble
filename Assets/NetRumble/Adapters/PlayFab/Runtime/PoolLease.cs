namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// An item that a <see cref="FixedPool{T}"/> lent, with the slot that proves where it came from.
    /// </summary>
    /// <typeparam name="T">The type of the pooled items.</typeparam>
    /// <remarks>
    /// Keep the lease while you use the item, and give the lease back to <see cref="FixedPool{T}.Return"/>.
    /// The default value holds no item.
    /// </remarks>
    public readonly struct PoolLease<T>
        where T : class
    {
        internal PoolLease(SlotId slot, T item)
        {
            Slot = slot;
            Item = item;
        }

        /// <summary>
        /// Gets the lent item. It is null for the default value.
        /// </summary>
        public T Item
        {
            [HotPath]
            get;
        }

        internal SlotId Slot { get; }
    }
}
