// The lobby slots: the start of a create, a join or a search, and the lookup of a lobby's slot.

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using PF = global::PlayFab;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    public sealed partial class PlayerLobbies
    {
        // Takes a lobby slot and starts the create or join operation. PoolFull when no slot or no operation is free.
        [HotPath]
        private KitResult BeginLobby(
            LobbyState state,
            PF.PFPlayerEntity entity,
            in EntityId localMember,
            out LobbySlot slot,
            out OperationHandle operation)
        {
            slot = null;
            operation = default;
            KitResult acquired = _slotIds.Acquire(out SlotId id);
            if (acquired.Failed)
            {
                return acquired;
            }

            KitResult started = _operations.Start(Deadline(), out operation);
            if (started.Failed)
            {
                _ = _slotIds.Release(id);
                return started;
            }

            slot = _slots[id.Index];
            KitResult begun = slot.Begin(id, state, entity, in localMember, operation);
            if (begun.Failed)
            {
                _log.Write(LogLevel.Error, StateChangeRefusedMessage, (long)state);
                EndFailedCommand(ref operation, begun);
                _ = _slotIds.Release(id);
                slot = null;
            }

            return begun;
        }

        // A command that fails after its lobby began gives the game no handle, so the lobby ends here without an event.
        [HotPath]
        private void AbortLobby(LobbySlot slot, ref OperationHandle operation, KitResult failure)
        {
            EndFailedCommand(ref operation, failure);
            FreeSlot(slot);
        }

        [HotPath]
        private KitResult StartJoin(
            string connectionString,
            PF.PFPlayerEntity entity,
            in EntityId localMember,
            out LobbyHandle lobby,
            out OperationHandle operation)
        {
            lobby = default;
            KitResult begun = BeginLobby(LobbyState.Joining, entity, in localMember, out LobbySlot slot, out operation);
            if (begun.Failed)
            {
                return begun;
            }

            KitResult called = CallJoin(slot, connectionString);
            if (called.Failed)
            {
                _log.Write(LogLevel.Warning, JoinFailedMessage, in called);
                AbortLobby(slot, ref operation, called);
                return called;
            }

            lobby = new LobbyHandle(this, slot.Id);
            return KitResult.Success;
        }

        // Starts the SDK's join for a slot, and keeps the SDK's lobby object.
        [HotPath]
        private KitResult CallJoin(LobbySlot slot, string connectionString)
        {
            _library.ClearLastError();
            KitResult called = LobbyCalls.JoinLobby(slot.Entity, connectionString, out PFMultiplayer.Lobby joined);
            if (called.Succeeded && joined == null)
            {
                called = _library.LastFailure();
            }

            if (called.Succeeded)
            {
                slot.AttachLobby(joined);
            }

            return called;
        }

        // Starts the SDK's join of a match lobby for a slot, and keeps the SDK's lobby object.
        [HotPath]
        private KitResult CallArrangedJoin(LobbySlot slot, string arrangementString)
        {
            _library.ClearLastError();
            KitResult called = LobbyCalls.JoinArrangedLobby(
                slot.Entity,
                arrangementString,
                _requests.ArrangedJoinConfiguration,
                out PFMultiplayer.Lobby joined);
            if (called.Succeeded && joined == null)
            {
                called = _library.LastFailure();
            }

            if (called.Succeeded)
            {
                slot.AttachLobby(joined);
            }

            return called;
        }

        // Starts the SDK's search with the search configuration that LobbyRequests filled.
        // The SDK's call returns nothing, so a failure that the SDK reports at once comes through LastError.
        [HotPath]
        private KitResult StartSearch(PF.PFPlayerEntity entity)
        {
            _library.ClearLastError();
            KitResult called = LobbyCalls.FindLobbies(entity, _requests.SearchConfiguration);
            return called.Succeeded && _library.LastError < 0 ? _library.LastFailure() : called;
        }

        [HotPath]
        private KitResult FinishUpdateCommand(LobbySlot slot, KitResult called, ref OperationHandle operation)
        {
            if (called.Succeeded && _library.LastError < 0)
            {
                called = _library.LastFailure();
            }

            if (called.Failed)
            {
                _log.Write(LogLevel.Warning, UpdateFailedMessage, in called);
                EndFailedCommand(ref operation, called);
                return called;
            }

            slot.BeginUpdate(operation);
            return KitResult.Success;
        }

        // A command that fails after its operation started gives the game no handle, so the operation ends here.
        [HotPath]
        private void EndFailedCommand(ref OperationHandle operation, KitResult failure)
        {
            _ = _operations.Complete(operation, failure);
            _ = operation.Release();
            operation = default;
        }

        [HotPath]
        private MonotonicTime Deadline() => _clock.Now + _settings.OperationTimeout;

        [HotPath]
        private bool TryGetSlot(LobbyHandle lobby, out LobbySlot slot)
        {
            slot = null;
            if (!ReferenceEquals(lobby.Owner, this) || !_slotIds.IsLive(lobby.Slot))
            {
                return false;
            }

            slot = _slots[lobby.Slot.Index];
            return true;
        }

        // The copy of a lobby is ready from the success of its create or join until the lobby ends.
        [HotPath]
        private KitResult GetLoadedSlot(LobbyHandle lobby, out LobbySlot slot)
        {
            if (!TryGetSlot(lobby, out slot))
            {
                return KitResult.Failure(KitErrorCode.InvalidHandle);
            }

            return slot.IsLoaded
                ? KitResult.Success
                : KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true);
        }

        // Finds the slot of an SDK lobby object. Null for a lobby that the PlayFab adapter does not track (any more).
        [HotPath]
        private LobbySlot FindSlot(PFMultiplayer.Lobby lobby)
        {
            if (lobby == null)
            {
                return null;
            }

            for (int index = 0; index < _slots.Length; index++)
            {
                LobbySlot slot = _slots[index];
                if (slot.State != LobbyState.None && ReferenceEquals(slot.Lobby, lobby))
                {
                    return slot;
                }
            }

            return null;
        }

        [HotPath]
        private bool IsNameKey(string key) => _settings.NameKey != null && string.Equals(key, _settings.NameKey);

        // A name is text from a player, so the PlayFab adapter copies it out only after the game's check allows it.
        [HotPath]
        private KitResult CopyCheckedName(LobbyPropertyCache properties, Span<char> destination, out int charsWritten)
        {
            charsWritten = 0;
            if (_settings.NameKey == null)
            {
                return KitResult.Failure(KitErrorCode.FeatureUnavailable);
            }

            if (!properties.TryGet(_settings.NameKey, out string name))
            {
                return KitResult.Failure(KitErrorCode.NotFound);
            }

            KitResult allowed = _requests.CheckName(name);
            return allowed.Failed ? allowed : PlayerText.CopyTo(name, destination, out charsWritten);
        }
    }
}
