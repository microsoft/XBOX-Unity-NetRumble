#nullable enable

using System.Collections.Generic;

namespace NetRumble.Core.Collections
{
    /// <summary>Makes the value collection of a dictionary once, ahead of play.</summary>
    internal static class DictionaryValues
    {
        /// <summary>
        /// Reads <see cref="Dictionary{TKey, TValue}.Values"/> of <paramref name="dictionary"/>
        /// once. The first read makes the collection object and each later read returns the
        /// same object, so a step that reads <c>Values</c> after this allocates nothing.
        /// </summary>
        internal static void Prepare<TKey, TValue>(Dictionary<TKey, TValue> dictionary)
            where TKey : notnull
            => _ = dictionary.Values;
    }
}
