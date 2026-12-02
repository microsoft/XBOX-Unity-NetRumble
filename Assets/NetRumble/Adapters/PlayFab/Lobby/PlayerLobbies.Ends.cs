// The leave and the end of each lobby, and the work of each pump.

using NetRumble.Adapters.PlayFab.Runtime;
using PF = global::PlayFab;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    public sealed partial class PlayerLobbies
    {
        [HotPath]
        private void WantLeave(LobbySlot slot, LobbyEndReason reason)
        {
            KitResult moved = slot.WantLeave(reason);
            if (moved.Failed)
            {
                _log.Write(LogLevel.Error, StateChangeRefusedMessage, (long)LobbyState.Leaving);
            }
        }

        // Asks PlayFab to remove the local player from the lobby, once. The lobby ends when PlayFab disconnects it.
        // A leave needs the entity that joined the lobby. After a sign-out, CheckSignedOut ends the lobby instead.
        // When PlayFab refuses the leave at once, RetryLeaves tries it again after LeaveRetryInterval.
        [HotPath]
        private KitResult IssueLeave(LobbySlot slot)
        {
            if (slot.LeaveIssued)
            {
                return KitResult.Success;
            }

            if (slot.Lobby == null || !IsEntityOpen(slot))
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            _library.ClearLastError();
            KitResult left = LobbyCalls.Leave(slot.Lobby, slot.Entity);
            if (left.Succeeded && _library.LastError < 0)
            {
                left = _library.LastFailure();
            }

            if (left.Failed)
            {
                _log.Write(LogLevel.Warning, LeaveFailedMessage, in left);
                slot.ScheduleLeaveRetry(_clock.Now + LeaveRetryInterval);
                return left;
            }

            slot.MarkLeaveIssued();
            return KitResult.Success;
        }

        // Leaves a lobby that the PlayFab adapter wants to leave, outside a command. When the leave fails,
        // a leave operation of the game ends with the failure, and RetryLeaves tries the leave again.
        // At shutdown, the lobby ends at once instead: the stop of the PlayFab Multiplayer library
        // removes the player from it (the GDK 260404 header PFMultiplayer.h, lines 290-297).
        [HotPath]
        private void LeaveNow(LobbySlot slot)
        {
            KitResult left = IssueLeave(slot);
            if (left.Succeeded || !IsEntityOpen(slot))
            {
                return;
            }

            if (_state != ServiceState.Running)
            {
                EndLobby(slot, left);
                return;
            }

            if (slot.LeaveOperation != default)
            {
                _ = _operations.Complete(slot.LeaveOperation, left);
                slot.EndLeaveOperation();
            }
        }

        // True while the player is signed in with the entity that created or joined the lobby.
        [HotPath]
        private bool IsEntityOpen(LobbySlot slot) => slot.Entity != null
            && ReferenceEquals(_signIn.Entity, slot.Entity);

        // Gives the create or join operation its final result, when it still runs. The first end wins.
        // For a handle that the game released, this end also frees its place in the table.
        [HotPath]
        private void CompleteStart(LobbySlot slot, KitResult result)
        {
            if (slot.StartOperation == default)
            {
                return;
            }

            _ = _operations.Complete(slot.StartOperation, result);
            slot.EndStart();
        }

        // Ends a lobby: the operations on it end, the slot comes free, and the listeners get OnLobbyEnded once.
        // runningEnd: the final result of a create, a join or an update that still runs.
        // A running leave succeeds, because the player is out.
        [HotPath]
        private void EndLobby(LobbySlot slot, KitResult runningEnd)
        {
            var handle = new LobbyHandle(this, slot.Id);
            LobbyEndReason reason = slot.EndReason;
            CompleteStart(slot, runningEnd);
            if (slot.UpdateRuns)
            {
                _ = _operations.Complete(slot.UpdateOperation, runningEnd);
            }

            if (slot.LeaveOperation != default)
            {
                _ = _operations.Complete(slot.LeaveOperation, KitResult.Success);
            }

            FreeSlot(slot);
            if (_state != ServiceState.Running)
            {
                return;
            }

            if (_deferringEnds)
            {
                KeepDeferredEnd(new LobbyEndedEvent(handle, reason));
                return;
            }

            _listeners.Raise(new LobbyEndedEvent(handle, reason));
        }

        // The suspend step and a restart of the multiplayer services raise no event,
        // so they keep the end of each lobby for the first pump after them (RaiseDeferredEnds). Each of them
        // ends at most LobbySettings.MaxLobbies lobbies. Only a second one before a pump can fill the array.
        [HotPath]
        private void KeepDeferredEnd(in LobbyEndedEvent ended)
        {
            if (_deferredEndCount == _deferredEnds.Length)
            {
                _log.Write(LogLevel.Warning, DeferredEndDroppedMessage);
                return;
            }

            _deferredEnds[_deferredEndCount] = ended;
            _deferredEndCount++;
        }

        // Gives the ends of the lobbies that the suspend step or a restart dropped,
        // in the first pump after them. A listener may start a new lobby here.
        [HotPath]
        private void RaiseDeferredEnds()
        {
            int count = _deferredEndCount;
            _deferredEndCount = 0;
            for (int index = 0; index < count; index++)
            {
                _listeners.Raise(in _deferredEnds[index]);
                _deferredEnds[index] = default;
            }
        }

        [HotPath]
        private void FreeSlot(LobbySlot slot)
        {
            SlotId id = slot.Id;
            KitResult released = slot.Release();
            KitResult freed = _slotIds.Release(id);
            if (released.Failed || freed.Failed)
            {
                _log.Write(LogLevel.Error, SlotNotFreedMessage);
            }
        }

        [HotPath]
        private void MoveTo(LobbySlot slot, LobbyState next)
        {
            if (slot.MoveTo(next).Failed)
            {
                _log.Write(LogLevel.Error, StateChangeRefusedMessage, (long)next);
            }
        }

        // The game canceled a create or a join, or its deadline passed.
        // PlayFab cannot cancel the call, so the PlayFab adapter leaves the lobby when PlayFab has made it.
        // OperationTable.IsRunning sees the end also after the game released the handle, which then reads Invalid.
        // A released operation that still runs goes on (OperationHandle.Release). The pump calls it before the
        // SDK's events, so a cancel of the game reaches the lobby before PlayFab's report in the same pump.
        [HotPath]
        private void CheckEndedStarts()
        {
            for (int index = 0; index < _slots.Length; index++)
            {
                LobbySlot slot = _slots[index];
                LobbyState state = slot.State;
                if ((state != LobbyState.Creating && state != LobbyState.Joining)
                    || slot.StartOperation == default
                    || _operations.IsRunning(slot.StartOperation))
                {
                    continue;
                }

                KitResult canceled = KitResult.Failure(KitErrorCode.Canceled);
                CompleteStart(slot, canceled);
                WantLeave(slot, LobbyEndReason.Canceled);
                if (slot.Lobby == null)
                {
                    EndLobby(slot, canceled);
                }
            }
        }

        // Raises the SDK's events of this pump. When the SDK throws, it has lost the batch
        // of state changes, and the PlayFab adapter cannot tell which lobby or search they ended.
        // So it stops the library, and every lobby and search ends with the SDK's failure.
        [HotPath]
        private void ProcessLibrary()
        {
            KitResult processed = _library.ProcessStateChanges();
            if (processed.Succeeded)
            {
                return;
            }

            _log.Write(LogLevel.Error, ProcessFailedMessage, in processed);
            _ = AbandonLibrary(processed);
        }

        // The shutdown ends when every lobby has ended.
        // Then the Multiplayer library stops, and no SDK event reaches the PlayFab adapter any more.
        [HotPath]
        private void FinishShutdownWhenIdle()
        {
            if (_slotIds.Count > 0)
            {
                return;
            }

            _ = _library.Stop(KitResult.Failure(KitErrorCode.ShutDown));
            _search = SearchUse.None;
            _findOperation = default;
            _codeJoinSlot = default;
            _libraryEntity = null;
            _results.Clear();
            _state = ServiceState.ShutDown;
            _requests.ReportRepeatedNameCheckThrows();
        }

        // The player signed out, or signed in again with another entity. A leave and an update need
        // the entity that joined the lobby, so the PlayFab adapter cannot leave the lobbies of the old entity.
        // It stops the PlayFab Multiplayer library instead, and each lobby ends with SignedOut.
        // A matchmaking ticket of the old entity ends too, because the stop reclaims it. The pump calls it after
        // the SDK's events, because the library must not stop inside them. PlayerMatchmaking calls it before the
        // SDK gives the matchmaking events, because another subsystem can sign the player out after this pump.
        [HotPath]
        internal void CheckSignedOut()
        {
            PF.PFEntity entity = _libraryEntity;
            if (entity == null || ReferenceEquals(_signIn.Entity, entity))
            {
                return;
            }

            _libraryEntity = null;
            if (_slotIds.Count == 0 && _search == SearchUse.None && !_library.HoldsTickets)
            {
                return;
            }

            _log.Write(LogLevel.Warning, SignedOutMessage);
            for (int index = 0; index < _slots.Length; index++)
            {
                if (_slots[index].State != LobbyState.None)
                {
                    _slots[index].MarkSignedOut();
                }
            }

            _ = AbandonLibrary(KitResult.Failure(KitErrorCode.Canceled));
        }

        // Stops the PlayFab Multiplayer library without a leave. The stop removes the player from every
        // lobby at once (the GDK 260404 header PFMultiplayer.h, lines 290-297). Every lobby ends,
        // and so do the search and the ticket that run. runningEnd: the final result of each create,
        // join, update, find and matchmaking search that still runs. A running leave succeeds.
        // Returns the result of the stop of the library: Success when the library no longer runs.
        [HotPath]
        private KitResult AbandonLibrary(KitResult runningEnd)
        {
            KitResult stopped = _library.Stop(runningEnd);
            _libraryEntity = null;
            if (_search == SearchUse.Find)
            {
                _ = _operations.Complete(_findOperation, runningEnd);
            }

            _search = SearchUse.None;
            _findOperation = default;
            _codeJoinSlot = default;
            for (int index = 0; index < _slots.Length; index++)
            {
                LobbySlot slot = _slots[index];
                if (slot.State != LobbyState.None)
                {
                    EndLobby(slot, runningEnd);
                }
            }

            return stopped;
        }

        // A leave that PlayFab refused at once leaves the lobby Leaving,
        // also when the game has no leave operation. So the pump tries the leave again,
        // once per LeaveRetryInterval, until PlayFab accepts it, the lobby ends, or the player signs out.
        [HotPath]
        private void RetryLeaves(MonotonicTime now)
        {
            for (int index = 0; index < _slots.Length; index++)
            {
                LobbySlot slot = _slots[index];
                if (slot.NeedsLeaveRetry && now >= slot.NextLeaveTry && IsEntityOpen(slot))
                {
                    _ = IssueLeave(slot);
                }
            }
        }
    }
}
