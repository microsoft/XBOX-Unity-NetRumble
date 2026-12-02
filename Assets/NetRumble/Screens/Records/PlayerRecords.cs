// What the player's records rows open: the match history, the leaderboards, the last submission and profile cards.
#nullable enable

using System;
using NetRumble.Game.Profile;
using NetRumble.Platform.Leaderboards;
using NetRumble.Platform.Social;

namespace NetRumble.Screens.Records
{
    /// <summary>
    /// What the main menu's rows of the player's records open: the store of the signed-in player's match history, the
    /// leaderboard reader, the last score submission of that player, and the platform's profile cards for the rows.
    /// </summary>
    /// <remarks>
    /// The start-up makes it once, and it checks every part then. So a missing part stops the start-up at once, and not
    /// later, when a player opens a screen.
    /// </remarks>
    public sealed class PlayerRecords
    {
        /// <param name="history">The store of the signed-in player's match history.</param>
        /// <param name="leaderboards">The leaderboard reader.</param>
        /// <param name="submissions">The last score submission of the signed-in player.</param>
        /// <param name="profileCards">The platform's profile cards,
        /// for View Profile on the rows of the leaderboard.</param>
        public PlayerRecords(
            MatchHistoryStore history,
            ILeaderboardReader leaderboards,
            IScoreSubmissions submissions,
            IProfileCards profileCards)
        {
            History = history ?? throw new ArgumentNullException(nameof(history));
            Leaderboards = leaderboards ?? throw new ArgumentNullException(nameof(leaderboards));
            Submissions = submissions ?? throw new ArgumentNullException(nameof(submissions));
            ProfileCards = profileCards ?? throw new ArgumentNullException(nameof(profileCards));
        }

        /// <summary>The store of the signed-in player's match history.</summary>
        internal MatchHistoryStore History { get; }

        /// <summary>The leaderboard reader.</summary>
        internal ILeaderboardReader Leaderboards { get; }

        /// <summary>The last score submission of the signed-in player, which the Leaderboards screen shows.</summary>
        internal IScoreSubmissions Submissions { get; }

        /// <summary>The platform's profile cards, for View Profile on the rows of the leaderboard.</summary>
        internal IProfileCards ProfileCards { get; }
    }
}
