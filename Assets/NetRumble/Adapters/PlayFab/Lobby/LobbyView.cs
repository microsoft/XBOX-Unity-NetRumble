using System;
using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.Multiplayer;
using NetRumble.Adapters.PlayFab.Runtime;
using PF = global::PlayFab;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    // The PlayFab adapter's copy of one lobby: its information, its properties and its members.
    // The PlayFab adapter reads the lobby from the SDK when a create or a join succeeds,
    // and again for each change that the SDK reports. So a query reads only this copy, never the SDK,
    // and allocates nothing. IDs are values of fixed size. Use it on the main thread only.
    internal sealed class LobbyView
    {
        private readonly string _joinCodeKey;
        private readonly LobbyPropertyCache _searchProperties;
        private readonly LobbyPropertyCache _lobbyProperties;
        private readonly LobbyMembers _members;
        private LobbyId _id;
        private EntityId _owner;
        private string _connectionString;
        private int _maxMembers;
        private LobbyAccess _access;
        private bool _locked;
        private bool _keepsOwner;

        // maxMembers: LobbySettings.MaxMembers. It allocates here, at start-up, so that it makes no garbage later.
        internal LobbyView(int maxMembers, string joinCodeKey)
        {
            _joinCodeKey = joinCodeKey;
            _searchProperties = new LobbyPropertyCache(LobbySearchKeys.MaxSearchProperties);
            _lobbyProperties = new LobbyPropertyCache((int)PFMultiplayer.PlayFabMultiplayer.LobbyMaxLobbyPropertyCount);
            _members = new LobbyMembers(maxMembers, (int)PFMultiplayer.PlayFabMultiplayer.LobbyMaxMemberPropertyCount);
        }

        internal EntityId Owner
        {
            [HotPath]
            get => _owner;
        }

        internal int MemberCount
        {
            [HotPath]
            get => _members.Count;
        }

        internal int MaxMembers
        {
            [HotPath]
            get => _maxMembers;
        }

        // True when the lobby always has an owner while members stay: automatic owner migration,
        // or a server as owner (the GDK 260404 header PFLobby.h, lines 427-455). The PlayFab adapter cannot make a
        // player the owner, so with manual migration or none, the lobby has no owner after its owner leaves.
        internal bool KeepsOwner
        {
            [HotPath]
            get => _keepsOwner;
        }

        internal LobbyPropertyCache SearchProperties
        {
            [HotPath]
            get => _searchProperties;
        }

        internal LobbyPropertyCache LobbyProperties
        {
            [HotPath]
            get => _lobbyProperties;
        }

        [HotPath]
        internal void Clear()
        {
            _id = default;
            _owner = default;
            _connectionString = null;
            _maxMembers = 0;
            _access = LobbyAccess.Public;
            _locked = false;
            _keepsOwner = false;
            _searchProperties.Clear();
            _lobbyProperties.Clear();
            _members.Clear();
        }

        // Reads all of the lobby, when its create or its join has succeeded.
        // PoolFull when the lobby allows more members than the PlayFab adapter tracks.
        [HotPath]
        internal KitResult LoadAll(PFMultiplayer.Lobby lobby)
        {
            KitResult read = LobbyCalls.ReadLobby(lobby, out SdkLobbyFacts facts);
            if (read.Failed)
            {
                return read;
            }

            if (facts.MaxMembers > _members.Capacity)
            {
                return KitResult.Failure(KitErrorCode.PoolFull);
            }

            read = LobbyId.FromText(facts.LobbyId, out _id);
            if (read.Failed)
            {
                return read;
            }

            _connectionString = facts.ConnectionString;
            _owner = ToEntityId(facts.OwnerId);
            _keepsOwner = facts.OwnerMigration == PFMultiplayer.LobbyOwnerMigrationPolicy.Automatic
                || facts.OwnerMigration == PFMultiplayer.LobbyOwnerMigrationPolicy.Server;
            ApplySettings(facts.MaxMembers, facts.Access, facts.MembershipLock);
            KitResult loaded = LoadSearchProperties(lobby);
            if (loaded.Succeeded)
            {
                loaded = LoadLobbyProperties(lobby);
            }

            return loaded.Succeeded ? LoadMembers(lobby) : loaded;
        }

        // Applies one "updated" state change of the SDK. It reads again only the parts that changed.
        // ownerChanged: the owner is new. The members' own changes are not here:
        // PlayerLobbies reads them with ReloadMember, because each one raises its own event.
        [HotPath]
        internal KitResult ApplyUpdate(
            PFMultiplayer.Lobby lobby,
            in SdkLobbyUpdate update,
            out LobbyChanges changes,
            out bool ownerChanged)
        {
            changes = LobbyChanges.None;
            ownerChanged = false;
            KitResult outcome = KitResult.Success;
            if (update.OwnerUpdated)
            {
                outcome = LobbyCalls.ReadOwner(lobby, out string ownerId);
                EntityId owner = ToEntityId(ownerId);
                ownerChanged = owner != _owner;
                _owner = owner;
            }

            if (update.MaxMembersUpdated || update.AccessPolicyUpdated || update.MembershipLockUpdated)
            {
                LobbyAccess access = _access;
                bool locked = _locked;
                int maxMembers = _maxMembers;
                KitResult read = LobbyCalls.ReadSettings(
                    lobby,
                    out uint maxRead,
                    out PFMultiplayer.LobbyAccessPolicy accessRead,
                    out PFMultiplayer.LobbyMembershipLock lockRead);
                outcome = read.Failed ? read : outcome;
                ApplySettings(maxRead, accessRead, lockRead);
                changes |= maxMembers != _maxMembers ? LobbyChanges.MaxMembers : LobbyChanges.None;
                changes |= access != _access ? LobbyChanges.Access : LobbyChanges.None;
                changes |= locked != _locked ? LobbyChanges.MembershipLock : LobbyChanges.None;
            }

            if (HasItems(update.SearchPropertyKeys))
            {
                KitResult loaded = LoadSearchProperties(lobby);
                outcome = loaded.Failed ? loaded : outcome;
                changes |= LobbyChanges.SearchProperties;
            }

            if (HasItems(update.LobbyPropertyKeys))
            {
                KitResult loaded = LoadLobbyProperties(lobby);
                outcome = loaded.Failed ? loaded : outcome;
                changes |= LobbyChanges.LobbyProperties;
            }

            return outcome;
        }

        // Adds a member that joined. isNew: the PlayFab adapter did not track the member before.
        // -1 when the member has no valid entity ID, or the PlayFab adapter tracks MaxMembers members already.
        [HotPath]
        internal int AddMember(PFMultiplayer.Lobby lobby, PF.PFEntityKey key, out EntityId member, out bool isNew)
        {
            isNew = false;
            member = ToEntityId(key.Id);
            if (member.IsEmpty)
            {
                return -1;
            }

            isNew = _members.IndexOf(in member) < 0;
            int index = _members.Add(in member, key);
            if (index >= 0)
            {
                ReloadMemberAt(lobby, index);
            }
            else
            {
                isNew = false;
            }

            return index;
        }

        [HotPath]
        internal bool RemoveMember(PF.PFEntityKey key, out EntityId member)
        {
            member = ToEntityId(key.Id);
            return !member.IsEmpty && _members.Remove(in member);
        }

        // Reads the properties and the connection of a member again. False when the PlayFab adapter does not track the
        // member.
        [HotPath]
        internal bool ReloadMember(PFMultiplayer.Lobby lobby, PF.PFEntityKey key, out EntityId member)
        {
            member = ToEntityId(key.Id);
            int index = member.IsEmpty ? -1 : _members.IndexOf(in member);
            if (index < 0)
            {
                return false;
            }

            ReloadMemberAt(lobby, index);
            return true;
        }

        [HotPath]
        internal LobbyInfo ToInfo(in EntityId localMember) =>
            new LobbyInfo(
                in _id,
                _searchProperties.ReadJoinCode(_joinCodeKey),
                in _owner,
                _members.Count,
                _maxMembers,
                _access,
                _locked,
                !_owner.IsEmpty && _owner == localMember);

        [HotPath]
        internal KitResult GetMember(int index, out EntityId member)
        {
            if (index < 0 || index >= _members.Count)
            {
                member = default;
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            member = _members.IdAt(index);
            return KitResult.Success;
        }

        // isConnected: the member's connection to the lobby's updates, as PlayFab last reported it.
        [HotPath]
        internal KitResult GetMemberConnection(int index, out bool isConnected)
        {
            if (index < 0 || index >= _members.Count)
            {
                isConnected = false;
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            isConnected = _members.IsConnectedAt(index);
            return KitResult.Success;
        }

        // Gives the SDK's entity key of a member, for an SDK call that needs it.
        // False when the PlayFab adapter does not track the member.
        [HotPath]
        internal bool TryGetMemberKey(in EntityId member, out PF.PFEntityKey key)
        {
            int index = _members.IndexOf(in member);
            key = index < 0 ? default : _members.KeyAt(index);
            return index >= 0;
        }

        [HotPath]
        internal KitResult CopyMemberProperty(
            in EntityId member,
            string key,
            Span<char> destination,
            out int charsWritten)
        {
            charsWritten = 0;
            int index = _members.IndexOf(in member);
            return index < 0
                ? KitResult.Failure(KitErrorCode.NotFound)
                : _members.PropertiesAt(index).CopyValue(key, destination, out charsWritten);
        }

        [HotPath]
        internal KitResult CopyConnectionString(Span<char> destination, out int charsWritten)
        {
            charsWritten = 0;
            return string.IsNullOrEmpty(_connectionString)
                ? KitResult.Failure(KitErrorCode.NotFound)
                : PlayerText.CopyTo(_connectionString, destination, out charsWritten);
        }

        [HotPath]
        private static bool HasItems(IList<string> list) => list != null && list.Count > 0;

        [HotPath]
        private static EntityId ToEntityId(string id) => EntityId.FromText(id, out EntityId entityId).Succeeded
            ? entityId
            : default;

        [HotPath]
        private static LobbyAccess ToAccess(PFMultiplayer.LobbyAccessPolicy access)
        {
            switch (access)
            {
                case PFMultiplayer.LobbyAccessPolicy.Friends:
                    return LobbyAccess.Friends;
                case PFMultiplayer.LobbyAccessPolicy.Private:
                    return LobbyAccess.Private;
                default:
                    return LobbyAccess.Public;
            }
        }

        [HotPath]
        private void ApplySettings(
            uint maxMembers,
            PFMultiplayer.LobbyAccessPolicy access,
            PFMultiplayer.LobbyMembershipLock membershipLock)
        {
            _maxMembers = (int)Math.Min(maxMembers, int.MaxValue);
            _access = ToAccess(access);
            _locked = membershipLock == PFMultiplayer.LobbyMembershipLock.Locked;
        }

        [HotPath]
        private KitResult LoadSearchProperties(PFMultiplayer.Lobby lobby)
        {
            KitResult read = LobbyCalls.ReadSearchProperties(lobby, out IDictionary<string, string> properties);
            if (read.Succeeded)
            {
                _searchProperties.Load(properties);
            }

            return read;
        }

        [HotPath]
        private KitResult LoadLobbyProperties(PFMultiplayer.Lobby lobby)
        {
            KitResult read = LobbyCalls.ReadLobbyProperties(lobby, out IDictionary<string, string> properties);
            if (read.Succeeded)
            {
                _lobbyProperties.Load(properties);
            }

            return read;
        }

        // Reads the members again: when a create or a join has succeeded, the SDK has every member that joined before.
        [HotPath]
        private KitResult LoadMembers(PFMultiplayer.Lobby lobby)
        {
            _members.Clear();
            KitResult read = LobbyCalls.ReadMembers(lobby, out IList<PF.PFEntityKey> members);
            if (read.Failed || members == null)
            {
                return read;
            }

            for (int index = 0; index < members.Count; index++)
            {
                AddMember(lobby, members[index], out _, out _);
            }

            return KitResult.Success;
        }

        [HotPath]
        private void ReloadMemberAt(PFMultiplayer.Lobby lobby, int index)
        {
            LobbyPropertyCache properties = _members.PropertiesAt(index);
            KitResult read =
                LobbyCalls.ReadMemberProperties(lobby, _members.KeyAt(index), out IDictionary<string, string> loaded);
            if (read.Succeeded)
            {
                properties.Load(loaded);
            }
            else
            {
                properties.Clear();
            }

            KitResult connection = LobbyCalls.ReadMemberConnection(lobby, _members.KeyAt(index), out bool isConnected);
            _members.SetConnectedAt(index, connection.Succeeded && isConnected);
        }
    }
}
