using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    /// <summary>
    /// The information of a lobby that the local player is in: a copy that the PlayFab adapter keeps up to date.
    /// </summary>
    /// <remarks>
    /// <see cref="PlayerLobbies.GetInfo"/> gives it. Each ID is a value of fixed size, so a copy allocates nothing.
    /// </remarks>
    public readonly struct LobbyInfo
    {
        internal LobbyInfo(
            in LobbyId id,
            in JoinCode joinCode,
            in EntityId owner,
            int memberCount,
            int maxMembers,
            LobbyAccess access,
            bool isLocked,
            bool isLocalPlayerOwner)
        {
            Id = id;
            JoinCode = joinCode;
            Owner = owner;
            MemberCount = memberCount;
            MaxMembers = maxMembers;
            Access = access;
            IsLocked = isLocked;
            IsLocalPlayerOwner = isLocalPlayerOwner;
        }

        /// <summary>
        /// Gets the ID of the lobby.
        /// </summary>
        public LobbyId Id { get; }

        /// <summary>
        /// Gets the join code of the lobby, or the default value when the lobby has no valid code.
        /// </summary>
        public JoinCode JoinCode { get; }

        /// <summary>
        /// Gets the ID of the owner's entity, or the default value when the lobby has no owner now.
        /// </summary>
        public EntityId Owner { get; }

        /// <summary>
        /// Gets the number of members that the PlayFab adapter tracks.
        /// </summary>
        public int MemberCount { get; }

        /// <summary>
        /// Gets the largest number of members.
        /// </summary>
        public int MaxMembers { get; }

        /// <summary>
        /// Gets who can find and join the lobby.
        /// </summary>
        public LobbyAccess Access { get; }

        /// <summary>
        /// Gets a value that is true when the lobby is locked, so no new member can join.
        /// </summary>
        public bool IsLocked { get; }

        /// <summary>
        /// Gets a value that is true when the local player owns the lobby.
        /// </summary>
        public bool IsLocalPlayerOwner { get; }
    }
}
