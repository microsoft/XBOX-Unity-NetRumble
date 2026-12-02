#nullable enable

using System;
using NetRumble.Core.Diagnostics;
using NetRumble.Core.Net.Wire;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Net
{
    /// <summary>
    /// Builds and sends NetRumble messages over the transport.
    /// </summary>
    /// <remarks>
    /// <para>
    /// One send buffer serves every message, because the game rules are single threaded and
    /// the transport copies the bytes before <see cref="IMatchTransport.Send"/> returns.
    /// Build and send one message at a time: <see cref="Begin"/> starts a new message in the
    /// same buffer.
    /// </para>
    /// <para>
    /// The delivery of each message comes from <see cref="MessageRules"/>, so no send site
    /// can choose the wrong one. A message that does not fit is reported and not sent.
    /// </para>
    /// </remarks>
    internal sealed class MatchMessenger
    {
        private readonly IMatchTransport _transport;
        private readonly PlayerRoster _roster;
        private readonly IMatchDiagnostics _diagnostics;
        private readonly byte[] _buffer = new byte[NetProtocol.MaxMessageBytes];
        private readonly int[] _targets = new int[NetProtocol.MaxPlayers];

        public MatchMessenger(IMatchTransport transport, PlayerRoster roster, IMatchDiagnostics diagnostics)
        {
            _transport = transport;
            _roster = roster;
            _diagnostics = diagnostics;
        }

        public int LocalPeerId => _transport.LocalPeerId;

        /// <summary>Starts a message in the shared send buffer.</summary>
        public MessageWriter Begin(MessageType type) => new MessageWriter(_buffer, type);

        public void SendToHost(ref MessageWriter writer) => SendTo(MatchTransport.HostPeerId, ref writer);

        public void SendTo(int peerId, ref MessageWriter writer)
        {
            if (!TryFinish(ref writer, out var message))
            {
                return;
            }

            _targets[0] = peerId;
            var delivery = MessageRules.For(writer.Type).Delivery;
            _transport.Send(new ReadOnlySpan<int>(_targets, 0, 1), message, delivery);
            _diagnostics.MessageSent(writer.Type, delivery);
        }

        /// <summary>
        /// Host: sends to every player that the host admitted, and to nobody else. A peer
        /// still waiting for admission, or one the host refused, gets none of these. This is
        /// the rule of Godot NetRumble's protocol reference
        /// (https://github.com/microsoft/XBOX-Godot-NetRumble/blob/6db9e8e/docs/protocol.md).
        /// </summary>
        public void SendToPlayers(ref MessageWriter writer)
        {
            if (!TryFinish(ref writer, out var message))
            {
                return;
            }

            var count = 0;

            foreach (var player in _roster)
            {
                if (player.PeerId != LocalPeerId && player.PeerId > 0 && count < _targets.Length)
                {
                    _targets[count++] = player.PeerId;
                }
            }

            if (count > 0)
            {
                var delivery = MessageRules.For(writer.Type).Delivery;
                _transport.Send(new ReadOnlySpan<int>(_targets, 0, count), message, delivery);
                _diagnostics.MessageSent(writer.Type, delivery);
            }
        }

        private bool TryFinish(ref MessageWriter writer, out ReadOnlySpan<byte> message)
        {
            if (writer.Overflowed)
            {
                _diagnostics.MessageTooLarge(writer.Type);
                message = default;
                return false;
            }

            message = writer.Finish();
            return true;
        }
    }
}
