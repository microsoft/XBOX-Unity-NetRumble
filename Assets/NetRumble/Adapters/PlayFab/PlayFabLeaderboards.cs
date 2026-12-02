// NetRumble's leaderboard over the PlayFab adapter's leaderboards: the top 10 rows of GlobalScore, read at most once
// each 30 s. Ported from Godot NetRumble leaderboard_service.gd and services.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.Leaderboards;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.PlayFab.SignIn;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Leaderboards;
using NetRumble.Platform.Networking;
using IMonotonicClock = NetRumble.Platform.IMonotonicClock;
using KitEntry = NetRumble.Adapters.PlayFab.Leaderboards.LeaderboardEntry;
using LeaderboardEntry = NetRumble.Platform.Leaderboards.LeaderboardEntry;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// NetRumble's leaderboard (<see cref="ILeaderboardReader"/>) over the PlayFab adapter's leaderboards
    /// (<see cref="PlayerLeaderboards"/>): the first 10 rows of the title's GlobalScore leaderboard, best first.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Requests.</b> <see cref="ReadTop"/> returns a <see cref="RequestId"/> at once,
    /// and <see cref="Update"/> starts its work. The reads run one at a time,
    /// in the order of their requests, into one page of 10 rows that the reader makes when it starts.
    /// Each request gets exactly one answer, with <see cref="Completed"/>, from <see cref="Update"/>.
    /// </para>
    /// <para>
    /// <b>One read each 30 s.</b> A read costs one call of PlayFab and up to 9 checks of the rows' Xbox IDs.
    /// Every call of PlayFab goes to one host, which the XBOX services Trace Analyzer of the certification
    /// (XR-132) judges with its default limits: more than 30 calls in 300 s is yellow, and 300 is red.
    /// So a read asks PlayFab at most once in <see cref="ReadWait"/> from the start of the last read, which allows
    /// at most 11 reads, about 110 calls of the screen, in 300 s. The reader keeps the last answer, also a failure,
    /// with the sign-in session that it came in. Within the wait, a request of the same session gets that answer again
    /// with no call (<see cref="ReadKept"/>), and the checks of its rows keep their results. <see cref="CanReadAgain"/>
    /// tells the screen when its Refresh asks PlayFab again. A request in another sign-in session reads at once.
    /// </para>
    /// <para>
    /// <b>The sign-in.</b> A read needs the player's PlayFab sign-in. A player who signed in to the game
    /// while the device had no connection has none yet, so a visit of the screen counts as an online choice:
    /// the reader asks for the sign-in once (<see cref="IOnlineSignIn.BeginSignIn"/>),
    /// and it waits while it runs, within the PlayFab adapter's time limit. A sign-in that fails,
    /// or that cannot start, ends the read with <see cref="LeaderboardResult.NoOnlineSignIn"/> and its status,
    /// so the screen says what every online choice says for that sign-in: "Online play is unavailable."
    /// for a player who has no PlayFab account that the game may make (XR-013). While the device is surely offline,
    /// the read ends at once with <see cref="PlatformStatus.NetworkFailure"/>, and asks for no sign-in.
    /// </para>
    /// <para>
    /// <b>The rows.</b> As in Godot, a row without an entity is left out, and a page whose rows were
    /// all unusable is a failure, never an empty leaderboard. A row whose display name is empty,
    /// or is the ID of its entity, gets no name, because an ID is not a name: the screen shows its own word for it.
    /// The reader removes control characters and the spaces at the ends of a name.
    /// </para>
    /// <para>
    /// <b>The end.</b> A sign-out or a new sign-in of the player ends the read with
    /// <see cref="PlatformStatus.Canceled"/>, because the PlayFab adapter cancels the operations of the earlier
    /// session.
    /// <see cref="Dispose"/> lets the running read go at the end of the game; The PlayFab adapter drops its answer.
    /// </para>
    /// <para>
    /// <see cref="ReadEnded"/> gives each end of a read for the outcome lines, and <see cref="ReadKept"/> each
    /// answer given again: counts and a status, never a name or an ID. Use the reader on the main thread only.
    /// </para>
    /// <para>
    /// <b>The profiles.</b> Each answer that worked keeps the entity and the Xbox ID claim of each row,
    /// and <see cref="CheckProfiles"/> checks them one at a time (<see cref="RowProfileChecks"/>):
    /// a row gets View Profile only with an Xbox user ID that belongs to its player. The checks keep the result of
    /// each row for an answer given again within the wait, so the rows of one answer cost at most one check each.
    /// <see cref="ProfileChecksEnded"/> gives the counts for the outcome lines, never an ID.
    /// </para>
    /// <para>
    /// <b>The posts.</b> The leaderboards of the PlayFab adapter are one part for each session,
    /// so this reader owns them, and <see cref="Posts"/> posts the scores of online matches through them.
    /// <see cref="Update"/> moves the checks and the posts forward too, and <see cref="Dispose"/> ends them.
    /// </para>
    /// </remarks>
    public sealed class PlayFabLeaderboards : ILeaderboardReader, IDisposable
    {
        /// <summary>The title's leaderboard of the best scores, with one score column, as in Godot.</summary>
        internal const string BoardName = "GlobalScore";

        // The number of rows that a read asks for, as in Godot.
        private const int TopCount = 10;

        /// <summary>
        /// The least time from the start of one read of PlayFab to the start of the next:
        /// at most 11 reads, about 110 calls of the screen, within any 300 s,
        /// far below the Trace Analyzer's red result at 300 calls of the host of PlayFab.
        /// </summary>
        internal static readonly TimeSpan ReadWait = TimeSpan.FromSeconds(30);

        private readonly PlayerLeaderboards _leaderboards;
        private readonly PlayerSignIn _signIn;
        private readonly IOnlineSignIn _onlineSignIn;
        private readonly IConnectivity _connectivity;
        private readonly IMonotonicClock _clock;
        private readonly PlayFabScorePosts _posts;
        private readonly RowProfileChecks _profiles;
        private readonly LeaderboardPage _page = new LeaderboardPage(TopCount);
        private readonly Queue<RequestId> _waiting = new Queue<RequestId>();
        private readonly char[] _name = new char[LeaderboardPage.MaxDisplayNameLength];
        private readonly char[] _entity = new char[EntityId.MaxLength];
        private long _lastRequest;
        private RequestId _current;
        private bool _askedForSignIn;
        private OperationHandle _operation;
        private bool _disposed;

        // The answer of the last read, which a request within the
        // wait gets again, and the sign-in session that it came in.
        private ReadAnswer _kept;
        private bool _hasKept;
        private EntityId _keptBy;

        // The moment from which a request reads PlayFab again:
        // the start of the last read and the wait. The default has passed.
        private Deadline _readsAgain;

        private PlayFabLeaderboards(
            PlayerLeaderboards leaderboards,
            PlayerSignIn signIn,
            IOnlineSignIn onlineSignIn,
            IConnectivity connectivity,
            IMonotonicClock clock)
        {
            _leaderboards = leaderboards;
            _signIn = signIn;
            _onlineSignIn = onlineSignIn;
            _connectivity = connectivity;
            _clock = clock;
            _posts = new PlayFabScorePosts(leaderboards, signIn, onlineSignIn, connectivity);
            _profiles = new RowProfileChecks(signIn, TopCount);
        }

        /// <inheritdoc />
        public event Action<RequestId, LeaderboardResult>? Completed;

        /// <summary>A read ended, for the outcome lines: its counts and its status, never a name or an ID.</summary>
        public event Action<LeaderboardReadEnd>? ReadEnded;

        /// <summary>
        /// A request within the wait got the answer of the last read again, with no call,
        /// for the outcome lines: the counts and the status of that read, never a name or an ID.
        /// </summary>
        public event Action<LeaderboardReadEnd>? ReadKept;

        /// <inheritdoc />
        public event Action<RequestId, int, string>? ProfileConfirmed
        {
            add => _profiles.Confirmed += value;
            remove => _profiles.Confirmed -= value;
        }

        /// <summary>The checks of every row of a read ended, for the outcome lines: counts only, never an ID.</summary>
        public event Action<ProfileChecksEnd>? ProfileChecksEnded
        {
            add => _profiles.Ended += value;
            remove => _profiles.Ended -= value;
        }

        /// <summary>
        /// The posts of the scores of online matches to GlobalScore, through the same leaderboards of the PlayFab
        /// adapter.
        /// </summary>
        public PlayFabScorePosts Posts => _posts;

        /// <summary>
        /// Starts the PlayFab adapter's leaderboards, after the PlayFab adapter and its sign-in.
        /// They need <c>KitFeatures.Leaderboards</c> in the settings asset.
        /// </summary>
        /// <param name="playFab">The host of the PlayFab adapter, after its start.</param>
        /// <param name="onlineSignIn">The player's sign-in to PlayFab,
        /// which a read asks for when the player has none, and which a post needs.</param>
        /// <param name="connectivity">The device's connection.</param>
        /// <param name="clock">The game's monotonic clock, for the wait between two reads.</param>
        /// <param name="leaderboards">The leaderboards, or null when they did not start.</param>
        /// <returns>
        /// Ok, or the failure of the start: Unavailable when the PlayFab adapter does not run or the feature is off.
        /// </returns>
        public static PlatformResult Start(
            PlayFabRuntimeHost playFab,
            IOnlineSignIn onlineSignIn,
            IConnectivity connectivity,
            IMonotonicClock clock,
            out PlayFabLeaderboards? leaderboards)
        {
            _ = playFab ?? throw new ArgumentNullException(nameof(playFab));
            _ = onlineSignIn ?? throw new ArgumentNullException(nameof(onlineSignIn));
            _ = connectivity ?? throw new ArgumentNullException(nameof(connectivity));
            _ = clock ?? throw new ArgumentNullException(nameof(clock));
            leaderboards = null;

            if (playFab.Runtime is not { } runtime || playFab.SignIn is not { } signIn)
            {
                return PlatformResult.Fail(
                    PlatformStatus.Unavailable,
                    "The PlayFab adapter or its sign-in does not run, so the game has no leaderboard.");
            }

            var settings = new LeaderboardsSettings(
                LeaderboardsSettings.DefaultOperationCapacity,
                LeaderboardsSettings.DefaultCallCapacity,
                TimeSpan.FromSeconds(LeaderboardsSettings.DefaultOperationTimeoutSeconds));
            var created = PlayerLeaderboards.Create(runtime, signIn, settings, out var kitLeaderboards);

            if (created.Failed)
            {
                return KitResults.ToPlatform("PlayerLeaderboards.Create", created);
            }

            leaderboards = new PlayFabLeaderboards(kitLeaderboards, signIn, onlineSignIn, connectivity, clock);
            return PlatformResult.Ok();
        }

        /// <inheritdoc />
        public bool CanReadAgain => !KeepsAnswer;

        // True while a request gets the last answer again: the wait from the start
        // of the last read runs, and the sign-in session is the one of that answer.
        private bool KeepsAnswer => _hasKept && _keptBy == _signIn.EntityId && !_readsAgain.HasPassed(_clock);

        /// <inheritdoc />
        public void CheckProfiles(RequestId read) => _profiles.Check(read);

        /// <inheritdoc />
        public LeaderboardProfileState GetProfileState(RequestId read, int row) => _profiles.State(read, row);

        /// <inheritdoc />
        public void StopProfileChecks() => _profiles.Stop();

        /// <inheritdoc />
        public RequestId ReadTop()
        {
            _lastRequest++;
            var request = new RequestId(_lastRequest);
            _waiting.Enqueue(request);
            return request;
        }

        /// <summary>
        /// Moves the read that runs forward, and starts the next one when it has ended;
        /// then moves the checks of the rows and the posts forward.
        /// Call it once a frame on the main thread, after the PlayFab adapter's pump and the sign-in services.
        /// </summary>
        public void Update()
        {
            if (_disposed)
            {
                return;
            }

            UpdateRead();
            _profiles.Update();
            _posts.Update();
        }

        /// <summary>
        /// The end of the game: the running read, check and post go on in PlayFab,
        /// and their answers are dropped. A second call does nothing.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _profiles.Stop();
            _posts.Dispose();

            if (_operation != default)
            {
                _ = _operation.Release();
                _operation = default;
            }
        }

        private void UpdateRead()
        {
            if (_current.IsNone)
            {
                if (_waiting.Count == 0)
                {
                    return;
                }

                var request = _waiting.Dequeue();

                if (KeepsAnswer)
                {
                    AnswerAgain(request);
                    return;
                }

                _current = request;
                _askedForSignIn = false;
                _hasKept = false;
                _readsAgain = Deadline.After(_clock, ReadWait);
            }

            if (_operation == default)
            {
                TakeSignIn();
                return;
            }

            if (_operation.TryGetResult(out var result))
            {
                _ = _operation.Release();
                _operation = default;
                Answer(
                    result.Succeeded
                        ? Rows()
                        : Failure(KitResults.ToPlatform("PlayerLeaderboards.ReadTop", result), result));
            }
        }

        // The device's connection first, then the player's PlayFab sign-in:
        // the reader asks for it once, and waits while it runs.
        private void TakeSignIn()
        {
            if (_connectivity.IsSurelyOffline)
            {
                Answer(
                    Failure(
                        PlatformResult.Fail(
                            PlatformStatus.NetworkFailure,
                            "The device is offline, so the leaderboard cannot be read."),
                        default));
                return;
            }

            switch (_onlineSignIn.State)
            {
                case OnlineSignInState.SignedIn:
                    StartRead();
                    return;

                case OnlineSignInState.SigningIn:
                    return;

                case OnlineSignInState.NotSignedIn when !_askedForSignIn:
                    _askedForSignIn = true;
                    _onlineSignIn.BeginSignIn();

                    if (_onlineSignIn.State != OnlineSignInState.NotSignedIn)
                    {
                        return;
                    }

                    break;

                case OnlineSignInState.NoPlayer:
                    Answer(
                        Failure(
                            PlatformResult.Fail(
                                PlatformStatus.NotSignedIn,
                                "No player is signed in, so the leaderboard cannot be read."),
                            default));
                    return;
            }

            // The sign-in could not start, or it ended without success.
            // The screen words it as every online choice does.
            var failure = _onlineSignIn.LastFailure;
            Answer(WithoutOnlineSignIn(failure == PlatformStatus.Ok ? PlatformStatus.Failed : failure));
        }

        private void StartRead()
        {
            var started = _leaderboards.ReadTop(BoardName, _page, TopCount, out var operation);

            if (started.Failed)
            {
                Answer(Failure(KitResults.ToPlatform("PlayerLeaderboards.ReadTop", started), started));
                return;
            }

            _operation = operation;
        }

        // The rows of the page, best first. A row without an entity is left out;
        // a page whose rows were all unusable fails.
        private ReadAnswer Rows()
        {
            var entries = new List<LeaderboardEntry>(_page.Count);
            int leftOut = 0;
            _profiles.Reset(_current);

            for (int index = 0; index < _page.Count; index++)
            {
                if (!_page.TryGetEntry(index, out KitEntry row) || row.EntityId.IsEmpty || row.Rank < 1)
                {
                    leftOut++;
                    continue;
                }

                entries.Add(new LeaderboardEntry(row.Rank, NameOf(index, row), row.Score));
                _profiles.Add(row.EntityId, row.ClaimedXboxUserId);
            }

            int skipped = _page.SkippedCount;

            if (entries.Count == 0 && skipped > 0)
            {
                return new ReadAnswer(
                    LeaderboardResult.Failed(
                        PlatformResult.Fail(
                            PlatformStatus.Failed,
                            "PlayFab gave leaderboard rows, but none could be used.")),
                    new LeaderboardReadEnd(0, leftOut, skipped, PlatformStatus.Failed, null, 0));
            }

            return new ReadAnswer(
                new LeaderboardResult(PlatformResult.Ok(), entries),
                new LeaderboardReadEnd(entries.Count, leftOut, skipped, PlatformStatus.Ok, null, 0));
        }

        // The display name of a row, with no control character and no space at its ends;
        // empty when it is the ID of the row's entity.
        private string NameOf(int index, KitEntry row)
        {
            if (_page.CopyDisplayName(index, _name, out int length).Failed || length == 0)
            {
                return string.Empty;
            }

            var name = TrimmedName(new ReadOnlySpan<char>(_name, 0, length));

            if (name.Length > 0 && row.EntityId.CopyTo(_entity, out int entityLength).Succeeded
                && name.AsSpan().SequenceEqual(new ReadOnlySpan<char>(_entity, 0, entityLength)))
            {
                return string.Empty;
            }

            return name;
        }

        private static string TrimmedName(ReadOnlySpan<char> name)
        {
            Span<char> kept = stackalloc char[name.Length];
            int count = 0;

            foreach (char character in name)
            {
                if (!char.IsControl(character))
                {
                    kept[count++] = character;
                }
            }

            return ((ReadOnlySpan<char>)kept.Slice(0, count)).Trim().ToString();
        }

        private static ReadAnswer Failure(PlatformResult outcome, KitResult kit)
        {
            string? kitError = kit.Failed ? kit.Code.ToString() : null;
            return new ReadAnswer(
                LeaderboardResult.Failed(outcome),
                new LeaderboardReadEnd(0, 0, 0, outcome.Status, kitError, kit.Failed ? kit.HResult : 0));
        }

        // A read that the player's missing PlayFab sign-in ended,
        // with the status of that sign-in. Its line gives that status alone.
        private static ReadAnswer WithoutOnlineSignIn(PlatformStatus failure)
            => new ReadAnswer(
                LeaderboardResult.NoOnlineSignIn(
                    failure,
                    "The player has no PlayFab sign-in, so the leaderboard cannot be read."),
                new LeaderboardReadEnd(0, 0, 0, failure, null, 0));

        private void Answer(ReadAnswer answer)
        {
            var request = _current;
            _current = RequestId.None;

            // A read that failed has no rows to check, and the checks of the earlier rows end.
            if (!answer.Result.Outcome.Succeeded)
            {
                _profiles.Reset(request);
            }

            _kept = Copy(answer);
            _hasKept = true;
            _keptBy = _signIn.EntityId;
            ReadEnded?.Invoke(answer.End);
            Completed?.Invoke(request, answer.Result);
        }

        // A copy of an answer with its own list of entries, so the reader never shares the list that the screen gets.
        private static ReadAnswer Copy(ReadAnswer answer)
            => answer.Result.Outcome.Succeeded
                ? new ReadAnswer(
                    new LeaderboardResult(answer.Result.Outcome, new List<LeaderboardEntry>(answer.Result.Entries)),
                    answer.End)
                : answer;

        // Gives the last answer again to a request within the wait, with no call. The rows of an answer that worked,
        // with the results of their checks, go to the request, and the request gets a new list of the same entries.
        private void AnswerAgain(RequestId request)
        {
            var result = _kept.Result;

            if (result.Outcome.Succeeded)
            {
                _profiles.Keep(request);
                result = new LeaderboardResult(result.Outcome, new List<LeaderboardEntry>(result.Entries));
            }

            ReadKept?.Invoke(_kept.End);
            Completed?.Invoke(request, result);
        }

        private readonly struct ReadAnswer
        {
            public ReadAnswer(LeaderboardResult result, LeaderboardReadEnd end)
            {
                Result = result;
                End = end;
            }

            public LeaderboardResult Result { get; }

            public LeaderboardReadEnd End { get; }
        }
    }

    /// <summary>
    /// How one read of the leaderboard ended, for the outcome lines. Counts, a status and the PlayFab adapter's code
    /// only.
    /// </summary>
    public readonly struct LeaderboardReadEnd
    {
        internal LeaderboardReadEnd(
            int rows,
            int leftOut,
            int skipped,
            PlatformStatus status,
            string? kitError,
            int code)
        {
            Rows = rows;
            LeftOut = leftOut;
            Skipped = skipped;
            Status = status;
            KitError = kitError;
            Code = code;
        }

        /// <summary>The rows that the screen gets.</summary>
        public int Rows { get; }

        /// <summary>The rows of the page that the reader left out: no entity, or no place.</summary>
        public int LeftOut { get; }

        /// <summary>
        /// The rows that PlayFab gave and the page could not keep, such as a score that is not a whole number.
        /// </summary>
        public int Skipped { get; }

        /// <summary>
        /// Ok for a read that worked, also on an empty leaderboard; the status of a failure otherwise.
        /// </summary>
        public PlatformStatus Status { get; }

        /// <summary>The name of the PlayFab adapter's error code of a call that failed, or null.</summary>
        public string? KitError { get; }

        /// <summary>The HRESULT of the PlayFab adapter's call that failed, or 0.</summary>
        public int Code { get; }
    }
}
