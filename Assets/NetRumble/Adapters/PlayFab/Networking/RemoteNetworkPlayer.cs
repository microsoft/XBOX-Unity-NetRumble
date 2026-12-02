// One remote player of the PlayFab adapter's Party network: its endpoint, its authenticated entity and its peer ID. The
// network makes every item at start-up and reuses it, so a player who joins makes no garbage in the PlayFab adapter's
// own code.

using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Networking
{
    internal sealed class RemoteNetworkPlayer
    {
        // Party's send takes an array of exactly the targets,
        // so each player keeps a reused array with its one endpoint.
        private readonly PARTY_ENDPOINT_HANDLE[] _target = new PARTY_ENDPOINT_HANDLE[1];

        internal EntityId Entity { get; private set; }

        internal int PeerId { get; private set; }

        // True when the local player has sent its Xbox user ID claim to this player.
        internal bool ClaimSent { get; private set; }

        // True when the game has heard of the player through OnPlayerJoined.
        internal bool Announced { get; private set; }

        // The array of the player's endpoint, for a send to this player only.
        internal PARTY_ENDPOINT_HANDLE[] Target
        {
            [HotPath]
            get => _target;
        }

        [HotPath]
        internal NetworkPlayer ToNetworkPlayer() => new NetworkPlayer(Entity, PeerId);

        // The endpoint comes from Party's EndpointCreated state change. The SDK makes a new wrapper for it,
        // so the player may keep it until Party reports that the endpoint is destroyed.
        [HotPath]
        internal void Attach(PARTY_ENDPOINT_HANDLE endpoint, in EntityId entity, int peerId)
        {
            _target[0] = endpoint;
            Entity = entity;
            PeerId = peerId;
            ClaimSent = false;
            Announced = false;
        }

        [HotPath]
        internal void MarkClaimSent() => ClaimSent = true;

        [HotPath]
        internal void MarkAnnounced() => Announced = true;

        // Drops the endpoint, so that the item keeps no endpoint that Party destroys.
        [HotPath]
        internal void Detach()
        {
            _target[0] = null;
            Entity = default;
            PeerId = 0;
            ClaimSent = false;
            Announced = false;
        }
    }
}
