#nullable enable

using System.Collections.Generic;

namespace NetRumble.Core.Collections
{
    /// <summary>
    /// Reusable lists for work that can nest, such as a blast that sets off another blast.
    /// </summary>
    /// <remarks>
    /// A list is rented for one call and returned when the call ends. <see cref="Reserve"/>
    /// makes one list at setup, large enough for the biggest single use. The outermost call
    /// returns its list after every nested call, so that list is always the next one rented,
    /// and work that does not nest allocates nothing. Each deeper level of nesting makes one
    /// more list the first time a match reaches it. That list starts small, grows only as far
    /// as its uses need, and stays in the pool.
    /// </remarks>
    internal sealed class ListPool<T>
    {
        private readonly Stack<List<T>> _free = new Stack<List<T>>();

        /// <summary>Makes one list ready, with room for <paramref name="listCapacity"/> items.</summary>
        internal void Reserve(int listCapacity) => Return(new List<T>(listCapacity));

        internal List<T> Rent() => _free.Count > 0 ? _free.Pop() : new List<T>();

        internal void Return(List<T> list)
        {
            list.Clear();
            _free.Push(list);
        }
    }
}
