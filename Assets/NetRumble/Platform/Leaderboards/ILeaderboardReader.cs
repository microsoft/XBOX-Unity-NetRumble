// NetRumble's seam for the game's leaderboard: the best scores of all players, for the Leaderboards screen.
// Ported from Godot NetRumble leaderboard_service.gd and services.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;

namespace NetRumble.Platform.Leaderboards
{
    public enum LeaderboardProfileState : byte
    {
        Pending = 0,
        NoIdentity = 1,
        Unconfirmed = 2,
        Confirmed = 3,
    }

    /// <summary>One entry of the leaderboard: the place, the player's name and the score.</summary>
    /// <remarks>
    /// The name identifies a player, so never write it to a log. The screens show it only through the one function that
    /// makes every player name on screen, which masks it when a run masks identities. <see cref="ToString"/> shows only
    /// the numbers.
    /// </remarks>
    public readonly struct LeaderboardEntry
    {
        private readonly string? _playerName;

        /// <param name="rank">The place on the leaderboard: 1 for the best score.</param>
        /// <param name="playerName">The player's name, as the leaderboard gives it. Never write it to a log.</param>
        /// <param name="score">The score.</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="rank"/> is less than 1.</exception>
        /// <exception cref="ArgumentNullException"><paramref name="playerName"/> is null.</exception>
        public LeaderboardEntry(int rank, string playerName, long score)
        {
            if (rank < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(rank), "A place on a leaderboard starts at 1.");
            }

            Rank = rank;
            _playerName = playerName ?? throw new ArgumentNullException(nameof(playerName));
            Score = score;
        }

        /// <summary>The place on the leaderboard: 1 for the best score.</summary>
        public int Rank { get; }

        /// <summary>The player's name, as the leaderboard gives it. Never write it to a log.</summary>
        public string PlayerName => _playerName ?? string.Empty;

        /// <summary>The score.</summary>
        public long Score { get; }

        /// <summary>A text for a log line: the place and the score, never the name.</summary>
        public override string ToString()
            => "place "
                + Rank.ToString(CultureInfo.InvariantCulture)
                + ", score "
                + Score.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>The answer to one read of the leaderboard.</summary>
    public readonly struct LeaderboardResult
    {
        private readonly IReadOnlyList<LeaderboardEntry>? _entries;

        /// <param name="outcome">How the read ended.</param>
        /// <param name="entries">The entries, best first: a new list for this answer,
        /// which nobody else holds. Empty after a failed read.</param>
        /// <exception cref="ArgumentNullException"><paramref name="entries"/> is null.</exception>
        public LeaderboardResult(PlatformResult outcome, IReadOnlyList<LeaderboardEntry> entries)
            : this(outcome, entries, PlatformStatus.Ok)
        {
        }

        private LeaderboardResult(
            PlatformResult outcome,
            IReadOnlyList<LeaderboardEntry> entries,
            PlatformStatus onlineSignInFailure)
        {
            Outcome = outcome;
            _entries = entries ?? throw new ArgumentNullException(nameof(entries));
            OnlineSignInFailure = onlineSignInFailure;
        }

        /// <summary>
        /// How the read ended. A read that worked on an empty
        /// leaderboard has <see cref="PlatformStatus.Ok"/> and no entry.
        /// </summary>
        public PlatformResult Outcome { get; }

        /// <summary>The entries, best first. Empty after a failed read.</summary>
        public IReadOnlyList<LeaderboardEntry> Entries => _entries ?? Array.Empty<LeaderboardEntry>();

        /// <summary>
        /// For a read that failed because the player has no sign-in to the online service, and the sign-in that
        /// the read asked for did not work or could not start, the status of that sign-in. It says which words
        /// the screen shows: the words that the online entry gives the same failure. Ok for every other read.
        /// </summary>
        public PlatformStatus OnlineSignInFailure { get; }

        /// <summary>A read that failed, with no entry.</summary>
        public static LeaderboardResult Failed(PlatformResult outcome)
            => new LeaderboardResult(outcome, Array.Empty<LeaderboardEntry>());

        /// <summary>
        /// A read that failed, with no entry, because the player has no sign-in to the online service,
        /// and the sign-in that the read asked for ended with <paramref name="failure"/> or could not start.
        /// </summary>
        /// <param name="failure">The status of that sign-in. It is also the status of <see cref="Outcome"/>.</param>
        /// <param name="diagnostics">The raw detail for the log, or null.</param>
        /// <exception cref="ArgumentException"><paramref name="failure"/> is Ok, so nothing failed.</exception>
        public static LeaderboardResult NoOnlineSignIn(PlatformStatus failure, string? diagnostics)
        {
            if (failure == PlatformStatus.Ok)
            {
                throw new ArgumentException("A sign-in that worked is not a failure.", nameof(failure));
            }

            return new LeaderboardResult(
                PlatformResult.Fail(failure, diagnostics),
                Array.Empty<LeaderboardEntry>(),
                failure);
        }

        /// <summary>
        /// A text for a log line: the result and the number of entries,
        /// and the status of a sign-in to the online service that did not work, never a name.
        /// </summary>
        public override string ToString()
            => Outcome + ", " + Entries.Count.ToString(CultureInfo.InvariantCulture) + " entries"
                + (OnlineSignInFailure == PlatformStatus.Ok ? string.Empty : ", online sign-in " + OnlineSignInFailure);
    }

    /// <summary>
    /// NetRumble's seam for the game's leaderboard: the best scores of all players, best first, for the Leaderboards
    /// screen.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A read asks the service only once the reader's wait from the start of its last
    /// read has passed (<see cref="CanReadAgain"/>). Within that wait, a read answers with the answer of the last read,
    /// also a failure, and makes no call, so the screen shows that answer again, never an older board.
    /// A read that worked on an empty leaderboard is no failure: it has no entry.
    /// </para>
    /// <para>
    /// <b>Requests.</b> <see cref="ReadTop"/> returns a <see cref="RequestId"/> at once,
    /// and starts no work of a service in the call. The reader answers each request exactly once,
    /// with <see cref="Completed"/>. The game ignores the answer of a read that it no longer waits for.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread. The reader raises <see cref="Completed"/> there,
    /// from its own update, and never while a call into the reader runs.
    /// </para>
    /// <para>
    /// The adapter over the PlayFab adapter reads the title's leaderboard. In a session without it,
    /// such as a session in which the PlayFab adapter does not run, <see cref="UnavailableLeaderboardReader"/>
    /// answers each read with <see cref="PlatformStatus.Unavailable"/>, so the screen says that this
    /// build does not have the feature. A read that cannot get the player's sign-in to the online
    /// service answers with <see cref="LeaderboardResult.NoOnlineSignIn"/>, so the screen says what
    /// every online choice says for that sign-in, also for a player whom the online service refuses.
    /// </para>
    /// <para>
    /// <b>Profiles.</b> After a read that worked, <see cref="CheckProfiles"/> asks the services which
    /// rows have an Xbox user ID that belongs to the row's player, one row at a time, for View Profile.
    /// Each such row comes with <see cref="ProfileConfirmed"/>, from the reader's own update.
    /// <see cref="StopProfileChecks"/>, which the screen calls when it reads again and when it closes,
    /// ends the check that runs. The reader keeps the results of the checks of its last answer, so the checks of an
    /// answer that a read within the wait gives again confirm the rows that they confirmed, and check only the rows
    /// that they have not checked yet. An Xbox user ID names a player: never show it, and never write it to a log.
    /// </para>
    /// </remarks>
    public interface ILeaderboardReader
    {
        /// <summary>Reads the first entries of the game's leaderboard, best first, for the signed-in player.</summary>
        RequestId ReadTop();

        /// <summary>
        /// True when a read now asks the service: the reader's wait from the start of its last read has passed.
        /// Otherwise a read answers with the answer of the last read and makes no call.
        /// </summary>
        bool CanReadAgain { get; }

        /// <summary>A read ended, with its answer. Raised once for each request.</summary>
        event Action<RequestId, LeaderboardResult>? Completed;

        /// <summary>
        /// Starts the checks of the Xbox user IDs of the entries of <paramref name="read"/>,
        /// the last read that worked. Does nothing for another read.
        /// </summary>
        void CheckProfiles(RequestId read);

        LeaderboardProfileState GetProfileState(RequestId read, int row);

        /// <summary>Ends the checks of the entries. A check that runs ends, and its answer is dropped.</summary>
        void StopProfileChecks();

        /// <summary>
        /// An entry of a read has an Xbox user ID that belongs to its player: the read,
        /// the index of the entry in its answer, and the ID as a decimal number, for the platform's profile card.
        /// </summary>
        event Action<RequestId, int, string>? ProfileConfirmed;
    }
}
