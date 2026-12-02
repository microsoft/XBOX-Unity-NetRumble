// The game's leaderboard for the start-up: the reader, score posts and last submission, from the PlayFab adapter or
// stand-ins.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Leaderboards;
using NetRumble.Platform.Networking;

namespace NetRumble.Startup
{
    /// <summary>
    /// The game's leaderboard for the start-up: the reader of the Leaderboards screen,
    /// the posts of the scores of online matches, and their last submission, which that screen shows.
    /// </summary>
    /// <remarks>
    /// When the PlayFab adapter runs, all three are PlayFab's GlobalScore (<see cref="PlayFabLeaderboards"/>), and the
    /// end of each read, each answer given again within the wait of the reads, the end of the checks of its rows and
    /// of each post writes its outcome line. Otherwise, the reader says that this build does not have the feature,
    /// a post goes nowhere, and the screen shows no submission. Call <see cref="Update"/> once a frame on the
    /// main thread, after the PlayFab adapter's pump and the sign-in services, and before the screens read input.
    /// </remarks>
    internal sealed class GameLeaderboards : IDisposable
    {
        private readonly PlayFabLeaderboards? _playFab;
        private readonly UnavailableLeaderboardReader? _standIn;

        private GameLeaderboards(PlayFabLeaderboards playFab)
        {
            _playFab = playFab;
            Reader = playFab;
            Poster = playFab.Posts;
            Submissions = playFab.Posts;
        }

        private GameLeaderboards(UnavailableLeaderboardReader standIn, NoScorePosts noPosts)
        {
            _standIn = standIn;
            Reader = standIn;
            Poster = noPosts;
            Submissions = noPosts;
        }

        /// <summary>The reader of the Leaderboards screen.</summary>
        public ILeaderboardReader Reader { get; }

        /// <summary>The posts of the final scores of online matches.</summary>
        public IScorePoster Poster { get; }

        /// <summary>The last submission of the signed-in player, which the Leaderboards screen shows.</summary>
        public IScoreSubmissions Submissions { get; }

        /// <summary>
        /// Starts PlayFab's GlobalScore after the PlayFab adapter and the sign-in services,
        /// or the stand-ins when it cannot start, and writes the line of the start.
        /// </summary>
        /// <param name="playFab">The host of the PlayFab adapter, after its start.</param>
        /// <param name="onlineSignIn">The player's sign-in to PlayFab,
        /// which a read asks for when the player has none, and which a post needs.</param>
        /// <param name="connectivity">The device's connection.</param>
        /// <param name="clock">The game's one monotonic clock, for the wait between two reads.</param>
        public static GameLeaderboards Start(
            PlayFabRuntimeHost playFab,
            IOnlineSignIn onlineSignIn,
            IConnectivity connectivity,
            IMonotonicClock clock)
        {
            var started = PlayFabLeaderboards.Start(playFab, onlineSignIn, connectivity, clock, out var leaderboards);
            LeaderboardOutcomes.Started(started);

            if (leaderboards is null)
            {
                return new GameLeaderboards(new UnavailableLeaderboardReader(), new NoScorePosts());
            }

            leaderboards.ReadEnded += LeaderboardOutcomes.ReadEnded;
            leaderboards.ReadKept += LeaderboardOutcomes.ReadKept;
            leaderboards.ProfileChecksEnded += LeaderboardOutcomes.ProfilesChecked;
            leaderboards.Posts.PostEnded += LeaderboardOutcomes.PostEnded;
            return new GameLeaderboards(leaderboards);
        }

        /// <summary>Moves the reads and the posts forward, and gives their answers.</summary>
        public void Update()
        {
            _playFab?.Update();
            _standIn?.Update();
        }

        /// <summary>
        /// The end of the game: a read or a post that runs goes on in PlayFab, and its answer is dropped.
        /// </summary>
        public void Dispose() => _playFab?.Dispose();
    }
}
