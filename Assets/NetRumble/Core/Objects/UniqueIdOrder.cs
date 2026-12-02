#nullable enable

using System.Collections.Generic;

namespace NetRumble.Core.Objects
{
    /// <summary>
    /// Orders bodies by <see cref="GameObject.UniqueId"/>, so every peer resolves a step's
    /// deaths, splits and blasts in the same order.
    /// </summary>
    /// <remarks>
    /// Sort with a <see cref="System.Comparison{T}"/> made once from <see cref="Compare"/>, as
    /// <see cref="World"/> and <see cref="MatchDirector"/> do. In Unity's class library, a
    /// <c>List.Sort</c> through an <see cref="IComparer{T}"/> allocates a new delegate each time
    /// it sorts two or more items. A sort through a <c>Comparison</c> allocates nothing.
    /// </remarks>
    internal sealed class UniqueIdOrder : IComparer<GameObject>
    {
        internal static readonly UniqueIdOrder Instance = new UniqueIdOrder();

        private UniqueIdOrder()
        {
        }

        public int Compare(GameObject? x, GameObject? y)
        {
            if (ReferenceEquals(x, y))
            {
                return 0;
            }

            if (x is null)
            {
                return -1;
            }

            if (y is null)
            {
                return 1;
            }

            return x.UniqueId.CompareTo(y.UniqueId);
        }
    }
}
