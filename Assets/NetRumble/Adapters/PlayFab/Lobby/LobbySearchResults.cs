using System;
using NetRumble.Adapters.PlayFab.Runtime;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    // The lobbies that the last search found: the PlayFab adapter's copy, with IDs of fixed size.
    // It keeps the connection string of each lobby that the SDK made, so a join of a result needs no new string.
    // Use it on the main thread only.
    internal sealed class LobbySearchResults
    {
        private readonly string _joinCodeKey;
        private readonly LobbyId[] _ids;
        private readonly string[] _connectionStrings;
        private readonly EntityId[] _owners;
        private readonly int[] _memberCounts;
        private readonly int[] _maxMembers;
        private readonly bool[] _locked;
        private readonly LobbyPropertyCache[] _properties;
        private int _count;

        // capacity: LobbySettings.MaxSearchResults. It allocates here, at start-up, so that it makes no garbage later.
        internal LobbySearchResults(int capacity, string joinCodeKey)
        {
            _joinCodeKey = joinCodeKey;
            _ids = new LobbyId[capacity];
            _connectionStrings = new string[capacity];
            _owners = new EntityId[capacity];
            _memberCounts = new int[capacity];
            _maxMembers = new int[capacity];
            _locked = new bool[capacity];
            _properties = new LobbyPropertyCache[capacity];
            for (int index = 0; index < capacity; index++)
            {
                _properties[index] = new LobbyPropertyCache(LobbySearchKeys.MaxSearchProperties);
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
                _connectionStrings[index] = null;
                _owners[index] = default;
                _properties[index].Clear();
            }

            _count = 0;
        }

        // Keeps one search result. False when the list is full,
        // or when the result has no valid lobby ID or connection string.
        [HotPath]
        internal bool Add(in SdkSearchResult result)
        {
            if (_count == _ids.Length || string.IsNullOrEmpty(result.ConnectionString))
            {
                return false;
            }

            if (LobbyId.FromText(result.LobbyId, out LobbyId id).Failed)
            {
                return false;
            }

            int index = _count;
            _ids[index] = id;
            _connectionStrings[index] = result.ConnectionString;
            _owners[index] = EntityId.FromText(result.OwnerId, out EntityId owner).Succeeded ? owner : default;
            _memberCounts[index] = ToCount(result.MemberCount);
            _maxMembers[index] = ToCount(result.MaxMembers);
            _locked[index] = result.MembershipLock == PFMultiplayer.LobbyMembershipLock.Locked;
            _properties[index].Load(result.SearchProperties);
            _count++;
            return true;
        }

        [HotPath]
        internal LobbySearchSummary SummaryAt(int index) =>
            new LobbySearchSummary(
                in _ids[index],
                _properties[index].ReadJoinCode(_joinCodeKey),
                in _owners[index],
                _memberCounts[index],
                _maxMembers[index],
                _locked[index]);

        [HotPath]
        internal string ConnectionStringAt(int index) => _connectionStrings[index];

        [HotPath]
        internal LobbyPropertyCache PropertiesAt(int index) => _properties[index];

        [HotPath]
        private static int ToCount(uint value) => (int)Math.Min(value, int.MaxValue);
    }
}
