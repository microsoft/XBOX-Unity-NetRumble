// NetRumble's seam for Party networks: one network for each lobby, which carries the match.
// Ported from Godot NetRumble party_service.gd and matchmaking_flow.gd.
#nullable enable

using System;

namespace NetRumble.Platform.Networking
{
    /// <summary>The answer to one request of <see cref="IPartyNetworks"/>.</summary>
    public readonly struct NetworkResult
    {
        /// <exception cref="ArgumentException">A failed answer holds a transport.</exception>
        public NetworkResult(PlatformResult outcome, LobbyHandle lobby, IMatchTransport? transport)
            : this(outcome, lobby, transport, descriptorMissing: false)
        {
        }

        private NetworkResult(
            PlatformResult outcome,
            LobbyHandle lobby,
            IMatchTransport? transport,
            bool descriptorMissing)
        {
            if (transport is not null && outcome.Failed)
            {
                throw new ArgumentException("A request that failed gives no match network.", nameof(transport));
            }

            Outcome = outcome;
            Lobby = lobby;
            Transport = transport;
            DescriptorMissing = descriptorMissing;
        }

        /// <summary>How the request ended.</summary>
        public PlatformResult Outcome { get; }

        /// <summary>The lobby whose network the request was about.</summary>
        public LobbyHandle Lobby { get; }

        /// <summary>
        /// The match network of a <see cref="IPartyNetworks.PrepareHost"/> or a
        /// <see cref="IPartyNetworks.Join"/> that worked, and null for any other answer. It works
        /// until the network's leave starts, or until it reports
        /// <see cref="IMatchTransport.NetworkLost"/>.
        /// </summary>
        public IMatchTransport? Transport { get; }

        /// <summary>
        /// True for the answer of a <see cref="IPartyNetworks.Join"/> whose lobby showed no network
        /// descriptor within the wait for it: the host left, or never published its network. Its
        /// status is <see cref="PlatformStatus.TimedOut"/>, and it gives no match network.
        /// </summary>
        public bool DescriptorMissing { get; }

        /// <summary>
        /// The answer of a <see cref="IPartyNetworks.Join"/> whose lobby showed no network descriptor
        /// within the wait for it (<see cref="DescriptorMissing"/>), with the detail for the log.
        /// </summary>
        public static NetworkResult NoDescriptor(LobbyHandle lobby, string diagnostics)
            => new NetworkResult(
                PlatformResult.Fail(PlatformStatus.TimedOut, diagnostics),
                lobby,
                null,
                descriptorMissing: true);
    }

    /// <summary>
    /// NetRumble's seam for Party networks: it makes, publishes, joins and leaves the network of a
    /// lobby, and it names the player behind each peer.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter will implement it over the PlayFab adapter's Party
    /// network. Quick Match, Host Match and Join Match use it.
    /// </para>
    /// <para>
    /// Each network belongs to one lobby of <see cref="ILobbies"/>, and it uses that lobby's
    /// handle. The adapter runs the steps that a network needs first, such as the add of the local
    /// player to Party. The online entry checks the player's multiplayer privilege before them. It
    /// writes the network's descriptor in the lobby property <c>party_descriptor</c>, as Godot does.
    /// </para>
    /// <para>
    /// The rules of <see cref="IServiceRequests"/> apply to each call that returns a
    /// <see cref="RequestId"/>, and the answers come through <see cref="RequestCompleted"/>. A
    /// network is left once, with the rules of <see cref="ILobbies"/> for leaving.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread. The adapter raises every event
    /// there, from its own update, and never while a call into the adapter runs.
    /// </para>
    /// </remarks>
    public interface IPartyNetworks : IServiceRequests
    {
        /// <summary>
        /// Makes a Party network for the lobby, with this device as its host. An Ok answer gives the
        /// match network. Other players can join only after <see cref="Publish"/>.
        /// </summary>
        /// <param name="lobby">The lobby that the network belongs to.</param>
        /// <param name="invitationId">
        /// The Party invitation of the network, a token. Every player of the network uses the same one.
        /// </param>
        /// <param name="deadline">When the request stops waiting.</param>
        RequestId PrepareHost(LobbyHandle lobby, string invitationId, Deadline deadline);

        /// <summary>
        /// The lobby's owner writes the network's descriptor in the lobby, together with
        /// <paramref name="change"/>, in one checked update. The change does not name the
        /// descriptor's property. An Ok answer means that the service accepted the whole update, and
        /// that <see cref="ILobbies.TryRead"/> already shows it.
        /// </summary>
        RequestId Publish(LobbyHandle lobby, LobbyChange change, Deadline deadline);

        /// <summary>
        /// Joins the network that the lobby's owner published. The request waits for the descriptor
        /// in the lobby for at most the adapter's own wait, from its first look and inside its
        /// deadline, as Godot does. A lobby that shows none in that time ends the request with
        /// <see cref="NetworkResult.DescriptorMissing"/>. An Ok answer gives the match network.
        /// </summary>
        /// <param name="lobby">The lobby whose network to join.</param>
        /// <param name="invitationId">The Party invitation of the network, a token.</param>
        /// <param name="deadline">When the request stops waiting.</param>
        RequestId Join(LobbyHandle lobby, string invitationId, Deadline deadline);

        /// <summary>
        /// Leaves the lobby's network through its own handle, and leaves no other network. An Ok
        /// answer means that Party confirmed the leave and that no other native work on the network
        /// runs. A leave of a network that the adapter does not hold ends with Ok.
        /// </summary>
        RequestId Leave(LobbyHandle lobby, Deadline deadline);

        /// <summary>
        /// Gets the key of a peer in the lobby's network. The key comes from the peer's authenticated
        /// Party endpoint, never from a message. Each device knows the key of every player in the
        /// network: a guest also knows the key of each other guest. Returns false for an unknown peer,
        /// and for a peer whose key is not known yet. The first call for a peer can allocate the key's string.
        /// </summary>
        bool TryGetPeerKey(LobbyHandle lobby, int peerId, out PlayerKey player);

        /// <summary>
        /// True when the adapter holds nothing for the lobby's network any more: its leave was
        /// confirmed and no native work on it runs, or a confirmed restart ended it. True when the
        /// lobby never had a network.
        /// </summary>
        bool IsSettled(LobbyHandle lobby);

        /// <summary>A request ended. Raised once for each request that was not abandoned.</summary>
        event Action<RequestId, NetworkResult>? RequestCompleted;
    }
}
