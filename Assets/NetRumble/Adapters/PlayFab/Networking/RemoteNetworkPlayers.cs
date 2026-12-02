// The remote players of the PlayFab adapter's Party network in a table of a fixed size. A full table is the PlayFab
// adapter's pool of remote players: a player who does not fit is not tracked, and the network does not deliver that
// player's messages.

using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Networking
{
    internal sealed class RemoteNetworkPlayers
    {
        // The live players are in _players[0 .. _count - 1]. The free items follow them.
        private readonly RemoteNetworkPlayer[] _players;
        private int _count;

        // Allocates every item here, at setup.
        internal RemoteNetworkPlayers(int capacity)
        {
            _players = new RemoteNetworkPlayer[capacity];
            for (int index = 0; index < capacity; index++)
            {
                _players[index] = new RemoteNetworkPlayer();
            }
        }

        internal int Count
        {
            [HotPath]
            get => _count;
        }

        [HotPath]
        internal RemoteNetworkPlayer At(int index) => _players[index];

        // PoolFull when every item is in use.
        [HotPath]
        internal KitResult Add(
            PARTY_ENDPOINT_HANDLE endpoint,
            in EntityId entity,
            int peerId,
            out RemoteNetworkPlayer player)
        {
            if (_count == _players.Length)
            {
                player = null;
                return KitResult.Failure(KitErrorCode.PoolFull);
            }

            player = _players[_count];
            _count++;
            player.Attach(endpoint, entity, peerId);
            return KitResult.Success;
        }

        // The player with this peer ID, or null.
        [HotPath]
        internal RemoteNetworkPlayer Find(int peerId)
        {
            for (int index = 0; index < _count; index++)
            {
                RemoteNetworkPlayer player = _players[index];
                if (player.PeerId == peerId)
                {
                    return player;
                }
            }

            return null;
        }

        // The order of the players changes: the last live player takes the free place.
        [HotPath]
        internal void Remove(RemoteNetworkPlayer player)
        {
            for (int index = 0; index < _count; index++)
            {
                if (!ReferenceEquals(_players[index], player))
                {
                    continue;
                }

                _count--;
                _players[index] = _players[_count];
                _players[_count] = player;
                player.Detach();
                return;
            }
        }

        [HotPath]
        internal void Clear()
        {
            for (int index = 0; index < _count; index++)
            {
                _players[index].Detach();
            }

            _count = 0;
        }
    }
}
