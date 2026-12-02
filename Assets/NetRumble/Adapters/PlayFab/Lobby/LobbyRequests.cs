using System;
using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.Runtime;
using Unity.Profiling;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    // Turns the game's options into the request objects of the SDK's lobby API, and checks them first.
    // It makes the SDK's configuration objects and the PlayFab adapter's maps once, and fills them again for each
    // request. It copies the game's strings by reference only. It makes a new string in two cases, both through a
    // method whose name says so (which allows the allocation): the join code of a create or an update
    // (JoinCode.CopyToString), and the filter of a search (LobbySearchFilter.CopyToString). The SDK reads a request
    // before its call returns, so the next request can fill the same objects. Use it on the main thread only.
    internal sealed class LobbyRequests
    {
        // A join code search keeps at most two lobbies: a stale lobby with the same code then does not block the join.
        // Godot NetRumble does the same (scripts/services/party_service.gd at 6db9e8e, line 1653).
        internal const int CodeSearchResults = 2;

        private static readonly ProfilerMarker ConfigureMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "LobbyConfiguration.Set");

        private readonly LobbySettings _settings;
        private readonly GuardedLobbyNameCheck _nameCheck;
        private readonly SdkPropertyMap _searchProperties;
        private readonly SdkPropertyMap _lobbyProperties;
        private readonly SdkPropertyMap _memberProperties;
        private readonly LobbySearchFilter _filter;
        private readonly PFMultiplayer.LobbyCreateConfiguration _create;
        private readonly PFMultiplayer.LobbyJoinConfiguration _join;
        private readonly PFMultiplayer.LobbySearchConfiguration _search;

        // The configuration of the join of a match lobby. The first member of a match makes the lobby with it,
        // so every member gives the same values. The PlayFab adapter sets the access and the owner migration once,
        // here: only the members of the match join the lobby, with the arrangement string,
        // so it is private, and automatic owner migration keeps an owner while members stay.
        private readonly PFMultiplayer.LobbyArrangedJoinConfiguration _arrangedJoin;

        // An update that never carries a membership lock. The SDK's setter of the lock casts
        // the value to a non-nullable enum, so the lock of a LobbyDataUpdate cannot go
        // back to "no change" (APIs/PlayFabMultiplayer/LobbyDataUpdate.cs, lines 113-124).
        private readonly PFMultiplayer.LobbyDataUpdate _update;

        // An update that always carries a membership lock: the PlayFab adapter uses it only when the game changes the
        // lock.
        private readonly PFMultiplayer.LobbyDataUpdate _lockUpdate;

        // nameCheck: the guard of the game's name check, or null when the game gave no check (settings.NameKey
        // is null then). It allocates the SDK's objects here, at start-up, so that each request can reuse them.
        internal LobbyRequests(LobbySettings settings, GuardedLobbyNameCheck nameCheck)
        {
            _settings = settings;
            _nameCheck = nameCheck;
            _searchProperties = new SdkPropertyMap(LobbySearchKeys.MaxSearchProperties);
            _lobbyProperties = new SdkPropertyMap((int)PFMultiplayer.PlayFabMultiplayer.LobbyMaxLobbyPropertyCount);
            _memberProperties = new SdkPropertyMap((int)PFMultiplayer.PlayFabMultiplayer.LobbyMaxMemberPropertyCount);
            _filter = new LobbySearchFilter();
            ConfigureMarker.Begin();
            try
            {
                _create = new PFMultiplayer.LobbyCreateConfiguration();
                _create.SearchProperties = _searchProperties;
                _create.LobbyProperties = _lobbyProperties;
                _join = new PFMultiplayer.LobbyJoinConfiguration();
                _join.MemberProperties = _memberProperties;
                _search = new PFMultiplayer.LobbySearchConfiguration();
                _update = new PFMultiplayer.LobbyDataUpdate();
                _update.SearchProperties = _searchProperties;
                _update.LobbyProperties = _lobbyProperties;
                _lockUpdate = new PFMultiplayer.LobbyDataUpdate();
                _lockUpdate.SearchProperties = _searchProperties;
                _lockUpdate.LobbyProperties = _lobbyProperties;
                _lockUpdate.MembershipLock = PFMultiplayer.LobbyMembershipLock.Unlocked;
                _arrangedJoin = new PFMultiplayer.LobbyArrangedJoinConfiguration();
                _arrangedJoin.AccessPolicy = PFMultiplayer.LobbyAccessPolicy.Private;
                _arrangedJoin.OwnerMigrationPolicy = PFMultiplayer.LobbyOwnerMigrationPolicy.Automatic;
            }
            finally
            {
                ConfigureMarker.End();
            }
        }

        internal PFMultiplayer.LobbyCreateConfiguration CreateConfiguration => _create;

        internal PFMultiplayer.LobbyJoinConfiguration JoinConfiguration => _join;

        internal PFMultiplayer.LobbyArrangedJoinConfiguration ArrangedJoinConfiguration => _arrangedJoin;

        internal PFMultiplayer.LobbySearchConfiguration SearchConfiguration => _search;

        internal IDictionary<string, string> MemberProperties => _memberProperties;

        // Checks the options of a create and fills the create and join configurations.
        [HotPath]
        internal KitResult PrepareCreate(LobbyCreateOptions options)
        {
            if (options == null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            KitResult valid = CheckCreate(options);
            if (valid.Failed)
            {
                return valid;
            }

            ResetMaps();
            if (!_searchProperties.PutAll(options.SearchProperties)
                || !_lobbyProperties.PutAll(options.LobbyProperties)
                || !_memberProperties.PutAll(options.MemberProperties)
                || !PutName(options.Name)
                || !PutJoinCode(options.JoinCode))
            {
                ResetMaps();
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            ConfigureMarker.Begin();
            try
            {
                _create.MaxMemberCount = (uint)options.MaxMembers;
                _create.AccessPolicy = ToSdk(options.Access);
                _create.OwnerMigrationPolicy = ToSdk(options.OwnerMigration);
            }
            finally
            {
                ConfigureMarker.End();
            }

            return KitResult.Success;
        }

        // Checks the options of an owner update and fills one of the two lobby updates.
        // lobby: the PlayFab adapter's copy of the lobby now.
        [HotPath]
        internal KitResult PrepareUpdate(
            LobbyUpdateOptions options,
            LobbyView lobby,
            out PFMultiplayer.LobbyDataUpdate update)
        {
            update = null;
            if (options == null || options.IsEmpty())
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            KitResult valid = CheckUpdate(options, lobby);
            if (valid.Failed)
            {
                return valid;
            }

            ResetMaps();
            bool filled =
                _searchProperties.PutAll(options.SearchProperties) && _lobbyProperties.PutAll(options.LobbyProperties);
            if (filled && options.ChangesName)
            {
                filled = _searchProperties.Put(_settings.NameKey, options.Name);
            }

            if (filled && options.ChangesJoinCode)
            {
                filled = options.JoinCode.IsEmpty
                    ? _searchProperties.Put(_settings.JoinCodeKey, null)
                    : PutJoinCode(options.JoinCode);
            }

            if (!filled)
            {
                ResetMaps();
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            update = options.ChangesLock ? _lockUpdate : _update;
            ConfigureMarker.Begin();
            try
            {
                update.MaxMemberCount = options.ChangesMaxMembers ? (uint?)options.MaxMembers : null;
                update.AccessPolicy = options.ChangesAccess
                    ? ToSdk(options.Access)
                    : (PFMultiplayer.LobbyAccessPolicy?)null;
                if (options.ChangesLock)
                {
                    update.MembershipLock = options.Locked
                        ? PFMultiplayer.LobbyMembershipLock.Locked
                        : PFMultiplayer.LobbyMembershipLock.Unlocked;
                }
            }
            finally
            {
                ConfigureMarker.End();
            }

            return KitResult.Success;
        }

        // Checks the member properties of a member update and fills the member map. A null value deletes a property.
        [HotPath]
        internal KitResult PrepareMemberUpdate(LobbyPropertySet properties)
        {
            if (properties == null || properties.Count == 0)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            ResetMaps();
            if (!_memberProperties.PutAll(properties))
            {
                ResetMaps();
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            return KitResult.Success;
        }

        // Checks the size of a match lobby and fills the configuration of its join.
        // maxMembers counts every member of the lobby.
        [HotPath]
        internal KitResult PrepareArrangedJoin(int maxMembers)
        {
            if (maxMembers < LobbySettings.MinMembersLimit || maxMembers > _settings.MaxMembers)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            ConfigureMarker.Begin();
            try
            {
                _arrangedJoin.MaxMemberCount = (uint)maxMembers;
            }
            finally
            {
                ConfigureMarker.End();
            }

            return KitResult.Success;
        }

        // Fills the search configuration: an exact match on each required property.
        // No property finds every lobby that the player may see.
        [HotPath]
        internal KitResult PrepareSearch(LobbyPropertySet required)
        {
            _filter.Clear();
            KitResult added = AddRequired(required);
            return added.Failed ? added : ConfigureSearch(_settings.MaxSearchResults);
        }

        // Fills the search configuration for a join code: the code, and an exact match on each required property.
        [HotPath]
        internal KitResult PrepareCodeSearch(in JoinCode code, LobbyPropertySet required)
        {
            if (code.IsEmpty)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            _filter.Clear();
            KitResult added = _filter.AddExactMatch(_settings.JoinCodeKey, in code);
            if (added.Succeeded)
            {
                added = AddRequired(required);
            }

            return added.Failed ? added : ConfigureSearch(CodeSearchResults);
        }

        // Runs the game's name check through its guard: every name that the PlayFab adapter sends or shows passes here.
        // FeatureUnavailable when the settings have no name key. GuardedLobbyNameCheck.Check gives the other results.
        [HotPath]
        internal KitResult CheckName(ReadOnlySpan<char> name)
        {
            if (_settings.NameKey == null || _nameCheck == null)
            {
                return KitResult.Failure(KitErrorCode.FeatureUnavailable);
            }

            return _nameCheck.Check(name);
        }

        // Writes the number of the exceptions of the game's name check that its guard counted and did not log.
        // PlayerLobbies calls it when its shutdown ends, after the last call into the check.
        [HotPath]
        internal void ReportRepeatedNameCheckThrows() => _nameCheck?.ReportRepeatedThrows();

        [HotPath]
        private static PFMultiplayer.LobbyAccessPolicy ToSdk(LobbyAccess access)
        {
            switch (access)
            {
                case LobbyAccess.Friends:
                    return PFMultiplayer.LobbyAccessPolicy.Friends;
                case LobbyAccess.Private:
                    return PFMultiplayer.LobbyAccessPolicy.Private;
                default:
                    return PFMultiplayer.LobbyAccessPolicy.Public;
            }
        }

        [HotPath]
        private static PFMultiplayer.LobbyOwnerMigrationPolicy ToSdk(LobbyOwnerMigration migration)
        {
            switch (migration)
            {
                case LobbyOwnerMigration.Manual:
                    return PFMultiplayer.LobbyOwnerMigrationPolicy.Manual;
                case LobbyOwnerMigration.None:
                    return PFMultiplayer.LobbyOwnerMigrationPolicy.None;
                default:
                    return PFMultiplayer.LobbyOwnerMigrationPolicy.Automatic;
            }
        }

        [HotPath]
        private static bool IsDefined(LobbyAccess access) => access >= LobbyAccess.Public
            && access <= LobbyAccess.Private;

        [HotPath]
        private static bool IsDefined(LobbyOwnerMigration migration) => migration >= LobbyOwnerMigration.Automatic
            && migration <= LobbyOwnerMigration.None;

        // Each property needs a value at create time: only an update deletes a property.
        [HotPath]
        private static bool HasAllValues(LobbyPropertySet properties)
        {
            for (int index = 0; index < properties.Count; index++)
            {
                if (properties.ValueAt(index) == null)
                {
                    return false;
                }
            }

            return true;
        }

        // Only a private lobby may lose its owner, in a create and in an update. So each lobby that other players
        // can find has an owner. The adapter cannot make a player the owner, so only automatic owner migration
        // keeps an owner while members stay.
        [HotPath]
        private KitResult CheckCreate(LobbyCreateOptions options)
        {
            if (options.MaxMembers < LobbySettings.MinMembersLimit || options.MaxMembers > _settings.MaxMembers
                || !IsDefined(options.Access) || !IsDefined(options.OwnerMigration)
                || (options.Access != LobbyAccess.Private && options.OwnerMigration != LobbyOwnerMigration.Automatic)
                || !HasAllValues(
                    options.SearchProperties) || !HasAllValues(options.LobbyProperties) || !HasAllValues(
                        options.MemberProperties))
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            KitResult keys = CheckSearchKeys(options.SearchProperties);
            if (keys.Failed || options.Name == null)
            {
                return keys;
            }

            return CheckName(options.Name);
        }

        // lobby: the PlayFab adapter's copy of the lobby, for its members and its owner migration.
        // See CheckCreate for the rule of the owner.
        [HotPath]
        private KitResult CheckUpdate(LobbyUpdateOptions options, LobbyView lobby)
        {
            int smallest = Math.Max(LobbySettings.MinMembersLimit, lobby.MemberCount);
            if ((options.ChangesMaxMembers
                && (options.MaxMembers < smallest || options.MaxMembers > _settings.MaxMembers))
                || (options.ChangesAccess
                    && (!IsDefined(options.Access) || (options.Access != LobbyAccess.Private && !lobby.KeepsOwner)))
                || (options.ChangesName && _settings.NameKey == null))
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            KitResult keys = CheckSearchKeys(options.SearchProperties);
            if (keys.Failed || !options.ChangesName || options.Name == null)
            {
                return keys;
            }

            return CheckName(options.Name);
        }

        // Search properties need the keys of PlayFab's search index. The join code key and the
        // name key have their own options, so that the name always passes the game's check.
        [HotPath]
        private KitResult CheckSearchKeys(LobbyPropertySet properties)
        {
            for (int index = 0; index < properties.Count; index++)
            {
                string key = properties.KeyAt(index);
                if (!LobbySearchKeys.IsSearchKey(key) || IsReservedKey(key))
                {
                    return KitResult.Failure(KitErrorCode.InvalidArgument);
                }
            }

            return KitResult.Success;
        }

        // A search filter may name the join code key, but never the name key:
        // a name is text from a player, not a token.
        [HotPath]
        private KitResult AddRequired(LobbyPropertySet required)
        {
            if (required != null && _settings.NameKey != null && required.Contains(_settings.NameKey))
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            return _filter.AddAll(required);
        }

        [HotPath]
        private bool IsReservedKey(string key) =>
            string.Equals(key, _settings.JoinCodeKey) || string.Equals(key, _settings.NameKey);

        [HotPath]
        private bool PutName(string name) => name == null || _searchProperties.Put(_settings.NameKey, name);

        // The SDK takes the code only as a string, so CopyToString makes one.
        // Its name says that it creates an object, so it may allocate.
        [HotPath]
        private bool PutJoinCode(in JoinCode code) => code.IsEmpty
            || _searchProperties.Put(_settings.JoinCodeKey, code.CopyToString());

        [HotPath]
        private KitResult ConfigureSearch(int maxResults)
        {
            string filter = _filter.IsEmpty ? null : _filter.CopyToString();
            ConfigureMarker.Begin();
            try
            {
                _search.FilterString = filter;
                _search.ClientSearchResultCount = (uint)maxResults;
            }
            finally
            {
                ConfigureMarker.End();
            }

            return KitResult.Success;
        }

        [HotPath]
        private void ResetMaps()
        {
            _searchProperties.Reset();
            _lobbyProperties.Reset();
            _memberProperties.Reset();
        }
    }
}
