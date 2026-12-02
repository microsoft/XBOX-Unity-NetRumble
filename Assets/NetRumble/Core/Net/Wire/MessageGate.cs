#nullable enable

using System;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Net.Wire
{
    /// <summary>What the gate needs to know about the session when a message arrives.</summary>
    internal readonly struct GateView
    {
        public GateView(bool localIsHost, bool senderIsAdmitted)
        {
            LocalIsHost = localIsHost;
            SenderIsAdmitted = senderIsAdmitted;
        }

        /// <summary>True on the host.</summary>
        public bool LocalIsHost { get; }

        /// <summary>True when the sender is on the host's roster.</summary>
        public bool SenderIsAdmitted { get; }
    }

    /// <summary>A message that passed the gate, with its payload still to decode.</summary>
    internal readonly ref struct InboundMessage
    {
        public InboundMessage(MessageType type, ReadOnlySpan<byte> payload, ushort version)
        {
            Type = type;
            Payload = payload;
            Version = version;
        }

        public MessageType Type { get; }

        public ReadOnlySpan<byte> Payload { get; }

        /// <summary>The sender's protocol version.</summary>
        public ushort Version { get; }

        /// <summary>
        /// True for a frozen message from a peer on another protocol version. Only the
        /// frozen part of its payload may be read.
        /// </summary>
        public bool IsOtherVersion => Version != NetProtocol.WireVersion;
    }

    /// <summary>
    /// The checks that every received message passes before the game rules see it, in this
    /// order: the header, the type, the version, the sender, the roster, and the
    /// payload length. The decoder then checks each field.
    /// </summary>
    internal static class MessageGate
    {
        public static bool TryAccept(
            ReadOnlySpan<byte> message,
            int senderPeerId,
            GateView view,
            out InboundMessage inbound,
            out MessageType type,
            out MessageDropReason failure)
        {
            inbound = default;
            type = MessageType.None;

            if (!MessageHeader.TryRead(message, out var version, out var rawType, out var payload, out failure))
            {
                return false;
            }

            if (!MessageRules.TryGet(rawType, out type, out var rule))
            {
                type = MessageType.None;
                failure = MessageDropReason.UnknownType;
                return false;
            }

            var fromHost = senderPeerId == MatchTransport.HostPeerId;

            if (version != NetProtocol.WireVersion)
            {
                // Three frozen messages cross versions, so a mismatch ends with a reason on
                // both sides: the host's identity request reaches a newcomer, the newcomer's
                // identity reaches the host, and the host's refusal reaches the newcomer.
                var frozenRequest = type == MessageType.RequestIdentity && !view.LocalIsHost && fromHost;
                var frozenIdentity =
                    type == MessageType.SubmitIdentity && view.LocalIsHost && !fromHost && !view.SenderIsAdmitted;
                var frozenRefusal = type == MessageType.JoinRefused && !view.LocalIsHost && fromHost;

                if (!frozenRequest && !frozenIdentity && !frozenRefusal)
                {
                    failure = MessageDropReason.WrongVersion;
                    return false;
                }

                inbound = new InboundMessage(type, payload, version);
                return true;
            }

            var senderAllowed = rule.Sender == MessageSender.Host
                ? !view.LocalIsHost && fromHost
                : view.LocalIsHost && !fromHost;

            if (!senderAllowed)
            {
                failure = MessageDropReason.WrongSender;
                return false;
            }

            if (rule.Sender == MessageSender.Player && type != MessageType.SubmitIdentity && !view.SenderIsAdmitted)
            {
                failure = MessageDropReason.NotAdmitted;
                return false;
            }

            if (!rule.AllowsPayloadLength(payload.Length))
            {
                failure = MessageDropReason.WrongLength;
                return false;
            }

            inbound = new InboundMessage(type, payload, version);
            return true;
        }
    }
}
