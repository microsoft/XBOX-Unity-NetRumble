using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Leaderboards
{
    /// <summary>
    /// One row of a leaderboard that a <see cref="LeaderboardPage"/> holds.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It holds fixed-size values only. The display name of the row stays in the page.
    /// Copy it with <see cref="LeaderboardPage.CopyDisplayName"/> into a buffer that you own.
    /// </para>
    /// <para>
    /// The row is a copy. It does not change when the page reads again. A copy allocates nothing.
    /// </para>
    /// </remarks>
    public readonly struct LeaderboardEntry
    {
        internal LeaderboardEntry(int rank, long score, EntityId entityId, XboxUserId claimedXboxUserId)
            : this(rank, score, entityId, claimedXboxUserId, 0)
        {
        }

        private LeaderboardEntry(
            int rank,
            long score,
            EntityId entityId,
            XboxUserId claimedXboxUserId,
            int displayNameLength)
        {
            Rank = rank;
            Score = score;
            EntityId = entityId;
            ClaimedXboxUserId = claimedXboxUserId;
            DisplayNameLength = displayNameLength;
        }

        /// <summary>
        /// Gets the position on the leaderboard, as PlayFab reports it. The first position is 1.
        /// </summary>
        public int Rank
        {
            [HotPath]
            get;
        }

        /// <summary>
        /// Gets the score: the value of the first score column of the leaderboard.
        /// </summary>
        public long Score
        {
            [HotPath]
            get;
        }

        /// <summary>
        /// Gets the ID of the PlayFab entity of the row, for example the title player account of a player.
        /// </summary>
        /// <remarks>
        /// It is empty when PlayFab sent no entity, or an entity ID that <see cref="Runtime.EntityId"/> cannot hold.
        /// Compare it with <c>PlayerSignIn.EntityId</c> to find the row of the signed-in player.
        /// An entity ID is not a name. Do not show it to players in its place.
        /// </remarks>
        public EntityId EntityId
        {
            [HotPath]
            get;
        }

        /// <summary>
        /// Gets the Xbox user ID that the row's player wrote with the score,
        /// or the default value when the row has none.
        /// </summary>
        /// <remarks>
        /// <para>
        /// <see cref="PlayerLeaderboards.SubmitScore"/> writes the XUID of a player who signed in with
        /// an Xbox user into the row, so that a game can open the Xbox profile card of the row's player.
        /// The value is the default when the row holds other text.
        /// </para>
        /// <para>
        /// It is a claim, not proof: a client of the title can write any text into its own row.
        /// Before you use it, ask <c>PlayerSignIn.XboxIdOwnerLookup</c> which title player account owns the XUID,
        /// and use it only when that account is <see cref="EntityId"/>.
        /// Every client of the title can read it, so never show it to players and never write it to a log.
        /// </para>
        /// </remarks>
        public XboxUserId ClaimedXboxUserId
        {
            [HotPath]
            get;
        }

        /// <summary>
        /// Gets the number of characters of the display name that the
        /// page keeps for the row. It is 0 when the row has no name.
        /// </summary>
        public int DisplayNameLength
        {
            [HotPath]
            get;
        }

        // The same row with the number of characters of its name that the page keeps.
        [HotPath]
        internal LeaderboardEntry WithDisplayNameLength(int displayNameLength) =>
            new LeaderboardEntry(Rank, Score, EntityId, ClaimedXboxUserId, displayNameLength);
    }
}
