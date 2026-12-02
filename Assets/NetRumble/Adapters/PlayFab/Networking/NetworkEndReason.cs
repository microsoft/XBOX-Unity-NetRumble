// Why the PlayFab adapter's Party network ended for the local player. The game words each reason for its players.

namespace NetRumble.Adapters.PlayFab.Networking
{
    /// <summary>
    /// Why a Party network ended for the local player.
    /// </summary>
    /// <remarks>
    /// <see cref="IPartyNetworkListener.OnNetworkEnded"/> gives the reason once for each network
    /// that the game created or joined. The game shows the player a message for each reason.
    /// The log of the PlayFab adapter has the detail, such as the error code of Party.
    /// </remarks>
    public enum NetworkEndReason
    {
        /// <summary>
        /// The local player left the network with <see cref="PartyNetwork.LeaveNetwork"/>, or the PlayFab adapter shut
        /// down.
        /// </summary>
        Left = 0,

        /// <summary>
        /// The create or the join failed. The final result of its operation says why.
        /// </summary>
        Failed = 1,

        /// <summary>
        /// The game canceled the create or the join, or its deadline passed. The PlayFab adapter left the network.
        /// </summary>
        Canceled = 2,

        /// <summary>
        /// Party lost the network: the connection to Party's relay server broke, or Party destroyed the network.
        /// </summary>
        ConnectionLost = 3,

        /// <summary>
        /// The platform's connectivity hint said that the device was offline for longer than
        /// <see cref="PartyNetworkSettings.OfflineGracePeriod"/>. The PlayFab adapter left the network.
        /// </summary>
        ConnectivityLost = 4,

        /// <summary>
        /// The platform suspended the game, so the PlayFab adapter left the network (<see
        /// cref="Runtime.KitRuntime.Suspend"/>).
        /// </summary>
        Suspended = 5,

        /// <summary>
        /// The Party owner removed the local player, or it lost the local player,
        /// so Party took the player out of the network. A restart of the multiplayer services
        /// (<see cref="Runtime.KitRuntime.RestartMultiplayerServices"/>) removes the local player too.
        /// </summary>
        /// <remarks>
        /// Leave the network before you remove the local player, so that the other players see a normal leave.
        /// </remarks>
        LocalPlayerRemoved = 6,

        /// <summary>
        /// A reliable message arrived that the PlayFab adapter could not give to the game, so the PlayFab adapter left
        /// the network. The message did not fit <see cref="PartyNetworkSettings.MaxMessageBytes"/>,
        /// its sender was a player that the PlayFab adapter does not track, or the game's
        /// <see cref="IPartyMessageReceiver"/> refused it because a fixed pool of the game was full.
        /// </summary>
        /// <remarks>
        /// The PlayFab adapter never drops a reliable message without a word. Party disconnects a device that
        /// fails to receive a guaranteed message (the GDK header <c>Party.h</c>, <c>SendMessage</c>),
        /// so the PlayFab adapter does the same: the local device leaves the network, with this clear reason.
        /// Party may deliver a best-effort message as guaranteed, and then this rule applies to it too.
        /// </remarks>
        ReliableMessageRefused = 7,
    }
}
