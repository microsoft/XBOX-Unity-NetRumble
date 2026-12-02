// Keeps players' texts from the PlayFab adapter's pump until an update reads them, with no garbage.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// A queue of a fixed size of texts, each with its sender's entity. The PlayFab adapter's pump copies each text
    /// into a slot, so a text makes no garbage. The update makes the strings of the text and of the player's key.
    /// </summary>
    /// <remarks>
    /// A text beyond the capacity drops the oldest text. Call <see cref="NextSlot"/>, write the text, then call
    /// <see cref="Add"/>. Use it on the main thread only.
    /// </remarks>
    internal sealed class PlayerTextQueue
    {
        private readonly EntityId[] _senders;
        private readonly char[][] _texts;
        private readonly int[] _lengths;
        private int _first;
        private int _count;

        /// <param name="capacity">The most texts that the queue keeps.</param>
        /// <param name="maxLength">The longest text, in characters.</param>
        public PlayerTextQueue(int capacity, int maxLength)
        {
            _senders = new EntityId[capacity];
            _texts = new char[capacity][];
            _lengths = new int[capacity];

            for (var index = 0; index < capacity; index++)
            {
                _texts[index] = new char[maxLength];
            }
        }

        internal int Count => _count;

        internal bool IsFull => _count == _texts.Length;

        internal EntityId OldestSender => _senders[_first];

        internal ReadOnlySpan<char> OldestText => new ReadOnlySpan<char>(_texts[_first], 0, _lengths[_first]);

        /// <summary>
        /// The slot of the next text. When the queue is full, it drops the oldest text first, so a copy that fails
        /// harms no text that the queue keeps.
        /// </summary>
        [HotPath]
        internal Span<char> NextSlot()
        {
            if (_count == _texts.Length)
            {
                RemoveOldest();
            }

            return _texts[(_first + _count) % _texts.Length];
        }

        /// <summary>Keeps the text that the caller wrote in <see cref="NextSlot"/>.</summary>
        [HotPath]
        internal void Add(in EntityId sender, int length)
        {
            var slot = (_first + _count) % _texts.Length;
            _senders[slot] = sender;
            _lengths[slot] = length;
            _count++;
        }

        [HotPath]
        internal void RemoveOldest()
        {
            _senders[_first] = default;
            _lengths[_first] = 0;
            _first = (_first + 1) % _texts.Length;
            _count--;
        }

        internal void Clear()
        {
            Array.Clear(_senders, 0, _senders.Length);
            _first = 0;
            _count = 0;
        }
    }
}
