using System;
using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.Runtime;
using Unity.Profiling;
using PF = global::PlayFab;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Multiplayer
{
    // Owns the PlayFab Multiplayer library of the PlayFab SDK for the PlayFab adapter: the library's start and stop,
    // its pump, and the SDK's static events. It is the one owner of the library, so lobbies and matchmaking share it.
    //
    // The SDK's Multiplayer API is a static class, PlayFab.Multiplayer.PlayFabMultiplayer.
    // Its calls start work and return at once. The library keeps the results as state changes
    // until ProcessLobbyStateChanges and ProcessMatchmakingStateChanges, which raise the SDK's
    // static events (the SDK's APIs/PlayFabMultiplayer/PlayFabMultiplayer.cs, lines 1204-1488).
    // The PlayFab adapter calls the first from the pump of PlayerLobbies, and the second from the pump of
    // PlayerMatchmaking, so each event reaches the PlayFab adapter on the main thread, during the pump.
    // The library never calls managed code from native code, so no callback can arrive after Stop.
    //
    // The lower-level API of the SDK (PlayFab.InteropWrapper.Multiplayer.PFMultiplayer) needs the native handle
    // of an entity. A PFEntity of the SDK's C# layer keeps that handle internal (APIs/PlayFabCore/PFEntity.cs,
    // line 30), and the library's own handle is private (PlayFabMultiplayer.cs, line 78).
    // So the PlayFab adapter uses the PlayFabMultiplayer class. Its calls use the entity-handle versions
    // of the native lobby functions, for example PFMultiplayerCreateAndJoinLobbyWithEntityHandle
    // (InteropWrapper/PlayFabMultiplayer/PFMultiplayerLobby.cs, line 146).
    //
    // A call of the SDK that fails at once returns null or nothing. Before it returns,
    // the SDK raises its OnError event with the HRESULT (PlayFabMultiplayer.cs, lines 1930-1952 and 1986-1999).
    // The library keeps that HRESULT in LastError, so the caller gets it.
    // While the library runs, a game must not start, pump or stop the SDK's Multiplayer library itself,
    // for example with the SDK's PlayfabMultiplayerEventProcessor component. Use it on the main thread only.
    //
    // The SDK raises its events from inside its loop over a batch of state changes,
    // and it finishes the batch only after the loop (PlayFabMultiplayer.cs, lines 1211-1408 and 1434-1486).
    // The library must not stop inside that loop: the native library may not run another of its methods at the same
    // time (the GDK 260404 header PFMultiplayer.h, lines 299-300). So Stop refuses to run while IsProcessing is true.
    //
    // One process has one PlayFab Multiplayer library. PlayerLobbies owns it and decides when it starts and stops.
    // PlayerMatchmaking takes PlayerLobbies, which it needs anyway to join the lobby of a match, and it gives the
    // library a second sink for its events. Each stop tells that sink, because the stop reclaims every ticket at once.
    internal sealed class MultiplayerLibrary
    {
        private const string StartedElsewhereMessage =
            "The PlayFab Multiplayer library runs already, and the PlayFab adapter did not start it. "
                + "The PlayFab adapter uses only a library that it started. "
                + "Do not use PlayfabMultiplayerEventProcessor or PlayFabMultiplayer.Initialize with the PlayFab "
                + "adapter.";
        private const string StartFailedMessage =
            "The PlayFab adapter could not start the PlayFab Multiplayer library. "
                + "Check that the player has the PlayFab Multiplayer library of the GDK.";
        private const string LogNotOffMessage =
            "The PlayFab adapter could not turn off the PlayFab Multiplayer library's own log.";
        private const string StopFailedMessage = "The PlayFab adapter could not stop the PlayFab Multiplayer library "
            + "cleanly.";
        private const string HandlerThrewMessage =
            "The PlayFab adapter threw in a handler of a PlayFab Multiplayer event. This is a bug.";
        private const string SdkErrorMessage = "The PlayFab Multiplayer library reported an error.";
        private const string StopInsideEventsMessage =
            "The PlayFab adapter tried to stop the PlayFab Multiplayer library while the SDK gave its events. "
                + "It did not stop the library. This is a bug.";

        private static readonly ProfilerMarker EventsMarker =
            new ProfilerMarker(KitMarkerNames.Sdk + "PlayFabMultiplayer.Events");

        private readonly KitLog _log;
        private readonly ILobbyStateChangeSink _lobbies;

        // The SDK's static events keep these delegates while the library runs.
        // The PlayFab adapter makes them once, here, and reuses them at each start.
        private readonly PFMultiplayer.PlayFabMultiplayer.OnErrorEventHandler _onError;
        private readonly PFMultiplayer.PlayFabMultiplayer.OnLobbyCreateAndJoinCompletedHandler
            _onCreateAndJoinCompleted;
        private readonly PFMultiplayer.PlayFabMultiplayer.OnLobbyJoinCompletedHandler _onJoinCompleted;
        private readonly PFMultiplayer.PlayFabMultiplayer.OnLobbyMemberAddedHandler _onMemberAdded;
        private readonly PFMultiplayer.PlayFabMultiplayer.OnLobbyMemberRemovedHandler _onMemberRemoved;
        private readonly PFMultiplayer.PlayFabMultiplayer.OnLobbyUpdatedHandler _onUpdated;
        private readonly PFMultiplayer.PlayFabMultiplayer.OnLobbyPostUpdateCompletedHandler _onPostUpdateCompleted;
        private readonly PFMultiplayer.PlayFabMultiplayer.OnLobbyLeaveCompletedHandler _onLeaveCompleted;
        private readonly PFMultiplayer.PlayFabMultiplayer.OnLobbyDisconnectedHandler _onDisconnected;
        private readonly PFMultiplayer.PlayFabMultiplayer.OnLobbyFindLobbiesCompletedHandler _onFindLobbiesCompleted;
        private readonly PFMultiplayer.PlayFabMultiplayer.OnLobbyJoinArrangedLobbyCompletedHandler
            _onJoinArrangedCompleted;
        private readonly PFMultiplayer.PlayFabMultiplayer.OnMatchmakingTicketStatusChangedHandler
            _onTicketStatusChanged;
        private readonly PFMultiplayer.PlayFabMultiplayer.OnMatchmakingTicketCompletedHandler _onTicketCompleted;

        // The matchmaking feature, or null while the game has made none.
        private IMatchmakingStateChangeSink _matchmaking;
        private string _titleId;
        private bool _started;
        private bool _subscribed;
        private bool _processing;
        private int _lastError;

        internal MultiplayerLibrary(KitLog log, ILobbyStateChangeSink lobbies)
        {
            _log = log;
            _lobbies = lobbies;
            _onError = OnError;
            _onCreateAndJoinCompleted = OnCreateAndJoinCompleted;
            _onJoinCompleted = OnJoinCompleted;
            _onMemberAdded = OnMemberAdded;
            _onMemberRemoved = OnMemberRemoved;
            _onUpdated = OnUpdated;
            _onPostUpdateCompleted = OnPostUpdateCompleted;
            _onLeaveCompleted = OnLeaveCompleted;
            _onDisconnected = OnDisconnected;
            _onFindLobbiesCompleted = OnFindLobbiesCompleted;
            _onJoinArrangedCompleted = OnJoinArrangedCompleted;
            _onTicketStatusChanged = OnTicketStatusChanged;
            _onTicketCompleted = OnTicketCompleted;
        }

        // True when a matchmaking feature uses the library.
        internal bool HasMatchmaking => _matchmaking != null;

        // True while PlayFab holds a ticket of the matchmaking feature.
        // Such a ticket belongs to the player's entity, as a lobby does.
        internal bool HoldsTickets
        {
            [HotPath]
            get => _matchmaking != null && _matchmaking.HoldsTickets;
        }

        // True from a successful Start to Stop.
        internal bool IsStarted
        {
            [HotPath]
            get => _started;
        }

        // True while the SDK gives the events of a batch of state changes,
        // so also during each handler that the events reach.
        internal bool IsProcessing
        {
            [HotPath]
            get => _processing;
        }

        // The title of the running library, or null.
        internal string TitleId
        {
            [HotPath]
            get => _titleId;
        }

        // The HRESULT of the last OnError event, or 0. Clear it before a call, and read it when the call failed.
        internal int LastError
        {
            [HotPath]
            get => _lastError;
        }

        [HotPath]
        internal void ClearLastError() => _lastError = 0;

        // Gives the library its matchmaking feature. PlayerMatchmaking.Create calls it once, at start-up.
        internal void AttachMatchmaking(IMatchmakingStateChangeSink matchmaking) => _matchmaking = matchmaking;

        // The failure of a call that failed at once: SdkError with the HRESULT of the SDK's OnError event.
        [HotPath]
        internal KitResult LastFailure() => MultiplayerCalls.SdkFailure(_lastError);

        // Starts the library for the title of the player's entity. The SDK allocates in this control operation.
        // InvalidState when the library runs already for another title, or when something else started it.
        [HotPath]
        internal KitResult Start(string titleId)
        {
            if (_started)
            {
                return string.Equals(titleId, _titleId)
                    ? KitResult.Success
                    : KitResult.Failure(KitErrorCode.InvalidState);
            }

            KitResult checkedRunning = MultiplayerCalls.IsInitialized(out bool runsAlready);
            if (checkedRunning.Failed)
            {
                return checkedRunning;
            }

            if (runsAlready)
            {
                _log.Write(LogLevel.Error, StartedElsewhereMessage);
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            Subscribe();
            _lastError = 0;
            KitResult initialized = MultiplayerCalls.Initialize(titleId);
            if (initialized.Failed)
            {
                KitResult failure = _lastError < 0 ? MultiplayerCalls.SdkFailure(_lastError) : initialized;
                Unsubscribe();
                _log.Write(LogLevel.Error, StartFailedMessage, in failure);
                return failure;
            }

            KitResult logOff = MultiplayerCalls.TurnSdkLogOff();
            if (logOff.Failed)
            {
                _log.Write(LogLevel.Warning, LogNotOffMessage, in logOff);
            }

            _titleId = titleId;
            _started = true;
            return KitResult.Success;
        }

        // Stops the library, and stops listening to the SDK's events. The SDK reclaims every lobby and
        // ticket object at once. runningEnd: the final result of a matchmaking search that still runs.
        // The caller ends its own lobbies. Success when the library no longer runs: the SDK's stop returned, and the
        // SDK no longer reports the library as started. The SDK marks the library as stopped also after a failure of
        // the native stop, and only then raises OnError with that failure (PlayFabMultiplayer.cs, lines 1173-1187).
        // So a failure here comes only from an exception of the SDK, in this stop or in an earlier stop that left
        // the library marked as started (lines 484-490). It does nothing while IsProcessing is true, and returns
        // InvalidState with a retry hint: see the class comment.
        [HotPath]
        internal KitResult Stop(KitResult runningEnd)
        {
            if (!_started)
            {
                return KitResult.Success;
            }

            if (_processing)
            {
                _log.Write(LogLevel.Error, StopInsideEventsMessage);
                return KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true);
            }

            _started = false;
            _titleId = null;
            _lastError = 0;
            KitResult stopped = MultiplayerCalls.Uninitialize();
            if (stopped.Succeeded)
            {
                stopped = CheckStopped();
            }

            if (stopped.Failed)
            {
                _log.Write(LogLevel.Warning, StopFailedMessage, in stopped);
            }

            Unsubscribe();
            TellMatchmakingStopped(runningEnd);
            return stopped;
        }

        // Success when the SDK no longer reports the library as started.
        // Otherwise the failure of the last OnError event, or E_FAIL.
        [HotPath]
        private KitResult CheckStopped()
        {
            KitResult read = MultiplayerCalls.IsInitialized(out bool stillStarted);
            return read.Failed || !stillStarted ? read : LastFailure();
        }

        // Raises the SDK's events for the state changes that arrived since the last call.
        // The pump calls it once a frame, as the GDK header asks (PFLobby.h, lines 3258-3259).
        // A failure means that the SDK threw inside its loop: it finished the batch and lost the rest of its events
        // (PlayFabMultiplayer.cs, lines 1204-1410). The caller recovers.
        [HotPath]
        internal KitResult ProcessStateChanges()
        {
            if (!_started || _processing)
            {
                return KitResult.Success;
            }

            _processing = true;
            try
            {
                return MultiplayerCalls.ProcessLobbyStateChanges();
            }
            finally
            {
                _processing = false;
            }
        }

        // Raises the SDK's events for the matchmaking state changes that arrived since the last call.
        // PlayerMatchmaking calls it once a frame from its pump. A failure means that the
        // SDK threw inside its loop, as for ProcessStateChanges. The caller recovers.
        [HotPath]
        internal KitResult ProcessMatchmakingStateChanges()
        {
            if (!_started || _processing)
            {
                return KitResult.Success;
            }

            _processing = true;
            try
            {
                return MultiplayerCalls.ProcessMatchmakingStateChanges();
            }
            finally
            {
                _processing = false;
            }
        }

        [HotPath]
        private void Subscribe()
        {
            if (_subscribed)
            {
                return;
            }

            EventsMarker.Begin();
            try
            {
                PFMultiplayer.PlayFabMultiplayer.OnError += _onError;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyCreateAndJoinCompleted += _onCreateAndJoinCompleted;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyJoinCompleted += _onJoinCompleted;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyMemberAdded += _onMemberAdded;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyMemberRemoved += _onMemberRemoved;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyUpdated += _onUpdated;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyPostUpdateCompleted += _onPostUpdateCompleted;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyLeaveCompleted += _onLeaveCompleted;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyDisconnected += _onDisconnected;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyFindLobbiesCompleted += _onFindLobbiesCompleted;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyJoinArrangedLobbyCompleted += _onJoinArrangedCompleted;
                PFMultiplayer.PlayFabMultiplayer.OnMatchmakingTicketStatusChanged += _onTicketStatusChanged;
                PFMultiplayer.PlayFabMultiplayer.OnMatchmakingTicketCompleted += _onTicketCompleted;
            }
            finally
            {
                EventsMarker.End();
            }

            _subscribed = true;
        }

        // The SDK's events are static, so they outlive a Play Mode
        // session when domain reload is off. Stop removes the delegates.
        [HotPath]
        private void Unsubscribe()
        {
            if (!_subscribed)
            {
                return;
            }

            EventsMarker.Begin();
            try
            {
                PFMultiplayer.PlayFabMultiplayer.OnError -= _onError;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyCreateAndJoinCompleted -= _onCreateAndJoinCompleted;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyJoinCompleted -= _onJoinCompleted;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyMemberAdded -= _onMemberAdded;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyMemberRemoved -= _onMemberRemoved;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyUpdated -= _onUpdated;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyPostUpdateCompleted -= _onPostUpdateCompleted;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyLeaveCompleted -= _onLeaveCompleted;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyDisconnected -= _onDisconnected;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyFindLobbiesCompleted -= _onFindLobbiesCompleted;
                PFMultiplayer.PlayFabMultiplayer.OnLobbyJoinArrangedLobbyCompleted -= _onJoinArrangedCompleted;
                PFMultiplayer.PlayFabMultiplayer.OnMatchmakingTicketStatusChanged -= _onTicketStatusChanged;
                PFMultiplayer.PlayFabMultiplayer.OnMatchmakingTicketCompleted -= _onTicketCompleted;
            }
            finally
            {
                EventsMarker.End();
            }

            _subscribed = false;
        }

        // The matchmaking feature drops each ticket that the stop reclaimed.
        // It must not throw, because the lobbies end after this call.
        [HotPath]
        private void TellMatchmakingStopped(KitResult runningEnd)
        {
            if (_matchmaking == null)
            {
                return;
            }

            try
            {
                _matchmaking.OnLibraryStopped(runningEnd);
            }
            catch (Exception exception)
            {
                _log.WriteException(LogLevel.Error, HandlerThrewMessage, exception);
            }
        }

        // Every failure of the SDK raises this event, also the failures
        // that a lobby event reports again. So it logs only at Info level.
        [HotPath]
        private void OnError(PFMultiplayer.PlayFabMultiplayerErrorArgs args)
        {
            _lastError = MultiplayerCalls.ReadErrorCode(args);
            KitResult failure = MultiplayerCalls.SdkFailure(_lastError);
            _log.Write(LogLevel.Info, SdkErrorMessage, in failure);
        }

        [HotPath]
        private void OnCreateAndJoinCompleted(PFMultiplayer.Lobby lobby, int result)
        {
            try
            {
                _lobbies.OnCreateAndJoinCompleted(lobby, result);
            }
            catch (Exception exception)
            {
                _log.WriteException(LogLevel.Error, HandlerThrewMessage, exception);
            }
        }

        [HotPath]
        private void OnJoinCompleted(PFMultiplayer.Lobby lobby, PF.PFEntityKey newMember, int result)
        {
            try
            {
                _lobbies.OnJoinCompleted(lobby, result);
            }
            catch (Exception exception)
            {
                _log.WriteException(LogLevel.Error, HandlerThrewMessage, exception);
            }
        }

        [HotPath]
        private void OnMemberAdded(PFMultiplayer.Lobby lobby, PF.PFEntityKey member)
        {
            try
            {
                _lobbies.OnMemberAdded(lobby, member);
            }
            catch (Exception exception)
            {
                _log.WriteException(LogLevel.Error, HandlerThrewMessage, exception);
            }
        }

        [HotPath]
        private void OnMemberRemoved(
            PFMultiplayer.Lobby lobby,
            PF.PFEntityKey member,
            PFMultiplayer.LobbyMemberRemovedReason reason)
        {
            try
            {
                _lobbies.OnMemberRemoved(lobby, member, reason);
            }
            catch (Exception exception)
            {
                _log.WriteException(LogLevel.Error, HandlerThrewMessage, exception);
            }
        }

        [HotPath]
        private void OnUpdated(
            PFMultiplayer.Lobby lobby,
            bool ownerUpdated,
            bool maxMembersUpdated,
            bool accessPolicyUpdated,
            bool membershipLockUpdated,
            IList<string> updatedSearchPropertyKeys,
            IList<string> updatedLobbyPropertyKeys,
            IList<PFMultiplayer.LobbyMemberUpdateSummary> memberUpdates)
        {
            try
            {
                var update = new SdkLobbyUpdate(
                    ownerUpdated,
                    maxMembersUpdated,
                    accessPolicyUpdated,
                    membershipLockUpdated,
                    updatedSearchPropertyKeys,
                    updatedLobbyPropertyKeys,
                    memberUpdates);
                _lobbies.OnUpdated(lobby, in update);
            }
            catch (Exception exception)
            {
                _log.WriteException(LogLevel.Error, HandlerThrewMessage, exception);
            }
        }

        [HotPath]
        private void OnPostUpdateCompleted(PFMultiplayer.Lobby lobby, PF.PFEntityKey localUser, int result)
        {
            try
            {
                _lobbies.OnPostUpdateCompleted(lobby, result);
            }
            catch (Exception exception)
            {
                _log.WriteException(LogLevel.Error, HandlerThrewMessage, exception);
            }
        }

        [HotPath]
        private void OnLeaveCompleted(PFMultiplayer.Lobby lobby, PF.PFEntityKey localUser)
        {
            try
            {
                _lobbies.OnLeaveCompleted(lobby);
            }
            catch (Exception exception)
            {
                _log.WriteException(LogLevel.Error, HandlerThrewMessage, exception);
            }
        }

        [HotPath]
        private void OnDisconnected(PFMultiplayer.Lobby lobby)
        {
            try
            {
                _lobbies.OnDisconnected(lobby);
            }
            catch (Exception exception)
            {
                _log.WriteException(LogLevel.Error, HandlerThrewMessage, exception);
            }
        }

        [HotPath]
        private void OnFindLobbiesCompleted(
            IList<PFMultiplayer.LobbySearchResult> searchResults,
            PF.PFEntityKey searchingEntity,
            int result)
        {
            try
            {
                _lobbies.OnFindLobbiesCompleted(searchResults, result);
            }
            catch (Exception exception)
            {
                _log.WriteException(LogLevel.Error, HandlerThrewMessage, exception);
            }
        }

        // The join of the lobby of a match ends as a join with a
        // connection string does, so the lobbies get it as such a join.
        [HotPath]
        private void OnJoinArrangedCompleted(PFMultiplayer.Lobby lobby, PF.PFEntityKey newMember, int result)
        {
            try
            {
                _lobbies.OnJoinCompleted(lobby, result);
            }
            catch (Exception exception)
            {
                _log.WriteException(LogLevel.Error, HandlerThrewMessage, exception);
            }
        }

        [HotPath]
        private void OnTicketStatusChanged(PFMultiplayer.MatchmakingTicket ticket)
        {
            try
            {
                _matchmaking?.OnTicketStatusChanged(ticket);
            }
            catch (Exception exception)
            {
                _log.WriteException(LogLevel.Error, HandlerThrewMessage, exception);
            }
        }

        [HotPath]
        private void OnTicketCompleted(PFMultiplayer.MatchmakingTicket ticket, int result)
        {
            try
            {
                _matchmaking?.OnTicketCompleted(ticket, result);
            }
            catch (Exception exception)
            {
                _log.WriteException(LogLevel.Error, HandlerThrewMessage, exception);
            }
        }
    }
}
