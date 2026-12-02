// The removal of the local user and the cleanup of Party.

using System;
using NetRumble.Adapters.PlayFab.Chat;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Networking
{
    public sealed partial class PartyOwner
    {
        [HotPath]
        private void OnDestroyLocalUserCompleted(PARTY_DESTROY_LOCAL_USER_COMPLETED_STATE_CHANGE completed)
        {
            if (completed.result != PARTY_STATE_CHANGE_RESULT.PARTY_STATE_CHANGE_RESULT_SUCCEEDED)
            {
                _log.Write(
                    LogLevel.Warning,
                    DestroyLocalUserFailedMessage,
                    FromStateChange(completed.result, completed.errorDetail));
            }

            _cleanupPending = true;
        }

        // Party removes the local user from every network and destroys its
        // chat control first (PartyManager::DestroyLocalUser in Party.h).
        [HotPath]
        private void StartRemoval()
        {
            EndChecks();
            _stepDeadline = _clock.Now + _settings.OperationTimeout;
            MoveTo(PartyOwnerState.RemovingLocalPlayer);
            uint error = PartyCalls.DestroyLocalUser(_party, _localUser);
            if (error != PartyCalls.Success)
            {
                _log.Write(
                    LogLevel.Warning,
                    DestroyLocalUserFailedMessage,
                    KitResult.PartyFailure(KitErrorCode.SdkError, error, false));
                _cleanupPending = true;
            }
        }

        [HotPath]
        private void FinishCleanup()
        {
            _cleanupPending = false;
            CleanUpParty();
            if (_state.Current == PartyOwnerState.ShuttingDown)
            {
                MoveTo(PartyOwnerState.ShutDown);
                return;
            }

            MoveTo(PartyOwnerState.NoLocalPlayer);
            CompleteOperation(ref _removeOperation, KitResult.Success);
        }

        [HotPath]
        private void CheckStepDeadline(MonotonicTime now)
        {
            if (now < _stepDeadline || _cleanupPending)
            {
                return;
            }

            PartyOwnerState state = _state.Current;
            if (state == PartyOwnerState.AddingLocalPlayer)
            {
                _log.Write(LogLevel.Warning, ChatControlTimedOutMessage);
                CompleteOperation(ref _addOperation, KitResult.Failure(KitErrorCode.TimedOut));
                StartRemoval();
            }
            else if (state == PartyOwnerState.RemovingLocalPlayer)
            {
                CleanUpLateRemoval();
            }
        }

        // Party did not remove the local user in time, so the owner cleans Party up at once, as the shutdown does.
        // An operation of the game that removes the local player ends with TimedOut.
        [HotPath]
        private void CleanUpLateRemoval()
        {
            _log.Write(LogLevel.Warning, RemovalTimedOutMessage);
            CleanUpParty();
            MoveTo(PartyOwnerState.NoLocalPlayer);
            CompleteOperation(ref _removeOperation, KitResult.Failure(KitErrorCode.TimedOut));
        }

        // Frees the custom contexts that the PlayFab adapter set in Party: those of the network,
        // through its reader, and those of the remote chat controls. Then it reclaims every Party
        // resource at once (PartyManager::Cleanup in Party.h). Every path cleans Party up here:
        // a removal, a restart, its time limit, a suspend and the shutdown. Party ends no object with a state
        // change after its cleanup, so the SDK would never free the GC handle of a context that is still set.
        [HotPath]
        private void CleanUpParty()
        {
            EndChecks();
            KitResult cleaned = KitResult.Success;
            if (_party is not null)
            {
                if (_network is not null)
                {
                    _network.OnPartyCleaningUp();
                }

                if (_chat is not null)
                {
                    _chat.OnPartyCleaningUp();
                }

                if (_contextsTrusted)
                {
                    for (int index = 0; index < _players.Count; index++)
                    {
                        ReleaseContext(_players.At(index));
                    }
                }

                uint error = PartyCalls.Cleanup(_party);
                if (error != PartyCalls.Success)
                {
                    cleaned = KitResult.PartyFailure(KitErrorCode.SdkError, error, false);
                    _log.Write(LogLevel.Warning, CleanupFailedMessage, in cleaned);
                }
            }

            _players.Clear();
            _party = null;
            _localUser = null;
            _localChatControl = null;
            _voiceInputDeviceState = default;
            _voiceOutputDeviceState = default;
            _voiceInputStateObserved = false;
            _voiceOutputStateObserved = false;
            _contextsTrusted = true;
            GC.KeepAlive(_entity);
            _entity = null;
            NoteRestartStop(cleaned);
        }

        // The first cleanup after the start of a restart of the
        // multiplayer services is the stop of Party for that restart.
        [HotPath]
        private void NoteRestartStop(KitResult cleaned)
        {
            if (_restartHold && !_restartStopped)
            {
                _restartStopped = true;
                _restartResult = cleaned;
            }
        }

        // The SDK frees the GC handle of the old context when the context changes.
        [HotPath]
        private void ReleaseContext(RemoteChatPlayer player)
        {
            uint error = PartyCalls.SetCustomContext(player.ChatControl, null);
            if (error != PartyCalls.Success)
            {
                _log.Write(
                    LogLevel.Warning,
                    ContextFailedMessage,
                    KitResult.PartyFailure(KitErrorCode.SdkError, error, false));
            }
        }

        [HotPath]
        private void EndChecks()
        {
            if (_policy is not null)
            {
                _policy.End();
                _policy = null;
            }
        }
    }
}
