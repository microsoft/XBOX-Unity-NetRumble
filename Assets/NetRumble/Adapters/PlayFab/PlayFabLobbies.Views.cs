// The views of each lobby that the game reads, and the events that tell it about changes.
// Ported from Godot NetRumble party_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform.Networking;
using KitLobbyAccess = NetRumble.Adapters.PlayFab.Lobby.LobbyAccess;
using KitLobbyHandle = NetRumble.Adapters.PlayFab.Lobby.LobbyHandle;
using LobbyAccess = NetRumble.Platform.Networking.LobbyAccess;
using LobbyView = NetRumble.Platform.Networking.LobbyView;

namespace NetRumble.Adapters.PlayFab
{
    public sealed partial class PlayFabLobbies
    {
        // Builds a new view of each lobby that changed, once a frame.
        private void RefreshViews()
        {
            foreach (var lobby in _lobbies.Values)
            {
                if (!lobby.ViewDirty || !lobby.IsJoined || lobby.IsLeaving || lobby.HasEnded)
                {
                    continue;
                }

                lobby.ViewDirty = false;

                if (BuildView(lobby) is { } view)
                {
                    lobby.View = view;

                    if (lobby.IsHeld)
                    {
                        _changed.Add(lobby.Handle);
                    }
                }
            }
        }

        private LobbyView? BuildView(Lobby lobby)
        {
            var local = PlayFabKeys.Of(_signIn.EntityId);

            if (local.IsNone || !_kit.GetInfo(lobby.Kit, out var info).Succeeded)
            {
                return null;
            }

            var search = new List<LobbyProperty>(_searchKeys.Count);

            foreach (var key in _searchKeys.All)
            {
                if (ReadValue(PropertyScope.Search, lobby, default, key, out var length).Succeeded)
                {
                    var value = new string(_value, 0, length);

                    if (LobbyProperty.IsToken(value))
                    {
                        search.Add(new LobbyProperty(key, value));
                    }
                }
            }

            var properties = ReadEntries(PropertyScope.Lobby, lobby, default, _lobbyKeys);
            var access = info.Access == KitLobbyAccess.Private ? LobbyAccess.Private : LobbyAccess.Public;
            var setup = new LobbySetup(Math.Max(LobbySetup.MinMembers, info.MaxMembers), access, search, properties);
            var members = new List<LobbyMember>(info.MemberCount);

            for (var index = 0; index < info.MemberCount; index++)
            {
                if (_kit.GetMember(lobby.Kit, index, out var entity).Failed)
                {
                    continue;
                }

                var player = PlayFabKeys.Of(entity);

                if (player.IsNone || Contains(members, player))
                {
                    continue;
                }

                members.Add(
                    new LobbyMember(
                        player,
                        isConnected: true,
                        ReadEntries(PropertyScope.Member, lobby, entity, _memberKeys),
                        NotificationsOf(lobby, index)));
            }

            return new LobbyView(local, PlayFabKeys.Of(info.Owner), info.IsLocked, setup, members);
        }

        // The member's connection to the lobby's notifications, as the PlayFab adapter's copy of the lobby last read
        // it.
        private LobbyNotifications NotificationsOf(Lobby lobby, int index)
        {
            if (_kit.GetMemberConnection(lobby.Kit, index, out var isConnected).Failed)
            {
                return LobbyNotifications.Unknown;
            }

            return isConnected ? LobbyNotifications.Connected : LobbyNotifications.NotConnected;
        }

        private List<LobbyEntry> ReadEntries(PropertyScope scope, Lobby lobby, in EntityId member, KnownKeys keys)
        {
            var entries = new List<LobbyEntry>();

            foreach (var key in keys.All)
            {
                if (ReadValue(scope, lobby, member, key, out var length).Succeeded)
                {
                    entries.Add(new LobbyEntry(key, new string(_value, 0, length)));
                }
            }

            return entries;
        }

        private static bool Contains(List<LobbyMember> members, PlayerKey player)
        {
            foreach (var member in members)
            {
                if (member.Player == player)
                {
                    return true;
                }
            }

            return false;
        }

        // The events go out after the frame's work, so a handler may call the adapter at once.
        private void RaiseEvents()
        {
            for (var index = 0; index < _changed.Count; index++)
            {
                LobbyChanged?.Invoke(_changed[index]);
            }

            _changed.Clear();

            for (var index = 0; index < _answers.Count; index++)
            {
                var (request, result, failure) = _answers[index];

                if (failure is { } failed)
                {
                    CallFailed?.Invoke(failed);
                }

                RequestCompleted?.Invoke(request, result);
            }

            _answers.Clear();

            for (var index = 0; index < _lost.Count; index++)
            {
                LobbyLost?.Invoke(_lost[index]);
            }

            _lost.Clear();
        }

        private void OnLobbyEvent(KitLobbyHandle kit)
        {
            if (FindByKit(kit) is { } lobby)
            {
                lobby.ViewDirty = true;
            }
        }

        // The listener runs in the pump, so it only marks the lobby. The next update ends it.
        private void OnLobbyEnded(KitLobbyHandle kit)
        {
            if (FindByKit(kit) is { HasEnded: false } lobby)
            {
                lobby.HasEnded = true;
                lobby.EndedInPump = true;
            }
        }

        private Lobby? FindByKit(KitLobbyHandle kit)
        {
            for (var index = 0; index < _byKit.Count; index++)
            {
                if (_byKit[index].Kit == kit)
                {
                    return _byKit[index];
                }
            }

            return null;
        }

        private void RemoveByKit(KitLobbyHandle kit)
        {
            for (var index = 0; index < _byKit.Count; index++)
            {
                if (_byKit[index].Kit == kit)
                {
                    _byKit.RemoveAt(index);
                    return;
                }
            }
        }
    }
}
