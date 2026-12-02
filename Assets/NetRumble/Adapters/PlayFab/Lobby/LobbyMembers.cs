using NetRumble.Adapters.PlayFab.Runtime;
using PF = global::PlayFab;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    // The PlayFab adapter's copy of the members of one lobby, of their properties and of their connections
    // to the lobby's updates. It keeps each member's entity ID as a value of fixed size,
    // and the SDK's entity key, which the SDK needs to read the member's properties again.
    // Members keep the order in which they joined. Use it on the main thread only.
    internal sealed class LobbyMembers
    {
        private readonly EntityId[] _ids;
        private readonly PF.PFEntityKey[] _keys;
        private readonly LobbyPropertyCache[] _properties;
        private readonly bool[] _connected;
        private int _count;

        // capacity: LobbySettings.MaxMembers. propertyCapacity: the largest number of member properties
        // that PlayFab keeps. It allocates here, at start-up, so that it makes no garbage later.
        internal LobbyMembers(int capacity, int propertyCapacity)
        {
            _ids = new EntityId[capacity];
            _keys = new PF.PFEntityKey[capacity];
            _connected = new bool[capacity];
            _properties = new LobbyPropertyCache[capacity];
            for (int index = 0; index < capacity; index++)
            {
                _properties[index] = new LobbyPropertyCache(propertyCapacity);
            }
        }

        internal int Count
        {
            [HotPath]
            get => _count;
        }

        internal int Capacity
        {
            [HotPath]
            get => _ids.Length;
        }

        [HotPath]
        internal void Clear()
        {
            for (int index = 0; index < _count; index++)
            {
                _ids[index] = default;
                _keys[index] = default;
                _connected[index] = false;
                _properties[index].Clear();
            }

            _count = 0;
        }

        [HotPath]
        internal int IndexOf(in EntityId member)
        {
            for (int index = 0; index < _count; index++)
            {
                if (_ids[index] == member)
                {
                    return index;
                }
            }

            return -1;
        }

        // Adds a member, or finds a member that the list has. -1 when the list is full.
        [HotPath]
        internal int Add(in EntityId member, PF.PFEntityKey key)
        {
            int index = IndexOf(member);
            if (index >= 0)
            {
                _keys[index] = key;
                return index;
            }

            if (_count == _ids.Length)
            {
                return -1;
            }

            index = _count;
            _ids[index] = member;
            _keys[index] = key;
            _connected[index] = false;
            _properties[index].Clear();
            _count++;
            return index;
        }

        // Removes a member and keeps the order of the others.
        // Its property cache moves to the end, so the list reuses it.
        [HotPath]
        internal bool Remove(in EntityId member)
        {
            int removed = IndexOf(member);
            if (removed < 0)
            {
                return false;
            }

            LobbyPropertyCache properties = _properties[removed];
            properties.Clear();
            for (int index = removed; index < _count - 1; index++)
            {
                _ids[index] = _ids[index + 1];
                _keys[index] = _keys[index + 1];
                _connected[index] = _connected[index + 1];
                _properties[index] = _properties[index + 1];
            }

            _count--;
            _ids[_count] = default;
            _keys[_count] = default;
            _connected[_count] = false;
            _properties[_count] = properties;
            return true;
        }

        [HotPath]
        internal EntityId IdAt(int index) => _ids[index];

        [HotPath]
        internal PF.PFEntityKey KeyAt(int index) => _keys[index];

        [HotPath]
        internal LobbyPropertyCache PropertiesAt(int index) => _properties[index];

        // True while the member's connection to the lobby's updates is up, as PlayFab last reported it.
        [HotPath]
        internal bool IsConnectedAt(int index) => _connected[index];

        [HotPath]
        internal void SetConnectedAt(int index, bool isConnected) => _connected[index] = isConnected;
    }
}
