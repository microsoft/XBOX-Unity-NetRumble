using System;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    /// <summary>
    /// The parts of a lobby that a lobby update changed.
    /// </summary>
    /// <remarks>
    /// <see cref="ILobbyListener.OnLobbyChanged"/> gives these flags. The owner and the members have their own events.
    /// </remarks>
    [Flags]
    public enum LobbyChanges
    {
        /// <summary>
        /// Nothing changed.
        /// </summary>
        None = 0,

        /// <summary>
        /// One or more search properties changed. The join code and the name are search properties.
        /// </summary>
        SearchProperties = 1 << 0,

        /// <summary>
        /// One or more lobby properties changed.
        /// </summary>
        LobbyProperties = 1 << 1,

        /// <summary>
        /// The largest number of members changed.
        /// </summary>
        MaxMembers = 1 << 2,

        /// <summary>
        /// The access of the lobby changed.
        /// </summary>
        Access = 1 << 3,

        /// <summary>
        /// The lobby was locked or unlocked for new members.
        /// </summary>
        MembershipLock = 1 << 4,
    }
}
