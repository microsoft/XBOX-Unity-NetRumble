using System;
using System.Collections;
using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    // A property map of fixed size that the PlayFab adapter gives to the lobby calls of the SDK, which take
    // IDictionary<string, string>. A Dictionary can grow, and a grow allocates. The allocation gate cannot prove that
    // a Dictionary never grows, so the PlayFab adapter fills this map instead, which never grows. The SDK reads a map
    // only through Count, Keys and Values: it copies the keys and the values into native memory before its call returns
    // (the SDK's InteropWrapper/PlayFabMultiplayer/PFLobbyCreateConfiguration.cs, lines 91-97,
    // PFLobbyJoinConfiguration.cs, lines 61-63, PFLobbyDataUpdate.cs, lines 91-97, and PFLobbyMemberDataUpdate.cs,
    // lines 62-64). For the SDK the map is read only, as ReadOnlyDictionary is: its members that change the map throw
    // NotSupportedException. Its enumerators are made once and reused, so one enumeration of each kind runs at a time.
    // Use it on the main thread only. The members that the SDK calls have [HotPath], so the gate scans them: they must
    // not throw or allocate.
    internal sealed class SdkPropertyMap : IDictionary<string, string>
    {
        private const string ReadOnlyMessage = "The PlayFab adapter fills this map itself. It is read only for the "
            + "SDK.";

        private readonly string[] _keys;
        private readonly string[] _values;
        private readonly ColumnView _keyView;
        private readonly ColumnView _valueView;
        private readonly PairEnumerator _pairs;
        private int _count;

        // capacity: from 1 up. The map allocates its arrays here, at start-up, so that it makes no garbage later.
        internal SdkPropertyMap(int capacity)
        {
            _keys = new string[capacity];
            _values = new string[capacity];
            _keyView = new ColumnView(this, _keys);
            _valueView = new ColumnView(this, _values);
            _pairs = new PairEnumerator(this);
        }

        public int Count
        {
            [HotPath]
            get => _count;
        }

        public bool IsReadOnly
        {
            [HotPath]
            get => true;
        }

        public ICollection<string> Keys
        {
            [HotPath]
            get => _keyView;
        }

        public ICollection<string> Values
        {
            [HotPath]
            get => _valueView;
        }

        internal int Capacity
        {
            [HotPath]
            get => _keys.Length;
        }

        public string this[string key]
        {
            get
            {
                int index = IndexOf(key);
                if (index < 0)
                {
                    throw new KeyNotFoundException();
                }

                return _values[index];
            }

            set => throw new NotSupportedException(ReadOnlyMessage);
        }

        [HotPath]
        public bool ContainsKey(string key) => IndexOf(key) >= 0;

        [HotPath]
        public bool TryGetValue(string key, out string value)
        {
            int index = IndexOf(key);
            value = index < 0 ? null : _values[index];
            return index >= 0;
        }

        [HotPath]
        public bool Contains(KeyValuePair<string, string> item)
        {
            int index = IndexOf(item.Key);
            return index >= 0 && string.Equals(_values[index], item.Value);
        }

        // Copies nothing when the array has no room, because the gate does
        // not allow an exception here. The SDK gives an array of Count.
        [HotPath]
        public void CopyTo(KeyValuePair<string, string>[] array, int arrayIndex)
        {
            if (!HasRoom(array, arrayIndex, _count))
            {
                return;
            }

            for (int index = 0; index < _count; index++)
            {
                array[arrayIndex + index] = new KeyValuePair<string, string>(_keys[index], _values[index]);
            }
        }

        [HotPath]
        public IEnumerator<KeyValuePair<string, string>> GetEnumerator()
        {
            _pairs.Reset();
            return _pairs;
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public void Add(string key, string value) => throw new NotSupportedException(ReadOnlyMessage);

        public void Add(KeyValuePair<string, string> item) => throw new NotSupportedException(ReadOnlyMessage);

        public bool Remove(string key) => throw new NotSupportedException(ReadOnlyMessage);

        public bool Remove(KeyValuePair<string, string> item) => throw new NotSupportedException(ReadOnlyMessage);

        void ICollection<KeyValuePair<string, string>>.Clear() => throw new NotSupportedException(ReadOnlyMessage);

        // Empties the map before the PlayFab adapter fills it for the next call.
        [HotPath]
        internal void Reset()
        {
            for (int index = 0; index < _count; index++)
            {
                _keys[index] = null;
                _values[index] = null;
            }

            _count = 0;
        }

        // Adds a property, or changes the value of a key that the map has. False when the map is full.
        [HotPath]
        internal bool Put(string key, string value)
        {
            int index = IndexOf(key);
            if (index >= 0)
            {
                _values[index] = value;
                return true;
            }

            if (_count == _keys.Length)
            {
                return false;
            }

            _keys[_count] = key;
            _values[_count] = value;
            _count++;
            return true;
        }

        // Adds each property of the game's list. False when the map has no room for all of them.
        [HotPath]
        internal bool PutAll(LobbyPropertySet properties)
        {
            for (int index = 0; index < properties.Count; index++)
            {
                if (!Put(properties.KeyAt(index), properties.ValueAt(index)))
                {
                    return false;
                }
            }

            return true;
        }

        [HotPath]
        private static bool HasRoom<T>(T[] array, int arrayIndex, int count) =>
            array != null && arrayIndex >= 0 && arrayIndex <= array.Length && array.Length - arrayIndex >= count;

        [HotPath]
        private int IndexOf(string key)
        {
            if (key == null)
            {
                return -1;
            }

            for (int index = 0; index < _count; index++)
            {
                if (string.Equals(_keys[index], key))
                {
                    return index;
                }
            }

            return -1;
        }

        // The keys or the values of the map, as a read-only collection.
        // LINQ's ToArray reads it through Count and CopyTo.
        private sealed class ColumnView : ICollection<string>
        {
            private readonly SdkPropertyMap _map;
            private readonly string[] _column;
            private readonly ColumnEnumerator _enumerator;

            internal ColumnView(SdkPropertyMap map, string[] column)
            {
                _map = map;
                _column = column;
                _enumerator = new ColumnEnumerator(map, column);
            }

            public int Count
            {
                [HotPath]
                get => _map._count;
            }

            public bool IsReadOnly
            {
                [HotPath]
                get => true;
            }

            [HotPath]
            public bool Contains(string item)
            {
                for (int index = 0; index < _map._count; index++)
                {
                    if (string.Equals(_column[index], item))
                    {
                        return true;
                    }
                }

                return false;
            }

            // Copies nothing when the array has no room, because the gate does
            // not allow an exception here. The SDK gives an array of Count.
            [HotPath]
            public void CopyTo(string[] array, int arrayIndex)
            {
                if (!HasRoom(array, arrayIndex, _map._count))
                {
                    return;
                }

                for (int index = 0; index < _map._count; index++)
                {
                    array[arrayIndex + index] = _column[index];
                }
            }

            [HotPath]
            public IEnumerator<string> GetEnumerator()
            {
                _enumerator.Reset();
                return _enumerator;
            }

            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

            public void Add(string item) => throw new NotSupportedException(ReadOnlyMessage);

            public void Clear() => throw new NotSupportedException(ReadOnlyMessage);

            public bool Remove(string item) => throw new NotSupportedException(ReadOnlyMessage);
        }

        private sealed class ColumnEnumerator : IEnumerator<string>
        {
            private readonly SdkPropertyMap _map;
            private readonly string[] _column;
            private int _index;

            internal ColumnEnumerator(SdkPropertyMap map, string[] column)
            {
                _map = map;
                _column = column;
                _index = -1;
            }

            public string Current
            {
                [HotPath]
                get => _index >= 0 && _index < _map._count ? _column[_index] : null;
            }

            object IEnumerator.Current => Current;

            [HotPath]
            public bool MoveNext()
            {
                if (_index < _map._count)
                {
                    _index++;
                }

                return _index < _map._count;
            }

            [HotPath]
            public void Reset() => _index = -1;

            [HotPath]
            public void Dispose()
            {
            }
        }

        private sealed class PairEnumerator : IEnumerator<KeyValuePair<string, string>>
        {
            private readonly SdkPropertyMap _map;
            private int _index;

            internal PairEnumerator(SdkPropertyMap map)
            {
                _map = map;
                _index = -1;
            }

            public KeyValuePair<string, string> Current
            {
                [HotPath]
                get => _index >= 0 && _index < _map._count
                    ? new KeyValuePair<string, string>(_map._keys[_index], _map._values[_index])
                    : default;
            }

            object IEnumerator.Current => Current;

            [HotPath]
            public bool MoveNext()
            {
                if (_index < _map._count)
                {
                    _index++;
                }

                return _index < _map._count;
            }

            [HotPath]
            public void Reset() => _index = -1;

            [HotPath]
            public void Dispose()
            {
            }
        }
    }
}
