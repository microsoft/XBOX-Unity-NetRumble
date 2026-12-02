// The states of the PlayFab adapter's Party network: from no network, through the create or the join, to a network and
// back.

namespace NetRumble.Adapters.PlayFab.Networking
{
    /// <summary>
    /// The states of the <see cref="PartyNetwork"/>.
    /// </summary>
    /// <remarks>
    /// The local player is in one network at a time. A network ends with
    /// <see cref="IPartyNetworkListener.OnNetworkEnded"/>, and then the state is <see cref="NoNetwork"/> again.
    /// </remarks>
    public enum PartyNetworkState
    {
        /// <summary>
        /// No network. The local player can create a network or join one.
        /// </summary>
        NoNetwork = 0,

        /// <summary>
        /// The PlayFab adapter creates or joins a network: Party connects the device,
        /// authenticates the local player, and creates the local endpoint.
        /// </summary>
        Connecting = 1,

        /// <summary>
        /// The local player is in the network. The game can send messages,
        /// and it receives the messages of the other players.
        /// </summary>
        Connected = 2,

        /// <summary>
        /// The PlayFab adapter leaves the network. The network ends when Party reports that the network is gone.
        /// </summary>
        Leaving = 3,

        /// <summary>
        /// The Party network has shut down. The state does not change any more.
        /// </summary>
        ShutDown = 4,
    }
}
