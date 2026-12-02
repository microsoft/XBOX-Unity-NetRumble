using System;
using NetRumble.Adapters.PlayFab.Runtime;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    /// <summary>
    /// A list of lobby properties that the game fills: each one is a key and a value.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The game makes the list once, at start-up, and fills it again for each request. Filling the list allocates
    /// nothing. The PlayFab adapter copies the list when a request starts, so the game can clear and reuse it at once.
    /// The list keeps the game's strings. The PlayFab adapter gives them to PlayFab unchanged.
    /// </para>
    /// <para>
    /// Search properties need the keys of PlayFab's search index: <c>string_keyN</c> or <c>number_keyN</c>.
    /// In a search, each key and each value must be a token: 1 to <see cref="PlayerLobbies.MaxFilterValueLength"/>
    /// letters, digits, and the characters <c>. _ + -</c>, so that the PlayFab adapter can put them in the search
    /// filter without escaping. In an update, the value null deletes the property. Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class LobbyPropertySet
    {
        /// <summary>
        /// The largest capacity: the largest number of properties of
        /// one kind that PlayFab keeps for a lobby or for a member.
        /// </summary>
        public const int MaxCapacity = (int)PFMultiplayer.PlayFabMultiplayer.LobbyMaxLobbyPropertyCount;

        private readonly string[] _keys;
        private readonly string[] _values;
        private int _count;

        /// <summary>
        /// Makes an empty list with the capacity <see cref="MaxCapacity"/>.
        /// </summary>
        public LobbyPropertySet()
            : this(MaxCapacity)
        {
        }

        /// <summary>
        /// Makes an empty list.
        /// </summary>
        /// <param name="capacity">The largest number of properties, from 1 to <see cref="MaxCapacity"/>.</param>
        /// <remarks>The list allocates its arrays here, at start-up.</remarks>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="capacity"/> is outside the range.</exception>
        public LobbyPropertySet(int capacity)
        {
            if (capacity < 1 || capacity > MaxCapacity)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(capacity),
                    capacity,
                    "The capacity must be from 1 to LobbyPropertySet.MaxCapacity.");
            }

            _keys = new string[capacity];
            _values = new string[capacity];
        }

        /// <summary>
        /// Gets the number of properties in the list.
        /// </summary>
        public int Count
        {
            [HotPath]
            get => _count;
        }

        /// <summary>
        /// Gets the largest number of properties in the list.
        /// </summary>
        public int Capacity
        {
            [HotPath]
            get => _keys.Length;
        }

        /// <summary>
        /// Adds a property, or changes the value of a property that the list has already.
        /// </summary>
        /// <param name="key">The key. It must not be null or empty.</param>
        /// <param name="value">The value. Null deletes the property in an update,
        /// and it is not valid in other requests.</param>
        /// <returns>
        /// Success. <see cref="KitErrorCode.InvalidArgument"/> for a null or empty key.
        /// <see cref="KitErrorCode.PoolFull"/> when the list is full. Then the list does not change.
        /// </returns>
        [HotPath]
        public KitResult Set(string key, string value)
        {
            if (string.IsNullOrEmpty(key))
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            int index = IndexOf(key);
            if (index >= 0)
            {
                _values[index] = value;
                return KitResult.Success;
            }

            if (_count == _keys.Length)
            {
                return KitResult.Failure(KitErrorCode.PoolFull);
            }

            _keys[_count] = key;
            _values[_count] = value;
            _count++;
            return KitResult.Success;
        }

        /// <summary>
        /// Removes every property from the list.
        /// </summary>
        [HotPath]
        public void Clear()
        {
            for (int index = 0; index < _count; index++)
            {
                _keys[index] = null;
                _values[index] = null;
            }

            _count = 0;
        }

        /// <summary>
        /// Tells whether the list has a property with a key.
        /// </summary>
        /// <param name="key">The key.</param>
        /// <returns>True when the list has the key.</returns>
        [HotPath]
        public bool Contains(string key) => key != null && IndexOf(key) >= 0;

        [HotPath]
        internal string KeyAt(int index) => _keys[index];

        [HotPath]
        internal string ValueAt(int index) => _values[index];

        [HotPath]
        private int IndexOf(string key)
        {
            for (int index = 0; index < _count; index++)
            {
                if (string.Equals(_keys[index], key))
                {
                    return index;
                }
            }

            return -1;
        }
    }
}
