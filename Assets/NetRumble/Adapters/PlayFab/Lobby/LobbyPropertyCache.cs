using System;
using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    // The PlayFab adapter's copy of one kind of properties of a lobby or of a member. It keeps the strings that
    // the SDK made when it read the properties, so a query reads them again without a call into the SDK.
    // A query copies a value into a buffer that the game owns. Use it on the main thread only.
    internal sealed class LobbyPropertyCache
    {
        private readonly string[] _keys;
        private readonly string[] _values;
        private int _count;

        // capacity: the largest number of properties of this kind that PlayFab keeps.
        // It allocates here, at start-up, so that it makes no garbage later.
        internal LobbyPropertyCache(int capacity)
        {
            _keys = new string[capacity];
            _values = new string[capacity];
        }

        internal int Count
        {
            [HotPath]
            get => _count;
        }

        [HotPath]
        internal void Clear()
        {
            for (int index = 0; index < _count; index++)
            {
                _keys[index] = null;
                _values[index] = null;
            }

            _count = 0;
        }

        // Keeps the properties that the SDK read. The SDK makes each map with Enumerable.ToDictionary,
        // so it is a Dictionary, and its struct enumerator allocates nothing.
        // False when the map has more properties than the cache, or another type,
        // which an interface enumerator could read only with garbage. Then the cache keeps what fits.
        [HotPath]
        internal bool Load(IDictionary<string, string> properties)
        {
            Clear();
            if (properties == null)
            {
                return true;
            }

            if (!(properties is Dictionary<string, string> dictionary))
            {
                return false;
            }

            foreach (KeyValuePair<string, string> property in dictionary)
            {
                if (_count == _keys.Length)
                {
                    return false;
                }

                if (property.Key == null || property.Value == null)
                {
                    continue;
                }

                _keys[_count] = property.Key;
                _values[_count] = property.Value;
                _count++;
            }

            return true;
        }

        [HotPath]
        internal void CopyFrom(LobbyPropertyCache other)
        {
            Clear();
            int count = Math.Min(other._count, _keys.Length);
            for (int index = 0; index < count; index++)
            {
                _keys[index] = other._keys[index];
                _values[index] = other._values[index];
            }

            _count = count;
        }

        [HotPath]
        internal bool TryGet(string key, out string value)
        {
            value = null;
            if (key == null)
            {
                return false;
            }

            for (int index = 0; index < _count; index++)
            {
                if (string.Equals(_keys[index], key))
                {
                    value = _values[index];
                    return true;
                }
            }

            return false;
        }

        // Copies the value of a key into the game's buffer. NotFound when the cache has no such key.
        [HotPath]
        internal KitResult CopyValue(string key, Span<char> destination, out int charsWritten)
        {
            charsWritten = 0;
            if (!TryGet(key, out string value))
            {
                return KitResult.Failure(KitErrorCode.NotFound);
            }

            return PlayerText.CopyTo(value, destination, out charsWritten);
        }

        // Reads a join code from the value of a key.
        // The default code when the key is missing or its value is not a valid code.
        [HotPath]
        internal JoinCode ReadJoinCode(string key)
        {
            if (!TryGet(key, out string value) || JoinCode.FromText(value, out JoinCode code).Failed)
            {
                return default;
            }

            return code;
        }
    }
}
