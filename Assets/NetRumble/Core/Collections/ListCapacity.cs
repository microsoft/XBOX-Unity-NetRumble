#nullable enable

using System.Collections.Generic;

namespace NetRumble.Core.Collections
{
    /// <summary>Sizes a list once, ahead of play, so that later adds allocate nothing.</summary>
    internal static class ListCapacity
    {
        /// <summary>
        /// Grows the storage of <paramref name="list"/> to hold at least
        /// <paramref name="capacity"/> items. A list that is already as large keeps its storage.
        /// </summary>
        internal static void Reserve<T>(List<T> list, int capacity)
        {
            if (list.Capacity < capacity)
            {
                list.Capacity = capacity;
            }
        }
    }
}
