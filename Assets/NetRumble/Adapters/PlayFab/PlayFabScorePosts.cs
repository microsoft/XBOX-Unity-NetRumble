// NetRumble's score posts over the PlayFab adapter, only when a score is higher than the player's best.
// Ported from Godot NetRumble leaderboard_service.gd and services.gd.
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
using KitEntry = NetRumble.Adapters.PlayFab.Leaderboards.LeaderboardEntry;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>Where a score post ended.</summary>
    public enum ScorePostStage : byte
    {
        /// <summary>Before the guard: the player had no PlayFab sign-in, or the device was surely offline.</summary>
        Check = 0,

        /// <summary>While the post waited: the player changed, so the post went nowhere.</summary>
        Wait = 1,

        /// <summary>The player's best score that the poster knew already decided it, with no read.</summary>
        Known = 2,

        /// <summary>The read of the player's own row decided it, or failed.</summary>
        Read = 3,

        /// <summary>The post of the score ended.</summary>
        Post = 4,
    }

    /// <summary>
    /// NetRumble's score posts (<see cref="IScorePoster"/>, <see cref="IScoreSubmissions"/>) over the PlayFab adapter's
    /// leaderboards (<see cref="PlayerLeaderboards"/>): the final score of the local player of each finished online
    /// match goes to the title's leaderboard, only when it is higher than the player's best score there.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The guard.</b> As in Godot, the poster posts only a score that is higher than the player's best score.
    /// A score that is not higher than the best score that the poster knows already needs no call.
    /// Every other score reads the player's own row first, with one row around it, and keeps the greater of the
    /// published score and the known best. A failed read posts nothing, and so does a page with rows that holds no
    /// row of the player, because neither proves that the player has no score. A successful empty page means no row.
    /// Before the post, the score becomes the known best; a failed post restores the known best.
    /// The read and the post are two calls, so another device of the same player can post between them, as in Godot.
    /// </para>
    /// <para>
    /// <b>One at a time.</b> One guard runs at a time, and a later score waits for it. A post needs the player's
    /// PlayFab sign-in, and it never starts one. A post that fails is dropped: the poster never sends it later.
    /// A change of the player drops the scores that wait, and the PlayFab adapter cancels the read or the post that
    /// runs.
    /// </para>
    /// <para>
    /// <b>The last submission.</b> <see cref="Last"/> gives the newest score of the signed-in player: pending from its
    /// <see cref="Post"/>, then its end. An older post that ends later does not replace it. <see cref="Changed"/> and
    /// <see cref="PostEnded"/> come from <see cref="Update"/>. Use the poster on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class PlayFabScorePosts : IScorePoster, IScoreSubmissions, IDisposable
    {
        // The rows around the player's own row that the read of the published best asks for, as Godot asks for 1.
        private const int SurroundingCount = 1;

        private readonly PlayerLeaderboards _leaderboards;
        private readonly PlayerSignIn _signIn;
        private readonly IOnlineSignIn _onlineSignIn;
        private readonly IConnectivity _connectivity;
        private readonly LeaderboardPage _ownRows = new LeaderboardPage(SurroundingCount + 1);
        private readonly Queue<WaitingPost> _waiting = new Queue<WaitingPost>();
        private WaitingPost _current;
        private GuardStep _step;
        private OperationHandle _operation;
        private EntityId _bestOwner;
        private long _best;
        private bool _hasBest;
        private bool _restoreHasBest;
        private long _restoreBest;
        private EntityId _lastOwner;
        private ScoreSubmission _last;
        private int _lastSerial;
        private bool _lastChanged;
        private bool _disposed;

        internal PlayFabScorePosts(
            PlayerLeaderboards leaderboards,
            PlayerSignIn signIn,
            IOnlineSignIn onlineSignIn,
            IConnectivity connectivity)
        {
            _leaderboards = leaderboards ?? throw new ArgumentNullException(nameof(leaderboards));
            _signIn = signIn ?? throw new ArgumentNullException(nameof(signIn));
            _onlineSignIn = onlineSignIn ?? throw new ArgumentNullException(nameof(onlineSignIn));
            _connectivity = connectivity ?? throw new ArgumentNullException(nameof(connectivity));
        }

        private enum GuardStep : byte
        {
            Idle,
            Reading,
            Posting,
        }

        /// <inheritdoc />
        public event Action? Changed;

        /// <summary>
        /// A post ended, for the outcome lines: its end and its stage, never a score, a name or an ID.
        /// </summary>
        public event Action<ScorePostEnd>? PostEnded;

        /// <inheritdoc />
        public ScoreSubmission Last => !_lastOwner.IsEmpty && _lastOwner == _signIn.EntityId ? _last : default;

        /// <inheritdoc />
        public void Post(long score)
        {
            if (_disposed)
            {
                return;
            }

            var owner = _signIn.EntityId;
            _lastSerial++;
            _waiting.Enqueue(new WaitingPost(owner, score, _lastSerial));
            SetLast(owner, new ScoreSubmission(ScoreSubmissionState.Pending, score, 0));
        }

        /// <summary>
        /// Moves the guard that runs forward, and starts the next one when it has ended.
        /// Call it once a frame on the main thread, after the PlayFab adapter's pump.
        /// </summary>
        public void Update()
        {
            if (_disposed)
            {
                return;
            }

            if (_step != GuardStep.Idle)
            {
                Continue();
            }

            while (_step == GuardStep.Idle && _waiting.Count > 0)
            {
                StartNext();
            }

            if (_lastChanged)
            {
                _lastChanged = false;
                Changed?.Invoke();
            }
        }

        /// <summary>
        /// The end of the game: the running read or post goes on in PlayFab,
        /// and its answer is dropped. A second call does nothing.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _waiting.Clear();
            _step = GuardStep.Idle;

            if (_operation != default)
            {
                _ = _operation.Release();
                _operation = default;
            }
        }

        // The checks of the sign-in and the connection, then the known best, then the read of the player's own row.
        private void StartNext()
        {
            _current = _waiting.Dequeue();
            var post = _current;

            if (_onlineSignIn.State != OnlineSignInState.SignedIn)
            {
                Fail(ScorePostStage.Check, PlatformStatus.NotSignedIn, default);
                return;
            }

            if (post.Owner.IsEmpty || post.Owner != _signIn.EntityId)
            {
                Fail(ScorePostStage.Wait, PlatformStatus.Canceled, default);
                return;
            }

            if (_connectivity.IsSurelyOffline)
            {
                Fail(ScorePostStage.Check, PlatformStatus.NetworkFailure, default);
                return;
            }

            if (TryGetKnownBest(post.Owner, out long best) && post.Score <= best)
            {
                End(ScoreSubmissionState.NotHigher, ScorePostStage.Known, PlatformStatus.Ok, default, best);
                return;
            }

            var started = ScoreBoardNames.ForSession(_signIn, out var board);
            var operation = default(OperationHandle);

            if (started.Succeeded)
            {
                started = _leaderboards.ReadAroundPlayer(board, _ownRows, SurroundingCount, out operation);
            }

            if (started.Failed)
            {
                Fail(
                    ScorePostStage.Read,
                    KitResults.ToPlatform("PlayerLeaderboards.ReadAroundPlayer", started).Status,
                    started);
                return;
            }

            _operation = operation;
            _step = GuardStep.Reading;
        }

        private void Continue()
        {
            if (!_operation.TryGetResult(out var result))
            {
                return;
            }

            _ = _operation.Release();
            _operation = default;

            if (_step == GuardStep.Reading)
            {
                AfterRead(result);
            }
            else
            {
                AfterPost(result);
            }
        }

        // The published best seeds the known best; only a higher score goes on to the post.
        private void AfterRead(KitResult result)
        {
            var post = _current;

            if (result.Failed)
            {
                Fail(
                    ScorePostStage.Read,
                    KitResults.ToPlatform("PlayerLeaderboards.ReadAroundPlayer", result).Status,
                    result);
                return;
            }

            if (!TryReadOwnBest(post.Owner, out bool found, out long published))
            {
                Fail(ScorePostStage.Read, PlatformStatus.Failed, default);
                return;
            }

            // An older read never lowers a best that this session knows PlayFab took.
            if (found && (!TryGetKnownBest(post.Owner, out long known) || published > known))
            {
                SetKnownBest(post.Owner, published);
            }

            if (TryGetKnownBest(post.Owner, out long best) && post.Score <= best)
            {
                End(ScoreSubmissionState.NotHigher, ScorePostStage.Read, PlatformStatus.Ok, default, best);
                return;
            }

            _restoreHasBest = TryGetKnownBest(post.Owner, out _restoreBest);
            SetKnownBest(post.Owner, post.Score);
            var started = ScoreBoardNames.ForSession(_signIn, out var board);
            var operation = default(OperationHandle);

            if (started.Succeeded)
            {
                started = _leaderboards.SubmitScore(board, post.Score, out operation);
            }

            if (started.Failed)
            {
                RestoreKnownBest(post.Owner);
                Fail(
                    ScorePostStage.Post,
                    KitResults.ToPlatform("PlayerLeaderboards.SubmitScore", started).Status,
                    started);
                return;
            }

            _operation = operation;
            _step = GuardStep.Posting;
        }

        private void AfterPost(KitResult result)
        {
            if (result.Failed)
            {
                RestoreKnownBest(_current.Owner);
                Fail(
                    ScorePostStage.Post,
                    KitResults.ToPlatform("PlayerLeaderboards.SubmitScore", result).Status,
                    result);
                return;
            }

            End(ScoreSubmissionState.Submitted, ScorePostStage.Post, PlatformStatus.Ok, default, 0);
        }

        // The highest score of the player's own rows. False when the page has rows, or rows that it skipped,
        // but no row of the player: that proves nothing about the player's score. A successful empty page means no row.
        private bool TryReadOwnBest(EntityId owner, out bool found, out long best)
        {
            found = false;
            best = 0;

            for (int index = 0; index < _ownRows.Count; index++)
            {
                if (_ownRows.TryGetEntry(index, out KitEntry row)
                    && row.EntityId == owner
                    && (!found || row.Score > best))
                {
                    best = row.Score;
                    found = true;
                }
            }

            return found || (_ownRows.Count == 0 && _ownRows.SkippedCount == 0);
        }

        private bool TryGetKnownBest(EntityId owner, out long best)
        {
            best = _best;
            return _hasBest && _bestOwner == owner;
        }

        private void SetKnownBest(EntityId owner, long best)
        {
            _bestOwner = owner;
            _best = best;
            _hasBest = true;
        }

        private void RestoreKnownBest(EntityId owner)
        {
            if (_bestOwner != owner)
            {
                return;
            }

            _best = _restoreBest;
            _hasBest = _restoreHasBest;
        }

        private void Fail(ScorePostStage stage, PlatformStatus status, KitResult kit)
            => End(
                ScoreSubmissionState.Failed,
                stage,
                status == PlatformStatus.Ok ? PlatformStatus.Failed : status,
                kit,
                0);

        private void End(
            ScoreSubmissionState state,
            ScorePostStage stage,
            PlatformStatus status,
            KitResult kit,
            long best)
        {
            var post = _current;
            _current = default;
            _step = GuardStep.Idle;
            PostEnded?.Invoke(
                new ScorePostEnd(
                    state,
                    stage,
                    status,
                    kit.Failed ? kit.Code.ToString() : null,
                    kit.Failed ? kit.HResult : 0));

            // Only the newest post of the player gives the last submission.
            if (post.Serial == _lastSerial)
            {
                SetLast(
                    post.Owner,
                    new ScoreSubmission(state, post.Score, state == ScoreSubmissionState.NotHigher ? best : 0));
            }
        }

        private void SetLast(EntityId owner, ScoreSubmission submission)
        {
            _lastOwner = owner;
            _last = submission;
            _lastChanged = true;
        }

        private readonly struct WaitingPost
        {
            public WaitingPost(EntityId owner, long score, int serial)
            {
                Owner = owner;
                Score = score;
                Serial = serial;
            }

            // The player's PlayFab entity when the score came.
            public EntityId Owner { get; }

            public long Score { get; }

            public int Serial { get; }
        }
    }

    /// <summary>
    /// How one score post ended, for the outcome lines. Its end, its stage, a status and the PlayFab adapter's code
    /// only.
    /// </summary>
    public readonly struct ScorePostEnd
    {
        internal ScorePostEnd(
            ScoreSubmissionState state,
            ScorePostStage stage,
            PlatformStatus status,
            string? kitError,
            int code)
        {
            State = state;
            Stage = stage;
            Status = status;
            KitError = kitError;
            Code = code;
        }

        /// <summary>
        /// <see cref="ScoreSubmissionState.Submitted"/>,
        /// <see cref="ScoreSubmissionState.NotHigher"/> or <see cref="ScoreSubmissionState.Failed"/>.
        /// </summary>
        public ScoreSubmissionState State { get; }

        /// <summary>Where the post ended.</summary>
        public ScorePostStage Stage { get; }

        /// <summary>Ok for a post that went or that was not higher; the status of a failure otherwise.</summary>
        public PlatformStatus Status { get; }

        /// <summary>The name of the PlayFab adapter's error code of a call that failed, or null.</summary>
        public string? KitError { get; }

        /// <summary>The HRESULT of the PlayFab adapter's call that failed, or 0.</summary>
        public int Code { get; }
    }
}
