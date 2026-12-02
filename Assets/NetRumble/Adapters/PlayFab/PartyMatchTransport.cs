// NetRumble's match network over one network of the PlayFab adapter's Party: the peers, and the bytes to and from them.
// Ported from Godot NetRumble net_manager.gd and protocol.md.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// NetRumble's match network (<see cref="IMatchTransport"/>) over one network of the PlayFab adapter's Party.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Peer IDs.</b> The host is <see cref="MatchTransport.HostPeerId"/> on every device. Every other player has
    /// the PlayFab adapter's peer ID plus <see cref="FirstGuestPeerId"/>, so the ID is the same on every device and is
    /// never the host's. On a guest, the host is the player of the lobby's owner, whom the join pinned. A guest shows
    /// only the host, and it drops the messages of the other guests, because the match sends nothing between guests.
    /// </para>
    /// <para>
    /// <b>Keys.</b> The transport knows the key of every player in the network,
    /// from the entity that Party authenticated for the player's endpoint, also on a guest for each
    /// other guest that the match does not show. So each device names every player of the host's roster
    /// for itself (<see cref="TryGetKey"/>), and never takes a player's identity from a message.
    /// </para>
    /// <para>
    /// <b>Deliveries.</b> <see cref="MessageDelivery.Reliable"/> goes as the PlayFab
    /// adapter's reliable and sequenced delivery. The other two keep their names.
    /// </para>
    /// <para>
    /// <b>Events.</b> The PlayFab adapter reports the players and the messages during its pump.
    /// The transport keeps them, and raises them from the update of <see cref="PlayFabPartyNetworks"/>,
    /// in this order: the players who joined, the messages, the players who left, and the loss.
    /// While nothing reads <see cref="MessageReceived"/>, the messages wait in the inbox.
    /// </para>
    /// <para>
    /// <b>The end.</b> The transport works from the Ok answer of its request until the network's leave starts,
    /// or until it raises <see cref="NetworkLost"/>. The PlayFab adapter reports no departure when a network ends,
    /// so the transport raises <see cref="PeerLeft"/> for each peer first. On a guest,
    /// the host's departure ends the match: Party's network is a mesh, so it goes on without the host.
    /// </para>
    /// <para>
    /// <b>A removed peer.</b> The PlayFab adapter cannot take another player out of a network. So
    /// <see cref="DisconnectPeer"/> removes the peer on this device only: the transport sends nothing more to it, drops
    /// its messages, and raises <see cref="PeerLeft"/>. The refused player leaves by itself after the host's refusal.
    /// </para>
    /// </remarks>
    internal sealed class PartyMatchTransport : IMatchTransport, IPartySenders
    {
        /// <summary>
        /// A guest's peer ID is the PlayFab adapter's peer ID plus this value, so no guest gets the host's ID.
        /// </summary>
        internal const int FirstGuestPeerId = MatchTransport.HostPeerId + 1;

        private const string HostLeftDetail = "The host's player left the Party network.";
        private const string HostRefusedDetail = "Party refused a reliable message to the host.";
        private const string TooManyPeersDetail = "The Party network reported more players than it holds.";

        // The pump adds peers and events with no garbage, so their arrays hold the most players of a network.
        private const int MaxPeers = PartyNetworkSettings.MaxPlayersLimit;

        private readonly IPartyPeerSender _kit;
        private readonly PartyInbox _inbox;
        private readonly EntityId _host;
        private readonly PlayerKey _localPlayer;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private readonly Peer[] _peers = new Peer[MaxPeers];
        private readonly int[] _joined = new int[MaxPeers];
        private readonly int[] _raisingJoins = new int[MaxPeers];
        // The departures since the last update, and the peers that a handler removes while the update raises events.
        private readonly int[] _left = new int[2 * MaxPeers];
        private readonly byte[] _message = new byte[MatchTransport.MaxMessageBytes];
        private int _peerCount;
        private int _joinedCount;
        private int _leftCount;
        private ConnectionEnd _loss;
        private bool _hasLoss;
        private bool _lossRaised;
        private bool _handedOut;
        private bool _stopped;
        private bool _networkEnded;

        /// <param name="kit">The send of the PlayFab adapter's Party network.</param>
        /// <param name="inbox">The inbox of the PlayFab adapter's Party network.</param>
        /// <param name="isHost">True when this device makes the network.</param>
        /// <param name="host">On a guest, the entity of the lobby's owner, whom the join pinned as the host.</param>
        /// <param name="localPlayer">The key of the local player.</param>
        public PartyMatchTransport(
            IPartyPeerSender kit,
            PartyInbox inbox,
            bool isHost,
            in EntityId host,
            PlayerKey localPlayer)
        {
            _kit = kit;
            _inbox = inbox;
            IsHost = isHost;
            _host = host;
            _localPlayer = localPlayer;

            for (var index = 0; index < _peers.Length; index++)
            {
                _peers[index] = new Peer();
            }
        }

        /// <inheritdoc />
        public event Action<int>? PeerJoined;

        /// <inheritdoc />
        public event Action<int>? PeerLeft;

        /// <inheritdoc />
        public event TransportMessageHandler? MessageReceived;

        /// <inheritdoc />
        public event Action<ConnectionEnd>? NetworkLost;

        /// <inheritdoc />
        public bool IsHost { get; }

        /// <inheritdoc />
        public int LocalPeerId { get; private set; }

        /// <summary>
        /// True when the network can carry the match:
        /// this device is in it, and on a guest the host's player is in it too.
        /// </summary>
        internal bool IsReady => LocalPeerId != 0 && (IsHost || FindHost() is not null);

        /// <summary>True when the transport has a loss to raise, or has raised it.</summary>
        internal bool HasLoss => _hasLoss;

        /// <inheritdoc />
        public void Send(ReadOnlySpan<int> targetPeerIds, ReadOnlySpan<byte> message, MessageDelivery delivery)
        {
            _thread.Verify();

            if (message.IsEmpty || message.Length > MatchTransport.MaxMessageBytes)
            {
                throw new ArgumentException(
                    "A message has 1 to MatchTransport.MaxMessageBytes bytes.",
                    nameof(message));
            }

            var kitDelivery = delivery switch
            {
                MessageDelivery.Reliable => PartyMessageDelivery.ReliableSequenced,
                MessageDelivery.UnreliableSequenced => PartyMessageDelivery.UnreliableSequenced,
                MessageDelivery.Unreliable => PartyMessageDelivery.Unreliable,
                _ => throw new ArgumentOutOfRangeException(nameof(delivery), delivery, "The value names no delivery."),
            };

            if (!IsWorking)
            {
                return;
            }

            foreach (var target in targetPeerIds)
            {
                if (FindVisible(target) is not { Removed: false } peer)
                {
                    continue;
                }

                var sent = _kit.SendTo(peer.KitPeer, message, kitDelivery);

                // The PlayFab adapter no longer tracks the player, or the network ends: the departure or the loss
                // follows.
                if (sent.Succeeded || sent.Code == KitErrorCode.NotFound || sent.Code == KitErrorCode.InvalidState)
                {
                    continue;
                }

                // A best-effort message may be lost.
                // A reliable one that Party refused ends the link, never without a word.
                if (delivery == MessageDelivery.Reliable)
                {
                    FailLink(peer, sent);

                    if (!IsWorking)
                    {
                        return;
                    }
                }
            }
        }

        /// <inheritdoc />
        public void DisconnectPeer(int peerId)
        {
            _thread.Verify();

            if (!IsHost)
            {
                throw new InvalidOperationException("Only the host removes a peer.");
            }

            if (IsWorking && FindVisible(peerId) is { Removed: false } peer)
            {
                Remove(peer);
            }
        }

        /// <inheritdoc />
        bool IPartySenders.TryMap(in NetworkPlayer sender, out int peerId)
        {
            peerId = 0;

            if (_stopped || _hasLoss)
            {
                return false;
            }

            if (!IsHost)
            {
                if (sender.Entity != _host)
                {
                    return false;
                }

                peerId = MatchTransport.HostPeerId;
                return true;
            }

            // The PlayFab adapter gives a message only of a player whom it tracks, so the sender is a guest of this
            // network.
            if (FindByKitPeer(sender.PeerId) is { Removed: true })
            {
                return false;
            }

            peerId = FirstGuestPeerId + sender.PeerId;
            return true;
        }

        /// <summary>
        /// Gets the key of a player in the network, or of the local player: on a guest also the key of each
        /// other guest, which the match does not show, so the guest can name every player of the host's roster.
        /// False for a peer that the host removed. Only the first call for a peer allocates: it makes the key's string.
        /// </summary>
        internal bool TryGetKey(int peerId, out PlayerKey player)
        {
            if (peerId == LocalPeerId && LocalPeerId != 0)
            {
                player = _localPlayer;
                return !player.IsNone;
            }

            if (FindKnown(peerId) is { Removed: false } peer)
            {
                player = peer.GetKey();
                return !player.IsNone;
            }

            player = PlayerKey.None;
            return false;
        }

        /// <summary>A player of the PlayFab adapter joined the network. The PlayFab adapter calls it during its
        /// pump.</summary>
        internal void OnPlayerJoined(in NetworkPlayer player)
        {
            if (_stopped || _hasLoss)
            {
                return;
            }

            var peer = FindByKitPeer(player.PeerId);

            if (peer is null)
            {
                if (_peerCount == MaxPeers)
                {
                    Lose(new ConnectionEnd(ConnectionEndReason.Lost, TooManyPeersDetail));
                    return;
                }

                var isHost = !IsHost && player.Entity == _host;
                var peerId = isHost ? MatchTransport.HostPeerId : FirstGuestPeerId + player.PeerId;
                peer = _peers[_peerCount++];
                peer.Start(player.PeerId, peerId, player.Entity, visible: IsHost || isHost);
            }

            if (peer.IsVisible && !peer.Announced)
            {
                peer.Announced = true;
                _joined[_joinedCount++] = peer.PeerId;
            }
        }

        /// <summary>A player of the PlayFab adapter left the network. The PlayFab adapter calls it during its
        /// pump.</summary>
        internal void OnPlayerLeft(in NetworkPlayer player)
        {
            var index = IndexOfKitPeer(player.PeerId);

            if (index < 0)
            {
                return;
            }

            var peer = _peers[index];
            _peerCount--;
            _peers[index] = _peers[_peerCount];
            _peers[_peerCount] = peer;

            if (_stopped || _hasLoss || !peer.Announced || peer.Removed)
            {
                return;
            }

            AddLeft(peer.PeerId);

            if (peer.PeerId == MatchTransport.HostPeerId && !IsHost)
            {
                Lose(new ConnectionEnd(ConnectionEndReason.HostLeft, HostLeftDetail));
            }
        }

        /// <summary>
        /// This device is in the network, with the PlayFab adapter's peer ID <paramref name="kitPeerId"/>.
        /// False when a guest got no peer ID, so the match could not name it.
        /// </summary>
        internal bool Connect(int kitPeerId)
        {
            if (IsHost)
            {
                LocalPeerId = MatchTransport.HostPeerId;
                return true;
            }

            if (kitPeerId < 0)
            {
                return false;
            }

            LocalPeerId = FirstGuestPeerId + kitPeerId;
            return true;
        }

        /// <summary>The caller got the transport: from now on, the update raises its events.</summary>
        internal void HandOut() => _handedOut = true;

        /// <summary>The network's leave started: the transport raises nothing more, and drops what it holds.</summary>
        internal void Stop()
        {
            _stopped = true;
            _joinedCount = 0;
            _leftCount = 0;
            _inbox.Clear();
        }

        /// <summary>
        /// The PlayFab adapter ended the network. A transport that works raises the departure of each peer, and then
        /// <paramref name="end"/>.
        /// </summary>
        internal void End(ConnectionEnd end)
        {
            _networkEnded = true;

            if (_stopped || _hasLoss || !_handedOut)
            {
                _inbox.Close(this);
                return;
            }

            for (var index = 0; index < _peerCount; index++)
            {
                if (_peers[index] is { Announced: true, Removed: false } peer)
                {
                    AddLeft(peer.PeerId);
                }
            }

            _peerCount = 0;
            Lose(end);
        }

        /// <summary>
        /// Raises the events that the transport holds, in their order. The update of the networks calls it.
        /// </summary>
        internal void Raise()
        {
            if (!_handedOut || _stopped || _lossRaised)
            {
                return;
            }

            // The joins leave the queue before any handler runs, so a handler that removes a peer adds its departure.
            var joinCount = _joinedCount;
            Array.Copy(_joined, _raisingJoins, joinCount);
            _joinedCount = 0;

            for (var index = 0; index < joinCount; index++)
            {
                PeerJoined?.Invoke(_raisingJoins[index]);

                if (_stopped)
                {
                    return;
                }
            }

            while (!_inbox.IsEmpty && MessageReceived is { } handler && !_stopped)
            {
                var length = _inbox.TakeFirst(_message, out var peerId);
                handler(peerId, new ReadOnlySpan<byte>(_message, 0, length));
            }

            if (_stopped)
            {
                return;
            }

            for (var index = 0; index < _leftCount; index++)
            {
                var peerId = _left[index];
                _inbox.RemovePeer(peerId);
                PeerLeft?.Invoke(peerId);

                if (_stopped)
                {
                    return;
                }
            }

            _leftCount = 0;

            if (_hasLoss)
            {
                _lossRaised = true;
                _inbox.Clear();
                NetworkLost?.Invoke(_loss);

                if (_networkEnded)
                {
                    _inbox.Close(this);
                }
            }
        }

        // The transport sends and raises only between its Ok answer and its leave or its loss.
        private bool IsWorking => _handedOut && !_stopped && !_hasLoss;

        private void Lose(ConnectionEnd end)
        {
            _loss = end;
            _hasLoss = true;
        }

        // A reliable message that Party refused: the host removes that peer, and a guest loses the match.
        private void FailLink(Peer peer, KitResult sent)
        {
            if (IsHost)
            {
                Remove(peer);
                return;
            }

            Lose(
                new ConnectionEnd(
                    ConnectionEndReason.Lost,
                    HostRefusedDetail + " " + KitCallText.Describe("PartyNetwork.SendTo", sent)));
        }

        private void Remove(Peer peer)
        {
            peer.Removed = true;
            _inbox.RemovePeer(peer.PeerId);

            if (peer.Announced)
            {
                AddLeft(peer.PeerId);
            }
        }

        // A departure whose join the match has not heard cancels that join, so the match hears neither.
        private void AddLeft(int peerId)
        {
            for (var index = 0; index < _joinedCount; index++)
            {
                if (_joined[index] == peerId)
                {
                    _joinedCount--;
                    Array.Copy(_joined, index + 1, _joined, index, _joinedCount - index);
                    _inbox.RemovePeer(peerId);
                    return;
                }
            }

            if (_leftCount == _left.Length)
            {
                Lose(new ConnectionEnd(ConnectionEndReason.Lost, TooManyPeersDetail));
                return;
            }

            _left[_leftCount++] = peerId;
        }

        private Peer? FindHost() => FindKnown(MatchTransport.HostPeerId);

        // A peer that the match sees, for its sends and its removal.
        private Peer? FindVisible(int peerId) => FindKnown(peerId) is { IsVisible: true } peer ? peer : null;

        // A peer of the network, also one that the match does not see, for its key only.
        private Peer? FindKnown(int peerId)
        {
            for (var index = 0; index < _peerCount; index++)
            {
                if (_peers[index].PeerId == peerId)
                {
                    return _peers[index];
                }
            }

            return null;
        }

        private Peer? FindByKitPeer(int kitPeerId)
        {
            var index = IndexOfKitPeer(kitPeerId);
            return index < 0 ? null : _peers[index];
        }

        private int IndexOfKitPeer(int kitPeerId)
        {
            for (var index = 0; index < _peerCount; index++)
            {
                if (_peers[index].KitPeer == kitPeerId)
                {
                    return index;
                }
            }

            return -1;
        }

        /// <summary>
        /// One player of the PlayFab adapter in the network, from its join until it leaves.
        /// The transport reuses it for a later join.
        /// </summary>
        private sealed class Peer
        {
            private EntityId _entity;
            private PlayerKey _key;
            private bool _hasKey;

            public void Start(int kitPeer, int peerId, in EntityId entity, bool visible)
            {
                KitPeer = kitPeer;
                PeerId = peerId;
                _entity = entity;
                _key = PlayerKey.None;
                _hasKey = false;
                IsVisible = visible;
                Announced = false;
                Removed = false;
            }

            // The PlayFab adapter's peer ID, for the sends.
            public int KitPeer { get; private set; }

            // The peer ID of the match.
            public int PeerId { get; private set; }

            // The match sees the peer: every guest on the host, and only the host on a guest.
            public bool IsVisible { get; private set; }

            // The transport reported the peer's join, or holds it.
            public bool Announced { get; set; }

            // The host removed the peer on this device.
            public bool Removed { get; set; }

            // The pump keeps only the entity, so the key's string is made at the first read, outside the pump.
            public PlayerKey GetKey()
            {
                if (!_hasKey)
                {
                    _key = PlayFabKeys.Of(_entity);
                    _hasKey = true;
                }

                return _key;
            }
        }
    }
}
