#nullable enable

using System;
using NetRumble.Core.Diagnostics;
using NetRumble.Core.Net.Wire;

namespace NetRumble.Core.Net
{
    /// <summary>
    /// The world's link to the online match network. The host's world sends its messages
    /// through it, and a client's world receives the host's world messages from it.
    /// </summary>
    /// <remarks>
    /// Only the online match network has one; an offline match has no world replication at
    /// all. Every member is internal: only the world and the match network use it.
    /// </remarks>
    public sealed class WorldChannel
    {
        private readonly MatchMessenger _messenger;
        private readonly IMatchDiagnostics _diagnostics;
        private World? _world;

        internal WorldChannel(MatchMessenger messenger, IMatchDiagnostics diagnostics)
        {
            _messenger = messenger;
            _diagnostics = diagnostics;
        }

        internal int LocalPeerId => _messenger.LocalPeerId;

        internal void Attach(World world) => _world = world;

        internal void Detach(World world)
        {
            if (ReferenceEquals(_world, world))
            {
                _world = null;
            }
        }

        internal MessageWriter Begin(MessageType type) => _messenger.Begin(type);

        internal void SendToPlayers(ref MessageWriter writer) => _messenger.SendToPlayers(ref writer);

        internal void SendToHost(ref MessageWriter writer) => _messenger.SendToHost(ref writer);

        /// <summary>
        /// Hands a world message that passed the gate to the attached world. A message for
        /// no world, or one that the world finds malformed, is reported and dropped.
        /// </summary>
        internal void Deliver(MessageType type, int senderPeerId, ReadOnlySpan<byte> payload)
        {
            if (_world is null)
            {
                _diagnostics.MessageDropped(type, senderPeerId, MessageDropReason.NoWorld);
                return;
            }

            if (!_world.ReceiveWorldMessage(type, payload))
            {
                _diagnostics.MessageDropped(type, senderPeerId, MessageDropReason.Malformed);
            }
        }

        /// <summary>Reports a world message that the world sent without some of its items.</summary>
        internal void ReportTrimmed(MessageType type, int itemsLeftOut)
            => _diagnostics.MessageTrimmed(type, itemsLeftOut);
    }
}
