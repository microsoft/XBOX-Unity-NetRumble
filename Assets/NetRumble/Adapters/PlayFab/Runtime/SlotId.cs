using System;

namespace NetRumble.Adapters.PlayFab.Runtime
{
    /// <summary>
    /// Identifies one use of one slot of a <see cref="SlotAllocator"/>.
    /// </summary>
    /// <remarks>
    /// The allocator raises the generation of a slot each time it frees the slot.
    /// So an old ID never matches a later use of the same slot.
    /// The default value matches no slot.
    /// </remarks>
    public readonly struct SlotId : IEquatable<SlotId>
    {
        internal SlotId(int index, uint generation)
        {
            Index = index;
            Generation = generation;
        }

        /// <summary>
        /// Gets the index of the slot, from 0 to the capacity minus 1.
        /// </summary>
        /// <remarks>
        /// Use it to index arrays that hold data for each slot.
        /// </remarks>
        public int Index
        {
            [HotPath]
            get;
        }

        /// <summary>
        /// Gets the generation of this use of the slot. It is 0 only for the default value.
        /// </summary>
        public uint Generation
        {
            [HotPath]
            get;
        }

        /// <summary>
        /// Tells whether two IDs are equal.
        /// </summary>
        /// <param name="left">The first ID.</param>
        /// <param name="right">The second ID.</param>
        /// <returns>True when the index and the generation are equal.</returns>
        [HotPath]
        public static bool operator ==(SlotId left, SlotId right) => left.Equals(right);

        /// <summary>
        /// Tells whether two IDs differ.
        /// </summary>
        /// <param name="left">The first ID.</param>
        /// <param name="right">The second ID.</param>
        /// <returns>True when the index or the generation differ.</returns>
        [HotPath]
        public static bool operator !=(SlotId left, SlotId right) => !left.Equals(right);

        /// <summary>
        /// Tells whether this ID equals another ID.
        /// </summary>
        /// <param name="other">The other ID.</param>
        /// <returns>True when the index and the generation are equal.</returns>
        [HotPath]
        public bool Equals(SlotId other) => Index == other.Index && Generation == other.Generation;

        /// <summary>
        /// Tells whether this ID equals an object.
        /// </summary>
        /// <param name="obj">The object.</param>
        /// <returns>True when the object is an equal ID.</returns>
        [HotPath]
        public override bool Equals(object obj) => obj is SlotId other && Equals(other);

        /// <summary>
        /// Gets a hash code for the ID.
        /// </summary>
        /// <returns>The hash code.</returns>
        [HotPath]
        public override int GetHashCode() => unchecked((Index * 397) ^ (int)Generation);
    }
}
