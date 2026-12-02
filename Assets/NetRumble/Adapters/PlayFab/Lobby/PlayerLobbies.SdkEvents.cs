// The lobby state changes of the PlayFab Multiplayer library, which the lobbies read during their pump.

using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.Multiplayer;
using NetRumble.Adapters.PlayFab.Runtime;
using PF = global::PlayFab;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    public sealed partial class PlayerLobbies
    {
        // The create or the join of a lobby ended in PlayFab. The first end of its operation wins.
        // When the operation had ended before this report, the game has seen Canceled or TimedOut.
        // Then the lobby must not become Joined: the PlayFab adapter leaves it, and the lobby ends with Canceled.
        // This also covers a cancel that a listener made earlier in the same batch of events.
        [HotPath]
        private void OnStartCompleted(PFMultiplayer.Lobby lobby, int result)
        {
            LobbySlot slot = FindSlot(lobby);
            if (slot == null)
            {
                return;
            }

            slot.MarkStartReported();
            if (result < 0)
            {
                EndFailedStart(slot, MultiplayerCalls.SdkFailure(result));
                return;
            }

            if (slot.LeaveWanted)
            {
                LeaveNow(slot);
                return;
            }

            KitResult loaded = slot.View.LoadAll(lobby);
            if (!CompleteRunningStart(slot, loaded))
            {
                WantLeave(slot, LobbyEndReason.Canceled);
                LeaveNow(slot);
                return;
            }

            if (loaded.Failed)
            {
                _log.Write(LogLevel.Warning, LobbyTooBigMessage, in loaded);
                WantLeave(slot, LobbyEndReason.Failed);
                LeaveNow(slot);
                return;
            }

            slot.MarkLoaded();
            MoveTo(slot, LobbyState.Joined);
        }

        // PlayFab reported that the create or the join failed.
        // The lobby ends with Failed, or with Canceled when its operation had ended before.
        [HotPath]
        private void EndFailedStart(LobbySlot slot, KitResult failure)
        {
            if (!slot.LeaveWanted)
            {
                bool creating = slot.State == LobbyState.Creating;
                if (CompleteRunningStart(slot, failure))
                {
                    _log.Write(LogLevel.Warning, creating ? CreateFailedMessage : JoinFailedMessage, in failure);
                    slot.MarkFailed();
                }
                else
                {
                    WantLeave(slot, LobbyEndReason.Canceled);
                }
            }

            EndLobby(slot, failure);
        }

        // Gives a create or a join its final result, when its operation still runs.
        // A handle that the game released reads Invalid, but its operation goes on (OperationHandle.Release),
        // so OperationTable.Complete decides: Success when the operation still ran. False when it had ended before:
        // OperationEnded after a cancel or a deadline, and InvalidHandle when the game also released it.
        // Then the result never reaches the game, and the caller cleans up the lobby.
        [HotPath]
        private bool CompleteRunningStart(LobbySlot slot, KitResult result)
        {
            OperationHandle operation = slot.StartOperation;
            if (operation == default)
            {
                return true;
            }

            slot.EndStart();
            return _operations.Complete(operation, result).Succeeded;
        }

        [HotPath]
        private void OnMemberAdded(PFMultiplayer.Lobby lobby, PF.PFEntityKey key)
        {
            LobbySlot slot = FindSlot(lobby);
            if (slot == null)
            {
                return;
            }

            int index = slot.View.AddMember(lobby, key, out EntityId member, out bool isNew);
            if (index < 0)
            {
                if (!member.IsEmpty)
                {
                    _log.Write(LogLevel.Warning, MembersFullMessage);
                }

                return;
            }

            if (isNew && slot.State == LobbyState.Joined)
            {
                _listeners.Raise(new MemberAddedEvent(new LobbyHandle(this, slot.Id), in member));
            }
        }

        [HotPath]
        private void OnMemberRemoved(
            PFMultiplayer.Lobby lobby,
            PF.PFEntityKey key,
            PFMultiplayer.LobbyMemberRemovedReason reason)
        {
            LobbySlot slot = FindSlot(lobby);
            if (slot == null)
            {
                return;
            }

            bool removed = slot.View.RemoveMember(key, out EntityId member);
            LobbyMemberRemovedReason why = ToReason(reason);
            if (why == LobbyMemberRemovedReason.LocalPlayerRemoved && member == slot.LocalMember)
            {
                slot.MarkRemoved();
            }

            if (removed && slot.State == LobbyState.Joined)
            {
                _listeners.Raise(new MemberRemovedEvent(new LobbyHandle(this, slot.Id), in member, why));
            }
        }

        [HotPath]
        private void OnUpdated(PFMultiplayer.Lobby lobby, in SdkLobbyUpdate update)
        {
            LobbySlot slot = FindSlot(lobby);
            if (slot == null)
            {
                return;
            }

            KitResult applied =
                slot.View.ApplyUpdate(lobby, in update, out LobbyChanges changes, out bool ownerChanged);
            if (applied.Failed)
            {
                _log.Write(LogLevel.Warning, ReadFailedMessage, in applied);
            }

            var handle = new LobbyHandle(this, slot.Id);
            bool joined = slot.State == LobbyState.Joined;
            if (joined && ownerChanged)
            {
                EntityId owner = slot.View.Owner;
                _listeners.Raise(new OwnerChangedEvent(handle, in owner));
            }

            if (joined && changes != LobbyChanges.None)
            {
                _listeners.Raise(new LobbyChangedEvent(handle, changes));
            }

            ApplyMemberUpdates(slot, lobby, update.MemberUpdates);
        }

        // Reads again the properties and the connection of each member that the update
        // names as changed in either. The listeners get OnMemberChanged for each one.
        [HotPath]
        private void ApplyMemberUpdates(
            LobbySlot slot,
            PFMultiplayer.Lobby lobby,
            IList<PFMultiplayer.LobbyMemberUpdateSummary> updates)
        {
            if (updates == null)
            {
                return;
            }

            for (int index = 0; index < updates.Count; index++)
            {
                KitResult read = LobbyCalls.ReadMemberUpdate(
                    updates[index],
                    out PF.PFEntityKey key,
                    out bool propertiesChanged,
                    out bool connectionChanged);
                if (read.Failed
                    || !(propertiesChanged || connectionChanged)
                    || !slot.View.ReloadMember(lobby, key, out EntityId member))
                {
                    continue;
                }

                if (slot.State == LobbyState.Joined)
                {
                    _listeners.Raise(new MemberChangedEvent(new LobbyHandle(this, slot.Id), in member));
                }
            }
        }

        [HotPath]
        private void OnPostUpdateCompleted(PFMultiplayer.Lobby lobby, int result)
        {
            LobbySlot slot = FindSlot(lobby);
            if (slot == null || !slot.UpdateRuns)
            {
                return;
            }

            OperationHandle operation = slot.UpdateOperation;
            slot.EndUpdate();
            KitResult outcome = result < 0 ? MultiplayerCalls.SdkFailure(result) : KitResult.Success;
            KitResult completed = _operations.Complete(operation, outcome);
            if (outcome.Failed && completed.Succeeded)
            {
                _log.Write(LogLevel.Warning, UpdateFailedMessage, in outcome);
            }
        }

        [HotPath]
        private void OnLeaveCompleted(PFMultiplayer.Lobby lobby)
        {
            LobbySlot slot = FindSlot(lobby);
            if (slot == null || slot.LeaveOperation == default)
            {
                return;
            }

            _ = _operations.Complete(slot.LeaveOperation, KitResult.Success);
            slot.EndLeaveOperation();
        }

        // The last state change of a lobby: PlayFab disconnected the local player, and the SDK's lobby object is not
        // valid any more. A create, a join or an update that still runs ends with E_ABORT, and a retry may help.
        [HotPath]
        private void OnDisconnected(PFMultiplayer.Lobby lobby)
        {
            LobbySlot slot = FindSlot(lobby);
            if (slot != null)
            {
                EndLobby(slot, KitResult.Failure(KitErrorCode.SdkError, LobbyEndedHResult, retryMayHelp: true));
            }
        }

        // One search runs at a time, so this answer belongs to the search that runs:
        // a find, or the search of a join code.
        [HotPath]
        private void OnFindLobbiesCompleted(IList<PFMultiplayer.LobbySearchResult> results, int result)
        {
            SearchUse use = _search;
            _search = SearchUse.None;
            if (use == SearchUse.Find)
            {
                FinishFind(results, result);
            }
            else if (use == SearchUse.JoinWithCode)
            {
                ContinueCodeJoin(results, result);
            }
        }

        // The answer of a find. A handle that the game released reads Invalid, but its find goes on
        // (OperationHandle.Release), so OperationTable.Complete decides: the results are kept only when the
        // find still ran. After a cancel or a deadline, the game has seen that end, so the answer is dropped.
        [HotPath]
        private void FinishFind(IList<PFMultiplayer.LobbySearchResult> results, int result)
        {
            OperationHandle operation = _findOperation;
            _findOperation = default;
            KitResult outcome = result < 0 ? MultiplayerCalls.SdkFailure(result) : KitResult.Success;
            if (_operations.Complete(operation, outcome).Failed)
            {
                return;
            }

            if (outcome.Failed)
            {
                _log.Write(LogLevel.Warning, SearchFailedMessage, in outcome);
                return;
            }

            StoreResults(results);
        }

        [HotPath]
        private void StoreResults(IList<PFMultiplayer.LobbySearchResult> results)
        {
            _results.Clear();
            if (results == null)
            {
                return;
            }

            for (int index = 0; index < results.Count && _results.Count < _results.Capacity; index++)
            {
                if (LobbyCalls.ReadSearchResult(results[index], out SdkSearchResult read).Succeeded)
                {
                    _results.Add(in read);
                }
            }
        }

        // The search of a join code ended. The PlayFab adapter joins the first lobby that it found, with the same
        // entity.
        [HotPath]
        private void ContinueCodeJoin(IList<PFMultiplayer.LobbySearchResult> results, int result)
        {
            SlotId id = _codeJoinSlot;
            _codeJoinSlot = default;
            if (!_slotIds.IsLive(id))
            {
                return;
            }

            LobbySlot slot = _slots[id.Index];
            if (slot.State != LobbyState.Joining || slot.Lobby != null)
            {
                return;
            }

            // The join ended before the search answered: a cancel or a deadline, also when the game released
            // the handle afterwards. OperationTable.IsRunning sees that end also for a released handle.
            // A released join that still runs goes on (OperationHandle.Release).
            if (!_operations.IsRunning(slot.StartOperation))
            {
                KitResult canceled = KitResult.Failure(KitErrorCode.Canceled);
                CompleteStart(slot, canceled);
                WantLeave(slot, LobbyEndReason.Canceled);
                EndLobby(slot, canceled);
                return;
            }

            if (!IsEntityOpen(slot))
            {
                // The player signed out. CheckSignedOut ends the lobby after the SDK's events.
                return;
            }

            KitResult outcome;
            string connectionString = null;
            if (result < 0)
            {
                outcome = MultiplayerCalls.SdkFailure(result);
            }
            else
            {
                outcome = PickCodeLobby(results, out connectionString);
            }

            if (outcome.Succeeded)
            {
                outcome = CallJoin(slot, connectionString);
            }

            if (outcome.Failed)
            {
                if (outcome.Code == KitErrorCode.SdkError)
                {
                    _log.Write(LogLevel.Warning, JoinFailedMessage, in outcome);
                }

                slot.MarkFailed();
                EndLobby(slot, outcome);
            }
        }

        // Gives each lobby state change of the PlayFab Multiplayer library to the lobbies, during their pump.
        private sealed class SdkEvents : ILobbyStateChangeSink
        {
            private readonly PlayerLobbies _owner;

            internal SdkEvents(PlayerLobbies owner)
            {
                _owner = owner;
            }

            [HotPath]
            public void OnCreateAndJoinCompleted(PFMultiplayer.Lobby lobby, int result) => _owner.OnStartCompleted(
                lobby,
                result);

            [HotPath]
            public void OnJoinCompleted(PFMultiplayer.Lobby lobby, int result) => _owner.OnStartCompleted(
                lobby,
                result);

            [HotPath]
            public void OnMemberAdded(
                PFMultiplayer.Lobby lobby,
                PF.PFEntityKey member) => _owner.OnMemberAdded(lobby, member);

            [HotPath]
            public void OnMemberRemoved(
                PFMultiplayer.Lobby lobby,
                PF.PFEntityKey member,
                PFMultiplayer.LobbyMemberRemovedReason reason) =>
                _owner.OnMemberRemoved(lobby, member, reason);

            [HotPath]
            public void OnUpdated(
                PFMultiplayer.Lobby lobby,
                in SdkLobbyUpdate update) => _owner.OnUpdated(lobby, in update);

            [HotPath]
            public void OnPostUpdateCompleted(PFMultiplayer.Lobby lobby, int result) => _owner.OnPostUpdateCompleted(
                lobby,
                result);

            [HotPath]
            public void OnLeaveCompleted(PFMultiplayer.Lobby lobby) => _owner.OnLeaveCompleted(lobby);

            [HotPath]
            public void OnDisconnected(PFMultiplayer.Lobby lobby) => _owner.OnDisconnected(lobby);

            [HotPath]
            public void OnFindLobbiesCompleted(IList<PFMultiplayer.LobbySearchResult> results, int result) =>
                _owner.OnFindLobbiesCompleted(results, result);
        }
    }
}
