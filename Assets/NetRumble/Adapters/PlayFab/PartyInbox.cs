// Keeps the messages of the PlayFab adapter's Party network from the PlayFab adapter's pump until the match transport
// raises them.
#nullable enable

using System;
using System.Buffers.Binary;
using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Platform.Networking;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// NetRumble's receiver of the messages of the PlayFab adapter's Party network (<see
    /// cref="IPartyMessageReceiver"/>). It keeps a copy of each message from the PlayFab adapter's pump until the match
    /// transport raises it from its own update.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The start-up makes one inbox, and gives it to <see cref="PartyNetwork.Create"/>
    /// and to <see cref="PlayFabPartyNetworks"/>. The inbox keeps the
    /// messages in one buffer of a fixed size, so a message makes no garbage.
    /// </para>
    /// <para>
    /// <b>Senders.</b> While a network runs, the inbox keeps the messages of the peers that the match reads, with their
    /// peer IDs of the match. It takes and drops at once a message of any other sender: on a guest, a player who is not
    /// the host; on the host, a player whom the host removed; and every player once the network's leave has started.
    /// </para>
    /// <para>
    /// <b>A full buffer.</b> A best-effort message takes room only in the first half of the buffer,
    /// so the second half stays for the reliable messages. A message that finds no room is refused:
    /// the PlayFab adapter then drops a best-effort message and counts it, and it ends the network for
    /// a reliable one, with the reason <see cref="NetworkEndReason.ReliableMessageRefused"/>.
    /// So the inbox never drops a reliable message of the match without a word.
    /// </para>
    /// <para>Use it on the main thread only. The PlayFab adapter calls it during its pump.</para>
    /// </remarks>
    public sealed class PartyInbox : IPartyMessageReceiver
    {
        // Each message starts with its sender's peer ID of the match (4 bytes) and its length (2 bytes).
        private const int EntryHeaderBytes = sizeof(int) + sizeof(ushort);

        // Room for eight of the largest messages.
        // A frame of a match brings far less: a world snapshot has about 3,000 bytes.
        private const int CapacityBytes = 8 * (EntryHeaderBytes + MatchTransport.MaxMessageBytes);

        // A best-effort message takes room only below this mark.
        private const int BestEffortLimitBytes = CapacityBytes / 2;

        private readonly byte[] _buffer = new byte[CapacityBytes];
        private IPartySenders? _senders;
        private int _start;
        private int _end;

        /// <summary>True when the inbox holds no message.</summary>
        internal bool IsEmpty => _start == _end;

        /// <inheritdoc />
        bool IPartyMessageReceiver.TryReceive(in PartyMessage message)
        {
            // No network of the adapter runs, so nothing would read the message.
            if (_senders is null)
            {
                return false;
            }

            if (!_senders.TryMap(message.Sender, out var peerId))
            {
                return true;
            }

            return TryAdd(peerId, message.Bytes, message.IsReliable ? CapacityBytes : BestEffortLimitBytes);
        }

        /// <summary>
        /// Starts to keep the messages of a new network, whose senders <paramref name="senders"/> maps.
        /// </summary>
        internal void Open(IPartySenders senders)
        {
            Clear();
            _senders = senders;
        }

        /// <summary>Stops to keep the messages of the network of <paramref name="senders"/>, and drops them.</summary>
        internal void Close(IPartySenders senders)
        {
            if (_senders == senders)
            {
                Clear();
                _senders = null;
            }
        }

        /// <summary>Drops every message that the inbox holds.</summary>
        internal void Clear()
        {
            _start = 0;
            _end = 0;
        }

        /// <summary>Moves the oldest message to <paramref name="destination"/>, and returns its length.</summary>
        internal int TakeFirst(Span<byte> destination, out int peerId)
        {
            peerId = BinaryPrimitives.ReadInt32LittleEndian(_buffer.AsSpan(_start));
            int length = BinaryPrimitives.ReadUInt16LittleEndian(_buffer.AsSpan(_start + sizeof(int)));
            _buffer.AsSpan(_start + EntryHeaderBytes, length).CopyTo(destination);
            _start += EntryHeaderBytes + length;

            if (_start == _end)
            {
                Clear();
            }

            return length;
        }

        /// <summary>Drops every message of one peer, and keeps the order of the others.</summary>
        internal void RemovePeer(int peerId)
        {
            var write = 0;
            var read = _start;

            while (read < _end)
            {
                var entryPeerId = BinaryPrimitives.ReadInt32LittleEndian(_buffer.AsSpan(read));
                var size =
                    EntryHeaderBytes + BinaryPrimitives.ReadUInt16LittleEndian(_buffer.AsSpan(read + sizeof(int)));

                if (entryPeerId != peerId)
                {
                    Array.Copy(_buffer, read, _buffer, write, size);
                    write += size;
                }

                read += size;
            }

            _start = 0;
            _end = write;
        }

        // Keeps a copy of one message below the mark of its kind. Fails when the buffer has no room there.
        private bool TryAdd(int peerId, ReadOnlySpan<byte> message, int limit)
        {
            if (message.IsEmpty || message.Length > MatchTransport.MaxMessageBytes)
            {
                return false;
            }

            var size = EntryHeaderBytes + message.Length;

            if (_end + size > limit && _start > 0)
            {
                Compact();
            }

            if (_end + size > limit)
            {
                return false;
            }

            BinaryPrimitives.WriteInt32LittleEndian(_buffer.AsSpan(_end), peerId);
            BinaryPrimitives.WriteUInt16LittleEndian(_buffer.AsSpan(_end + sizeof(int)), (ushort)message.Length);
            message.CopyTo(_buffer.AsSpan(_end + EntryHeaderBytes));
            _end += size;
            return true;
        }

        private void Compact()
        {
            var length = _end - _start;
            Array.Copy(_buffer, _start, _buffer, 0, length);
            _start = 0;
            _end = length;
        }
    }

    /// <summary>The senders of one network whose messages the match reads, with their peer IDs of the match.</summary>
    internal interface IPartySenders
    {
        /// <summary>
        /// Gives the peer ID of the match for <paramref name="sender"/>. False for a sender whose
        /// messages the match does not read. The PlayFab adapter calls it during its pump, so it must not throw.
        /// </summary>
        bool TryMap(in NetworkPlayer sender, out int peerId);
    }
}
