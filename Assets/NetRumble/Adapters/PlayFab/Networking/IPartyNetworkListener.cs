// The listener of the PlayFab adapter's Party network: the players who join and leave, and the end of the network.

using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Networking
{
    /// <summary>
    /// The listener of the <see cref="PartyNetwork"/>. Add it once with <see cref="PartyNetwork.Listeners"/>.
    /// </summary>
    /// <remarks>
    /// The network calls it on the main thread, during the pump. The data of a call is valid only during the call.
    /// The listener must not throw. It may call the network, for example to send a message to a player who joined.
    /// The messages themselves go to the game's <see cref="IPartyMessageReceiver"/>.
    /// </remarks>
    public interface IPartyNetworkListener
    {
        /// <summary>
        /// Called when a remote player can receive the local player's messages.
        /// </summary>
        /// <param name="player">The player. Its peer ID stays the same while the player is in the network.</param>
        /// <remarks>
        /// When the local player creates or joins a network, the listener gets this call for each player who
        /// is in the network already, as soon as the network is <see cref="PartyNetworkState.Connected"/>.
        /// Then it gets one call for each player who joins later.
        /// </remarks>
        [HotPath]
        void OnPlayerJoined(in NetworkPlayer player);

        /// <summary>
        /// Called when a remote player left the network.
        /// </summary>
        /// <param name="player">The player. Its peer ID is free now.</param>
        /// <remarks>
        /// While the local player leaves, and when the network ends, the PlayFab adapter gives no call for each player:
        /// <see cref="OnNetworkEnded"/> says that every remote player is gone.
        /// </remarks>
        [HotPath]
        void OnPlayerLeft(in NetworkPlayer player);

        /// <summary>
        /// Called once when a network that the game created or joined has ended.
        /// The state is <see cref="PartyNetworkState.NoNetwork"/> again.
        /// </summary>
        /// <param name="reason">Why the network ended. Show the player a message for each reason.</param>
        [HotPath]
        void OnNetworkEnded(NetworkEndReason reason);

        /// <summary>
        /// Called when Party moved the network to another server, so <see cref="PartyNetwork.Descriptor"/> has changed.
        /// </summary>
        /// <remarks>
        /// The old descriptor may no longer let a player join.
        /// Publish the new one where your game published the old one, for example in the lobby.
        /// </remarks>
        [HotPath]
        void OnDescriptorChanged();
    }

#pragma warning disable CS1591
    public interface IPartyNetworkEndDetailsListener : IPartyNetworkListener
    {
        [HotPath]
        void OnNetworkEnded(NetworkEndReason reason, in KitResult partyFailure);
    }
#pragma warning restore CS1591
}
