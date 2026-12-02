// The leave and the end of a network. Each network ends once, with one reason.

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Networking
{
    public sealed partial class PartyNetwork
    {
        // Starts to leave the network that runs, and waits for nothing. When Party refuses the leave,
        // the pump ends the network next. It raises no event, so the suspend step can use it.
        [HotPath]
        private void StartLeave(NetworkEndReason reason, in KitResult startResult)
        {
            PartyNetworkState state = _state.Current;
            if (state != PartyNetworkState.Connecting && state != PartyNetworkState.Connected)
            {
                return;
            }

            ChooseEnd(reason, startResult);
            _leaveDeadline = _clock.Now + _settings.OperationTimeout;
            MoveTo(PartyNetworkState.Leaving);
            if (!IsSessionAlive())
            {
                // The Party owner cleaned Party up, so the network's handle is gone.
                // The pump ends the network without Party.
                _endsAtNextPump = true;
                _leaveDeadline = _clock.Now;
                return;
            }

            uint error = PartyNetworkCalls.LeaveNetwork(_network);
            if (error != PartyCalls.Success)
            {
                _log.Write(
                    LogLevel.Warning,
                    LeaveFailedMessage,
                    KitResult.PartyFailure(KitErrorCode.SdkError, error, false));
                _endsAtNextPump = true;
                _leaveDeadline = _clock.Now;
            }
        }

        // Ends the network for the game: the operations get their results, the PlayFab adapter forgets the network, and
        // the listeners hear why it ended. The event comes last, so a listener may create or join the next network at
        // once.
        [HotPath]
        private void EndNetwork(NetworkEndReason reason, in KitResult startResult)
        {
            ChooseEnd(reason, startResult);
            NetworkEndReason ended = _endReason;
            KitResult partyFailure = _hasPartyEndFailure ? _partyEndFailure : KitResult.Success;
            if (_leaveOperation != default)
            {
                _ = _operations.Complete(_leaveOperation, KitResult.Success);
                _leaveOperation = default;
            }

            if (IsSessionAlive())
            {
                ClearTag();
            }

            long dropped = _droppedMessages - _droppedAtStart;
            ForgetNetwork();
            _log.Write(LogLevel.Info, NetworkEndedMessage, (long)ended);
            if (dropped > 0)
            {
                _log.Write(LogLevel.Info, DropCountMessage, dropped);
            }

            if (_shuttingDown)
            {
                FinishShutdown();
                return;
            }

            MoveTo(PartyNetworkState.NoNetwork);
            _listeners.Raise(new NetworkEndedEvent(ended, in partyFailure));
        }

        // Drops every reference to the network and its endpoints.
        // Party's handles stay valid only until Party destroys them.
        [HotPath]
        private void ForgetNetwork()
        {
            _players.Clear();
            _network = null;
            _tag = null;
            _sessionLocalUser = null;
            _localEndpoint = null;
            _descriptor = default;
            _localPeerId = NoPeerId;
            _startOperation = default;
            _leaveOperation = default;
            _endChosen = false;
            _hasPartyEndFailure = false;
            _partyEndFailure = default;
            _endsAtNextPump = false;
            _connectivity = ConnectivityStatus.Unknown;
            _offline = false;
            _dropLogged = false;
            _claimFailureLogged = false;
        }

        // The SDK keeps the custom context alive with a GC handle, and it frees the handle when the context changes.
        [HotPath]
        private void ClearTag()
        {
            uint error = PartyNetworkCalls.SetCustomContext(_network, null);
            if (error != PartyCalls.Success)
            {
                _log.Write(
                    LogLevel.Warning,
                    ContextFailedMessage,
                    KitResult.PartyFailure(KitErrorCode.SdkError, error, false));
            }
        }

        // The Party owner cleans Party up right after this call: at a removal, a restart, its time limit, a suspend
        // or the shutdown. Party ends the network without a state change then, so the network clears its custom
        // context now, while the handle is still valid. The network ends later, in its pump, without a call to Party.
        [HotPath]
        internal void ReleasePartyContexts()
        {
            if (_network is not null && IsSessionAlive())
            {
                ClearTag();
            }
        }

        // True while the Party owner has the local user with which the network started. After the owner's cleanup,
        // every Party handle of the network is gone, so the network must not call Party with them.
        [HotPath]
        private bool IsSessionAlive() => _sessionLocalUser is not null
            && ReferenceEquals(_owner.LocalUser, _sessionLocalUser);

        // True for the network that runs. The SDK gives a new wrapper of
        // the network in each state change, so the tag tells it apart.
        [HotPath]
        private bool IsOurs(PARTY_NETWORK_HANDLE network)
        {
            if (network is null)
            {
                return false;
            }

            uint error = PartyNetworkCalls.GetCustomContext(network, out object context);
            return error == PartyCalls.Success && context is not null && ReferenceEquals(context, _tag);
        }

        private void FinishShutdown()
        {
            _owner.DetachNetwork(_stateChanges);
            FreeSendBuffer();
            MoveTo(PartyNetworkState.ShutDown);
        }

        private void FreeSendBuffer()
        {
            if (_sendBufferPin.IsAllocated)
            {
                _sendBufferPin.Free();
            }

            _sendBufferAddress = IntPtr.Zero;
        }

        [HotPath]
        private void MoveTo(PartyNetworkState next)
        {
            KitResult moved = _state.MoveTo(next);
            if (moved.Failed)
            {
                _log.Write(LogLevel.Error, StateChangeRefusedMessage, (long)next);
            }
        }

        // Starts the leave as StartLeave does, and ends the network for the game in the next pump, without a wait for
        // Party. The suspend step and a lost connection use it: no message in flight can reach the other players then,
        // so the game gets a prompt end. Party goes on with the leave, and the network ignores its later state changes.
        [HotPath]
        private void DropNetwork(NetworkEndReason reason, in KitResult startResult)
        {
            StartLeave(reason, startResult);
            if (_state.Current == PartyNetworkState.Leaving)
            {
                _endsAtNextPump = true;
                _leaveDeadline = _clock.Now;
            }
        }
    }
}
