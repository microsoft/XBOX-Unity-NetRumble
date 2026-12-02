// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Platform/Networking/IPartyService.cs at ff49202 (MIT).
#nullable enable

using System;

namespace NetRumble.Platform.Networking
{
    /// <summary>
    /// Handles one message that arrived from <paramref name="senderPeerId"/>.
    /// </summary>
    /// <param name="senderPeerId">
    /// The peer that sent the message, as the transport authenticated it.
    /// </param>
    /// <param name="message">The message bytes. They are valid only during the call.</param>
    public delegate void TransportMessageHandler(int senderPeerId, ReadOnlySpan<byte> message);

    /// <summary>
    /// The match network as NetRumble's rules need it: peers, and bytes to and from them.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter will implement it over the PlayFab adapter's
    /// Party network. The general Party session
    /// work - creating and joining the network, sending, receiving, and players joining and
    /// leaving - is the PlayFab adapter glue. NetRumble keeps only its own messages.
    /// </para>
    /// <para>
    /// <b>Peer ids.</b> The host is <see cref="MatchTransport.HostPeerId"/>. Every other
    /// player has a positive id, the same on every device, that the network does not give to
    /// anyone else while it exists. A client's <see cref="LocalPeerId"/> is the id that the
    /// host sees as the sender of that client's messages.
    /// </para>
    /// <para>
    /// <b>Threads.</b> The adapter raises every event on the game's main thread, from its own
    /// update, and never while <see cref="Send"/> is running. It keeps each message that
    /// arrives before NetRumble subscribes, and raises it later: the host's first message
    /// can arrive before the client's match network exists. NetRumble's rules are single
    /// threaded.
    /// </para>
    /// <para>
    /// The transport never reads NetRumble's messages. NetRumble checks the header, the
    /// length, the type and the sender of every message itself.
    /// </para>
    /// </remarks>
    public interface IMatchTransport
    {
        /// <summary>True when this device hosts the match network.</summary>
        bool IsHost { get; }

        /// <summary>This device's peer id while the network exists.</summary>
        int LocalPeerId { get; }

        /// <summary>
        /// A peer can now receive messages. Raised once for each peer. The host raises it for
        /// each client, and a client raises it for the host.
        /// </summary>
        event Action<int>? PeerJoined;

        /// <summary>
        /// A peer can no longer receive messages. Raised once for each peer that
        /// <see cref="PeerJoined"/> reported, on the same devices.
        /// </summary>
        event Action<int>? PeerLeft;

        /// <summary>
        /// A message arrived. The sender id comes from the Party endpoint that sent the
        /// message, which Party authenticated. It never comes from the message bytes.
        /// </summary>
        event TransportMessageHandler? MessageReceived;

        /// <summary>
        /// The network went away underneath the match: the host left, or Party failed.
        /// Raised once. No other event follows it. The value gives the reason, which the game
        /// words for the player, and raw detail for the log. The transport passes no text.
        /// </summary>
        event Action<ConnectionEnd>? NetworkLost;

        /// <summary>
        /// Sends one message to each peer in <paramref name="targetPeerIds"/>.
        /// </summary>
        /// <remarks>
        /// The transport copies <paramref name="message"/> before this returns, so the
        /// caller can reuse its buffer at once. A target that has left is skipped without an
        /// error, because <see cref="PeerLeft"/> reports the departure. A message longer than
        /// <see cref="MatchTransport.MaxMessageBytes"/> fails loudly.
        /// </remarks>
        void Send(ReadOnlySpan<int> targetPeerIds, ReadOnlySpan<byte> message, MessageDelivery delivery);

        /// <summary>
        /// Host only: removes a peer that the host refused, after the messages already sent
        /// to it are delivered. No message from that peer arrives after this call, and
        /// <see cref="PeerLeft"/> follows.
        /// </summary>
        void DisconnectPeer(int peerId);
    }
}
