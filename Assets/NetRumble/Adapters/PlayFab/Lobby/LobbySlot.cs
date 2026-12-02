using NetRumble.Adapters.PlayFab.Runtime;
using PF = global::PlayFab;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    // One lobby of PlayerLobbies: its state machine, the SDK's lobby object, the operations that run on it,
    // and the PlayFab adapter's copy of it. PlayerLobbies makes the slots at start-up and uses each slot again
    // for a later lobby. The SDK may still report a lobby after the PlayFab adapter stopped tracking it.
    // Such a report finds no slot, and the PlayFab adapter drops it. Use it on the main thread only.
    internal sealed class LobbySlot
    {
        private readonly StateMachine<LobbyState> _state;

        // maxMembers: LobbySettings.MaxMembers. It allocates here, at start-up, so that it makes no garbage later.
        internal LobbySlot(int maxMembers, string joinCodeKey)
        {
            _state = new StateMachine<LobbyState>(
                LobbyState.None,
                new StateTransition<LobbyState>(LobbyState.None, LobbyState.Creating),
                new StateTransition<LobbyState>(LobbyState.None, LobbyState.Joining),
                new StateTransition<LobbyState>(LobbyState.Creating, LobbyState.Joined),
                new StateTransition<LobbyState>(LobbyState.Creating, LobbyState.Leaving),
                new StateTransition<LobbyState>(LobbyState.Creating, LobbyState.None),
                new StateTransition<LobbyState>(LobbyState.Joining, LobbyState.Joined),
                new StateTransition<LobbyState>(LobbyState.Joining, LobbyState.Leaving),
                new StateTransition<LobbyState>(LobbyState.Joining, LobbyState.None),
                new StateTransition<LobbyState>(LobbyState.Joined, LobbyState.Leaving),
                new StateTransition<LobbyState>(LobbyState.Joined, LobbyState.None),
                new StateTransition<LobbyState>(LobbyState.Leaving, LobbyState.None));
            View = new LobbyView(maxMembers, joinCodeKey);
        }

        internal LobbyView View { get; }

        internal SlotId Id { get; private set; }

        internal LobbyState State
        {
            [HotPath]
            get => _state.Current;
        }

        // The SDK's lobby object, or null while the PlayFab adapter finds the lobby of a join code.
        internal PFMultiplayer.Lobby Lobby { get; private set; }

        // The entity of the local player in this lobby. PlayerSignIn owns it.
        internal PF.PFPlayerEntity Entity { get; private set; }

        internal EntityId LocalMember { get; private set; }

        // The create or join operation, until it ends.
        internal OperationHandle StartOperation { get; private set; }

        internal OperationHandle LeaveOperation { get; private set; }

        internal OperationHandle UpdateOperation { get; private set; }

        // True while a post of an update runs in the SDK. The SDK reports the end of a post without
        // a way to tell posts apart, so the PlayFab adapter runs one post at a time for each lobby.
        internal bool UpdateRuns { get; private set; }

        // True when the PlayFab adapter must leave the lobby: the game asked,
        // the game canceled the start, or the shutdown has begun.
        internal bool LeaveWanted { get; private set; }

        // True when the SDK accepted the leave.
        internal bool LeaveIssued { get; private set; }

        // True when the SDK reported the end of the create or the join. Only then can the PlayFab adapter leave the
        // lobby.
        internal bool StartReported { get; private set; }

        // The earliest instant of the next try of a leave that PlayFab refused at once.
        internal MonotonicTime NextLeaveTry { get; private set; }

        // True when the PlayFab adapter wants to leave, but PlayFab refused the leave at once,
        // and no leave operation of the game waits: nothing else would try the leave again.
        internal bool NeedsLeaveRetry
        {
            [HotPath]
            get => State == LobbyState.Leaving
                && LeaveWanted
                && !LeaveIssued
                && StartReported
                && Lobby != null
                && LeaveOperation == default;
        }

        // The reason that OnLobbyEnded gives when the lobby ends.
        internal LobbyEndReason EndReason { get; private set; }

        // True from the success of the create or the join: the PlayFab adapter's copy of the lobby is ready.
        internal bool IsLoaded { get; private set; }

        [HotPath]
        internal KitResult Begin(
            SlotId id,
            LobbyState state,
            PF.PFPlayerEntity entity,
            in EntityId localMember,
            OperationHandle startOperation)
        {
            KitResult moved = _state.MoveTo(state);
            if (moved.Failed)
            {
                return moved;
            }

            Id = id;
            Entity = entity;
            LocalMember = localMember;
            StartOperation = startOperation;
            EndReason = LobbyEndReason.Lost;
            return KitResult.Success;
        }

        [HotPath]
        internal void AttachLobby(PFMultiplayer.Lobby lobby) => Lobby = lobby;

        [HotPath]
        internal KitResult MoveTo(LobbyState state) => _state.MoveTo(state);

        // The create or join operation has ended, so the slot forgets it.
        [HotPath]
        internal void EndStart() => StartOperation = default;

        [HotPath]
        internal void SetLeaveOperation(OperationHandle operation) => LeaveOperation = operation;

        [HotPath]
        internal void EndLeaveOperation() => LeaveOperation = default;

        [HotPath]
        internal void BeginUpdate(OperationHandle operation)
        {
            UpdateOperation = operation;
            UpdateRuns = true;
        }

        [HotPath]
        internal void EndUpdate()
        {
            UpdateOperation = default;
            UpdateRuns = false;
        }

        // Marks the lobby to leave, and moves it to Leaving. The first reason stays: the reason why the lobby ends.
        [HotPath]
        internal KitResult WantLeave(LobbyEndReason reason)
        {
            if (!LeaveWanted)
            {
                LeaveWanted = true;
                EndReason = reason;
            }

            return State == LobbyState.Leaving ? KitResult.Success : _state.MoveTo(LobbyState.Leaving);
        }

        [HotPath]
        internal void MarkLeaveIssued() => LeaveIssued = true;

        [HotPath]
        internal void MarkStartReported() => StartReported = true;

        [HotPath]
        internal void ScheduleLeaveRetry(MonotonicTime at) => NextLeaveTry = at;

        [HotPath]
        internal void MarkLoaded() => IsLoaded = true;

        // The owner removed the local player. The lobby ends with this reason, unless the game asked to leave first.
        [HotPath]
        internal void MarkRemoved()
        {
            if (!LeaveWanted)
            {
                EndReason = LobbyEndReason.Removed;
            }
        }

        [HotPath]
        internal void MarkFailed() => EndReason = LeaveWanted ? EndReason : LobbyEndReason.Failed;

        // The player signed out, so the lobby ends without a leave.
        // The reason stays when the game asked to leave first.
        [HotPath]
        internal void MarkSignedOut() => EndReason = LeaveWanted ? EndReason : LobbyEndReason.SignedOut;

        // The platform suspended the game, so the lobby ends without a leave.
        // The reason stays when the game asked to leave first.
        [HotPath]
        internal void MarkSuspended() => EndReason = LeaveWanted ? EndReason : LobbyEndReason.Suspended;

        // Ends the lobby: the slot forgets it and can serve another lobby. The caller frees the slot ID.
        [HotPath]
        internal KitResult Release()
        {
            KitResult moved = State == LobbyState.None ? KitResult.Success : _state.MoveTo(LobbyState.None);
            Id = default;
            Lobby = null;
            Entity = null;
            LocalMember = default;
            StartOperation = default;
            LeaveOperation = default;
            UpdateOperation = default;
            UpdateRuns = false;
            LeaveWanted = false;
            LeaveIssued = false;
            StartReported = false;
            NextLeaveTry = default;
            IsLoaded = false;
            EndReason = LobbyEndReason.Lost;
            View.Clear();
            return moved;
        }
    }
}
