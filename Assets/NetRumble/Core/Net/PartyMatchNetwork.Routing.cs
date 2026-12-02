// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Net/PartyMatchNetwork.cs at ff49202 (MIT).
// Ported from Godot NetRumble net_manager.gd.
#nullable enable

using System;
using NetRumble.Core.Net.Wire;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Net
{
    public sealed partial class PartyMatchNetwork
    {
        private void OnMessageReceived(int senderPeerId, ReadOnlySpan<byte> message)
        {
            if (_disposed)
            {
                return;
            }

            var view = new GateView(IsHost, _players.Contains(senderPeerId));

            if (!MessageGate.TryAccept(message, senderPeerId, view, out var inbound, out var type, out var failure))
            {
                _diagnostics.MessageDropped(type, senderPeerId, failure);
                return;
            }

            _diagnostics.MessageReceived(type);

            var handled = inbound.IsOtherVersion
                ? HandleOtherVersion(senderPeerId, inbound)
                : Route(senderPeerId, inbound);

            if (!handled)
            {
                _diagnostics.MessageDropped(type, senderPeerId, MessageDropReason.Malformed);
            }
        }

        /// <summary>
        /// Host: greets a new peer with the game mode and an identity request, or refuses it
        /// at once while the session takes nobody, as Godot does.
        /// </summary>
        private void OnPeerJoined(int peerId)
        {
            _diagnostics.PeerConnectionChanged(peerId, true);

            if (_disposed || !IsHost || peerId == LocalPeerId)
            {
                return;
            }

            if (!_acceptingJoins)
            {
                Refuse(peerId, JoinRefusalReason.MatchInProgress);
                return;
            }

            SendGameModeTo(peerId);
            SendTo(peerId, MessageType.RequestIdentity);
        }

        /// <summary>
        /// Takes a departed player off the roster at once. The host tells everyone; a
        /// client hears of other departures from the host, and of the host's own from the
        /// transport.
        /// </summary>
        private void OnPeerLeft(int peerId)
        {
            _diagnostics.PeerConnectionChanged(peerId, false);
            _waitingPeers.Remove(peerId);

            if (_disposed || !RemovePlayer(peerId) || !IsHost)
            {
                return;
            }

            var writer = _messenger.Begin(MessageType.PlayerLeft);
            writer.WriteInt(peerId);
            _messenger.SendToPlayers(ref writer);
        }

        private void OnNetworkLost(ConnectionEnd end)
        {
            if (_disposed || _connectionLost)
            {
                return;
            }

            _connectionLost = true;
            ConnectionLost?.Invoke(end);
        }

        // --- Routing ------------------------------------------------------------

        private bool Route(int senderPeerId, InboundMessage inbound)
        {
            switch (MessageRules.For(inbound.Type).Route)
            {
                case MessageRoute.GroupFlow:
                    GroupFlow.Receive(inbound.Type, senderPeerId, inbound.Payload);
                    return true;

                case MessageRoute.World:
                    WorldChannel!.Deliver(inbound.Type, senderPeerId, inbound.Payload);
                    return true;

                default:
                    return HandleSessionMessage(inbound.Type, senderPeerId, inbound.Payload);
            }
        }

        /// <summary>
        /// Handles one of the frozen messages from a peer on another protocol version: the
        /// host's identity request or refusal on a client, or a newcomer's identity on the
        /// host. The newcomer is refused with a reason that it can read.
        /// </summary>
        private bool HandleOtherVersion(int senderPeerId, InboundMessage inbound)
        {
            switch (inbound.Type)
            {
                case MessageType.SubmitIdentity:
                    Refuse(senderPeerId, JoinRefusalReason.ProtocolMismatch);
                    return true;

                case MessageType.RequestIdentity:
                    return inbound.Payload.IsEmpty && SendIdentity();

                default:
                    return ReceiveOtherVersionRefusal(inbound);
            }
        }

        private bool HandleSessionMessage(MessageType type, int senderPeerId, ReadOnlySpan<byte> payload)
        {
            var reader = new MessageReader(payload);

            return type switch
            {
                MessageType.RequestIdentity => SendIdentity(),
                MessageType.SubmitIdentity => AdmitIdentity(senderPeerId, ref reader),
                MessageType.RosterEntry => ReceiveRosterEntry(ref reader),
                MessageType.PlayerLeft => ReceivePlayerLeft(ref reader),
                MessageType.SubmitReady => ReceiveSubmitReady(senderPeerId, ref reader),
                MessageType.SubmitAppearance => ReceiveSubmitAppearance(senderPeerId, ref reader),
                MessageType.SubmitLoaded => ReceiveSubmitLoaded(senderPeerId),
                MessageType.GameMode => ReceiveGameMode(ref reader),
                MessageType.JoinRefused => ReceiveJoinRefused(ref reader),
                MessageType.JoinAccepted => ReceiveJoinAccepted(),
                MessageType.JoinAdmission => ReceiveJoinAdmission(ref reader),
                MessageType.ReadyState => ReceiveReadyState(ref reader),
                MessageType.Appearance => ReceiveAppearance(ref reader),
                MessageType.PlayerLoaded => ReceivePlayerLoaded(ref reader),
                MessageType.MatchState => ReceiveMatchState(ref reader),
                MessageType.Countdown => ReceiveCountdown(ref reader),
                MessageType.MatchClock => ReceiveMatchClock(ref reader),
                MessageType.ScoreUpdated => ReceiveScoreUpdated(ref reader),
                MessageType.MatchCompleted => ReceiveMatchCompleted(ref reader),
                MessageType.MatchCanceled => ReceiveMatchCanceled(),
                MessageType.MatchReset => ReceiveMatchReset(),
                MessageType.ShipInput => ReceiveShipInput(senderPeerId, ref reader),
                _ => false,
            };
        }
    }
}
