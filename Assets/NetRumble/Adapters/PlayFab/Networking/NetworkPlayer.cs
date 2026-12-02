// A remote player of the PlayFab adapter's Party network: its authenticated PlayFab entity and its peer ID.

using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Networking
{
    /// <summary>
    /// A remote player in the <see cref="PartyNetwork"/>.
    /// </summary>
    /// <remarks>
    /// It is a copy. It does not change when the network changes.
    /// </remarks>
    public readonly struct NetworkPlayer
    {
        internal NetworkPlayer(in EntityId entity, int peerId)
        {
            Entity = entity;
            PeerId = peerId;
        }

        /// <summary>
        /// Gets the PlayFab entity that Party authenticated for the player.
        /// </summary>
        /// <remarks>
        /// A message never states its own sender, so no player can send a message in the name of another player.
        /// </remarks>
        public EntityId Entity { get; }

        /// <summary>
        /// Gets the peer ID of the player: the network-unique ID of the player's Party endpoint, from 0 to 65535.
        /// </summary>
        /// <remarks>
        /// Every device of the network sees the same peer ID for the player, so it is a short ID to use in the
        /// game's messages. Give it to <see cref="PartyNetwork.SendTo"/>. An ID belongs to one network only.
        /// </remarks>
        public int PeerId { get; }
    }
}
