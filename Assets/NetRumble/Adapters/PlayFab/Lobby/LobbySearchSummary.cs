using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    /// <summary>
    /// What a lobby search found about one lobby.
    /// </summary>
    /// <remarks>
    /// <see cref="PlayerLobbies.GetSearchResult"/> gives it. Each ID is a value of fixed size,
    /// so a copy allocates nothing. The counts are a snapshot of the search. They are not a reservation.
    /// </remarks>
    public readonly struct LobbySearchSummary
    {
        internal LobbySearchSummary(
            in LobbyId id,
            in JoinCode joinCode,
            in EntityId owner,
            int memberCount,
            int maxMembers,
            bool isLocked)
        {
            Id = id;
            JoinCode = joinCode;
            Owner = owner;
            MemberCount = memberCount;
            MaxMembers = maxMembers;
            IsLocked = isLocked;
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
        /// Gets the ID of the owner's entity, or the default value when the search gave no valid owner.
        /// </summary>
        public EntityId Owner { get; }

        /// <summary>
        /// Gets the number of members at the time of the search.
        /// </summary>
        public int MemberCount { get; }

        /// <summary>
        /// Gets the largest number of members.
        /// </summary>
        public int MaxMembers { get; }

        /// <summary>
        /// Gets a value that is true when the lobby was locked at the time of the search, so no new member could join.
        /// </summary>
        public bool IsLocked { get; }

        /// <summary>
        /// Gets a value that is true when the lobby had no room for another member at the time of the search.
        /// </summary>
        public bool IsFull
        {
            [HotPath]
            get => MaxMembers > 0 && MemberCount >= MaxMembers;
        }
    }
}
