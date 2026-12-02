using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// Hands out the slots of a fixed-size table, and checks the IDs that come back.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The capacity comes from the caller.
    /// A full allocator returns <see cref="KitErrorCode.PoolFull"/>, and it never grows by itself.
    /// It grows only in <see cref="Grow"/>, when the game asks.
    /// Each slot has a generation, so a stale <see cref="SlotId"/> never matches a later use of its slot.
    /// Use it on the main thread only.
    /// </para>
    /// <para>
    /// A slot retires after 4,294,967,295 uses, when its generation reaches its largest value. The allocator never uses
    /// a retired slot again, because a new generation would wrap and could match an old ID. <see cref="Capacity"/>
    /// still counts a retired slot, so the number of usable slots can be less than <see cref="Capacity"/>.
    /// </para>
    /// </remarks>
    public sealed class SlotAllocator
    {
        /// <summary>
        /// The largest capacity. It keeps a wrong setting from allocating too much memory.
        /// </summary>
        public const int MaxCapacity = 65536;

        private const uint FirstGeneration = 1;

        private uint[] _generations;
        private bool[] _inUse;
        private int[] _freeSlots;
        private int _freeCount;
        private int _count;

        /// <summary>
        /// Makes an allocator with all of its slots free.
        /// </summary>
        /// <param name="capacity">The number of slots, from 1 to <see cref="MaxCapacity"/>.</param>
        /// <remarks>
        /// The allocator allocates its arrays here, at setup or during warm-up.
        /// </remarks>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> is outside the range.</exception>
        public SlotAllocator(int capacity)
        {
            if (capacity < 1 || capacity > MaxCapacity)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(capacity),
                    capacity,
                    "The capacity must be from 1 to SlotAllocator.MaxCapacity.");
            }

            _generations = new uint[capacity];
            _inUse = new bool[capacity];
            _freeSlots = new int[capacity];
            AddFreeSlots(0, capacity);
        }

        /// <summary>
        /// Gets the number of slots, also the retired ones.
        /// </summary>
        /// <remarks>
        /// A retired slot is never used again, so the number of usable slots can be less than this value.
        /// </remarks>
        public int Capacity
        {
            [HotPath]
            get => _generations.Length;
        }

        /// <summary>
        /// Gets the number of slots in use.
        /// </summary>
        public int Count
        {
            [HotPath]
            get => _count;
        }

        /// <summary>
        /// Takes a free slot.
        /// </summary>
        /// <param name="slot">The ID of the slot, or the default value when no slot is free.</param>
        /// <returns>Success, or <see cref="KitErrorCode.PoolFull"/> when no slot is free.</returns>
        [HotPath]
        public KitResult Acquire(out SlotId slot)
        {
            if (_freeCount == 0)
            {
                slot = default;
                return KitResult.Failure(KitErrorCode.PoolFull);
            }

            _freeCount--;
            int index = _freeSlots[_freeCount];
            _inUse[index] = true;
            _count++;
            slot = new SlotId(index, _generations[index]);
            return KitResult.Success;
        }

        /// <summary>
        /// Frees a slot, so that it can be taken again.
        /// </summary>
        /// <param name="slot">The ID that <see cref="Acquire"/> gave.</param>
        /// <returns>
        /// Success, or <see cref="KitErrorCode.InvalidHandle"/> when
        /// the ID is not live, for example when it was freed already.
        /// </returns>
        [HotPath]
        public KitResult Release(SlotId slot)
        {
            if (!IsLive(slot))
            {
                return KitResult.Failure(KitErrorCode.InvalidHandle);
            }

            int index = slot.Index;
            _inUse[index] = false;
            _count--;
            if (_generations[index] == uint.MaxValue)
            {
                // Retire the slot: its next generation would wrap and could match an old ID.
                return KitResult.Success;
            }

            _generations[index]++;
            _freeSlots[_freeCount] = index;
            _freeCount++;
            return KitResult.Success;
        }

        /// <summary>
        /// Tells whether an ID refers to the current use of a slot.
        /// </summary>
        /// <param name="slot">The ID.</param>
        /// <returns>True when the slot is in use and the generation matches.</returns>
        [HotPath]
        public bool IsLive(SlotId slot)
        {
            int index = slot.Index;
            return (uint)index < (uint)_generations.Length && _inUse[index] && _generations[index] == slot.Generation;
        }

        /// <summary>
        /// Adds free slots, because the game asked the pool to grow.
        /// </summary>
        /// <param name="additionalCapacity">The number of slots to add.
        /// The new capacity must not be more than <see cref="MaxCapacity"/>.</param>
        /// <returns>
        /// Success, or <see cref="KitErrorCode.InvalidArgument"/> when the number is not valid. Then nothing changes.
        /// </returns>
        /// <remarks>
        /// This method allocates new arrays, so call it only when the game asks the pool to grow.
        /// IDs that the allocator gave before stay valid.
        /// </remarks>
        public KitResult Grow(int additionalCapacity)
        {
            if (!CanGrowBy(additionalCapacity))
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            int capacity = _generations.Length;
            int newCapacity = capacity + additionalCapacity;
            var generations = new uint[newCapacity];
            var inUse = new bool[newCapacity];
            var freeSlots = new int[newCapacity];
            Array.Copy(_generations, generations, capacity);
            Array.Copy(_inUse, inUse, capacity);
            Array.Copy(_freeSlots, freeSlots, _freeCount);
            _generations = generations;
            _inUse = inUse;
            _freeSlots = freeSlots;
            AddFreeSlots(capacity, newCapacity);
            return KitResult.Success;
        }

        internal bool CanGrowBy(int additionalCapacity) =>
            additionalCapacity >= 1 && additionalCapacity <= MaxCapacity - _generations.Length;

        // Puts the slots from first to end - 1 on the free stack, so that the lowest index comes out first.
        private void AddFreeSlots(int first, int end)
        {
            for (int index = end - 1; index >= first; index--)
            {
                _generations[index] = FirstGeneration;
                _freeSlots[_freeCount] = index;
                _freeCount++;
            }
        }
    }
}
