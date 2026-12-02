// The messages that arrive in the network, and the Xbox user ID claims among them.

using System;
using System.Runtime.InteropServices;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Networking
{
    public sealed partial class PartyNetwork
    {
        // Reads each message from Party's buffer while the owner processes it, and copies it once into the reused
        // receive buffer. The sender is the endpoint that Party authenticated, never an ID that the message states.
        [HotPath]
        private void OnMessageReceived(PARTY_ENDPOINT_MESSAGE_RECEIVED_STATE_CHANGE received)
        {
            if (_state.Current != PartyNetworkState.Connected || !IsOurs(received.network))
            {
                return;
            }

            bool reliable = (received.options
                & PARTY_MESSAGE_RECEIVED_OPTIONS.PARTY_MESSAGE_RECEIVED_OPTIONS_GUARANTEED_DELIVERY)
                != 0;
            uint error = PartyNetworkCalls.GetUniqueIdentifier(received.senderEndpoint, out ushort senderPeerId);
            RemoteNetworkPlayer sender = error == PartyCalls.Success ? _players.Find(senderPeerId) : null;
            if (sender is null)
            {
                Drop(reliable, UnknownSenderMessage);
                return;
            }

            uint size = received.messageSize;
            if (size <= NetworkMessageFrame.HeaderBytes || size > (uint)_receiveBuffer.Length)
            {
                Drop(reliable, MessageSizeMessage);
                return;
            }

            int length = (int)size;
            Marshal.Copy(received.messageBuffer, _receiveBuffer, 0, length);
            byte kind = _receiveBuffer[0];
            if (kind == NetworkMessageFrame.XboxIdClaim)
            {
                ReceiveClaim(sender, length, reliable);
                return;
            }

            if (kind != NetworkMessageFrame.GameMessage)
            {
                Drop(reliable, UnreadableMessage);
                return;
            }

            var message = new PartyMessage(
                sender.ToNetworkPlayer(),
                PartyNetworkCalls.FromReceivedOptions(received.options),
                new ReadOnlySpan<byte>(
                    _receiveBuffer,
                    NetworkMessageFrame.HeaderBytes,
                    length - NetworkMessageFrame.HeaderBytes));
            if (!Deliver(in message))
            {
                Drop(reliable, MessageRefusedMessage);
            }
        }

        // Gives another player's Xbox user ID claim to the Party owner, which checks it before the chat rules trust it.
        [HotPath]
        private void ReceiveClaim(RemoteNetworkPlayer sender, int length, bool reliable)
        {
            if (!NetworkMessageFrame.TryReadXboxIdClaim(_receiveBuffer, length, out XboxUserId claimed))
            {
                Drop(reliable, ClaimUnreadableMessage);
                return;
            }

            _ = _owner.ReceiveXboxIdClaim(sender.Entity, claimed);
        }

        // Calls the game's receiver. The receiver is game code, so an exception
        // becomes fixed text with its HRESULT, and the message counts as refused.
        [HotPath]
        private bool Deliver(in PartyMessage message)
        {
            try
            {
                return _receiver.TryReceive(in message);
            }
            catch (Exception exception)
            {
                _receiverThrows.Report(ReceiverThrewMessage, exception);
                return false;
            }
        }

        // A reliable message that cannot reach the game ends the network, because the PlayFab adapter never drops one
        // without a word. A best-effort message is counted, and the first drop of each network is logged.
        [HotPath]
        private void Drop(bool reliable, string cause)
        {
            if (reliable)
            {
                if (_state.Current == PartyNetworkState.Connected)
                {
                    _log.Write(LogLevel.Error, cause);
                    _log.Write(LogLevel.Error, ReliableRefusedMessage);
                    StartLeave(NetworkEndReason.ReliableMessageRefused, KitResult.Success);
                }

                return;
            }

            _droppedMessages++;
            if (!_dropLogged)
            {
                _dropLogged = true;
                _log.Write(LogLevel.Warning, cause);
                _log.Write(LogLevel.Warning, FirstDropMessage);
            }
        }
    }
}
