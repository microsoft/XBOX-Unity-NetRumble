using System;
using System.Threading.Tasks;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.PlayFab.SignIn;
using Unity.Profiling;
using PF = global::PlayFab;

namespace NetRumble.Adapters.PlayFab.Leaderboards
{
    /// <summary>
    /// Submits the signed-in player's scores to PlayFab leaderboards, and reads rows of the leaderboards back.
    /// A read of 2 or more rows needs the SDK copy in Packages/microsoft.playfab.sdk.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It uses PlayFab's entity leaderboards with the entity of the <see cref="PlayerSignIn"/>,
    /// as Godot NetRumble does with its "GlobalScore" board: <see cref="SubmitScore"/> writes one score
    /// into the first score column of a leaderboard, <see cref="ReadTop"/> asks for the rows from
    /// the first position, and <see cref="ReadAroundPlayer"/> asks for the rows around the player.
    /// It does not use PlayFab's statistics. A leaderboard that a statistic feeds refuses <see cref="SubmitScore"/>.
    /// </para>
    /// <para>
    /// Use the SDK copy in Packages/microsoft.playfab.sdk for <see cref="ReadTop"/> with a count of 2 or more,
    /// and for <see cref="ReadAroundPlayer"/>. The adapter does not check at run time which SDK the game holds.
    /// Keep each leaderboard at one column: <see cref="SubmitScore"/> writes one score.
    /// </para>
    /// <para>
    /// Each submit and each read is an operation with a deadline, and the game can cancel it.
    /// The PlayFab SDK cannot cancel its calls. So a cancel or a deadline ends the operation at once,
    /// with exactly one final result, while the PlayFab call goes on. When that call ends,
    /// the PlayFab adapter drops its answer. A read copies its rows into a <see cref="LeaderboardPage"/> that the game
    /// owns.
    /// </para>
    /// <para>
    /// The operations belong to the sign-in session. When the player signs out, or another sign-in gives a new entity,
    /// the running operations end with <see cref="KitErrorCode.Canceled"/>, and their answers never reach the game.
    /// The leaderboards own no native handle: they use the entity of the sign-in, which the sign-in owns.
    /// </para>
    /// <para>
    /// Players post their own scores, so a player can cheat. Do not use a leaderboard that clients write as a protected
    /// competitive board. A client of the title can also write any text into the metadata of its own row. So the Xbox
    /// user ID of a row is only a claim: confirm it with <see cref="PlayerSignIn.XboxIdOwnerLookup"/> before you use
    /// it. The runtime pumps the leaderboards as an <see cref="IKitSubsystem"/>. Use them on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class PlayerLeaderboards : IKitSubsystem
    {
        /// <summary>
        /// The longest leaderboard name that the PlayFab adapter accepts.
        /// </summary>
        /// <remarks>
        /// This is the PlayFab adapter's own limit. The SDK and the PlayFab API reference give no limit for leaderboard
        /// names.
        /// </remarks>
        public const int MaxLeaderboardNameLength = 128;

        /// <summary>
        /// The largest number of rows around the player that
        /// <see cref="ReadAroundPlayer"/> asks for, besides the player's own row.
        /// </summary>
        /// <remarks>
        /// The answer then fills a page of <see cref="LeaderboardPage.MaxCapacity"/> rows.
        /// The PlayFab API reference gives no limit. Godot NetRumble's PlayFab add-on asks for at most 100.
        /// </remarks>
        public const int MaxSurroundingEntries = LeaderboardPage.MaxCapacity - 1;

        private const char FirstNameCharacter = ' ';
        private const char LastNameCharacter = '~';
        private const string NoFeatureMessage =
            "The PlayFab adapter leaderboards need KitFeatures.Leaderboards. Turn it on in the settings.";
        private const string SubmittedMessage = "PlayFab accepted a leaderboard score.";
        private const string SubmitFailedMessage = "The PlayFab adapter could not submit a leaderboard score.";
        private const string ReadMessage = "The PlayFab adapter read a leaderboard. Rows:";
        private const string ReadFailedMessage = "The PlayFab adapter could not read a leaderboard.";
        private const string SessionEndedMessage =
            "The player signed out, or signed in again. "
                + "The PlayFab adapter ended the leaderboard operations of the earlier session.";
        private const string KeyUnreadableMessage =
            "The PlayFab adapter could not read the key of the player's PlayFab entity.";
        private const string TaskNotKeptMessage =
            "The PlayFab adapter could not keep the task of a leaderboard call. This is a bug.";
        private const string ReadTargetLostMessage = "The PlayFab adapter lost the page of a leaderboard read. This is "
            + "a bug.";
        private const string CallsStillRunMessage =
            "A PlayFab call of the leaderboards still runs after the time limit of the shutdown. "
                + "The PlayFab adapter drops its answer, and closes PlayFab services only after the call ends.";
        private const string StateChangeRefusedMessage =
            "The PlayFab adapter refused a change of the leaderboards' state. This is a bug. Refused state:";

        private static readonly ProfilerMarker PumpMarker =
            new ProfilerMarker(KitMarkerNames.Package + "Leaderboards.Pump");

        private readonly PlayerSignIn _signIn;
        private readonly KitLog _log;
        private readonly IMonotonicClock _clock;
        private readonly TimeSpan _operationTimeout;
        private readonly int _callCapacity;
        private readonly OperationTable _operations;
        private readonly StateMachine<LeaderboardsState> _state;
        private readonly SdkTaskQueue<PF.PFResult> _submits;
        private readonly SdkTaskQueue<PF.PFResult<PF.PFLeaderboardsGetEntityLeaderboardResponse>> _reads;
        private readonly LeaderboardCalls _calls;
        private readonly SdkTaskTargets<LeaderboardPage> _readTargets;
        private readonly SubmitReceiver _submitReceiver;
        private readonly ReadReceiver _readReceiver;

        // The entity of the sign-in session that the running operations belong to.
        // The PlayFab adapter only compares it with the entity that the sign-in gives now.
        // Each call into the SDK uses the entity of the sign-in at that moment, never a kept one.
        private PF.PFEntity _sessionEntity;

        // The key of the session's entity, which the first command of the session reads.
        private PF.PFEntityKey _playerKey;
        private bool _hasPlayerKey;

        // The Xbox ID claim of the session's player, which the first command
        // of the session makes with the key. Null without an Xbox user ID.
        private string _xboxIdClaim;

        // Creation is the warm-up of the leaderboards: they allocate their tables here.
        private PlayerLeaderboards(
            KitRuntime runtime,
            PlayerSignIn signIn,
            LeaderboardsSettings settings,
            LeaderboardTasks tasks)
        {
            _signIn = signIn;
            _log = runtime.Log;
            _clock = runtime.Clock;
            _operationTimeout = settings.OperationTimeout;
            _callCapacity = tasks.Capacity;
            _operations = new OperationTable(settings.OperationCapacity);
            _state = new StateMachine<LeaderboardsState>(
                LeaderboardsState.Running,
                new StateTransition<LeaderboardsState>(LeaderboardsState.Running, LeaderboardsState.ShuttingDown),
                new StateTransition<LeaderboardsState>(LeaderboardsState.ShuttingDown, LeaderboardsState.ShutDown));
            _submits = tasks.Submits;
            _reads = tasks.Reads;
            _calls = new LeaderboardCalls();
            _readTargets = new SdkTaskTargets<LeaderboardPage>(tasks.Capacity);
            _submitReceiver = new SubmitReceiver(this);
            _readReceiver = new ReadReceiver(this);
        }

        /// <summary>
        /// Gets the current state.
        /// </summary>
        public LeaderboardsState State
        {
            [HotPath]
            get => _state.Current;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// It becomes true when every PlayFab call that the leaderboards started has ended.
        /// This holds after a forced shutdown too.
        /// </remarks>
        public bool IsShutDown => _state.Current == LeaderboardsState.ShutDown && !HasCalls();

        /// <summary>
        /// Creates the leaderboards, and adds them to the runtime as a subsystem.
        /// </summary>
        /// <param name="runtime">The running runtime.</param>
        /// <param name="signIn">The sign-in of the same runtime.
        /// The leaderboards use the entity of its signed-in player.</param>
        /// <param name="settings">The sizes of the leaderboards' tables,
        /// and the time limit of each submit and each read.</param>
        /// <param name="leaderboards">The leaderboards, or null when the creation failed.</param>
        /// <returns>
        /// Success. <see cref="KitErrorCode.InvalidArgument"/> for a null runtime, sign-in or settings.
        /// <see cref="KitErrorCode.ShutDown"/> after the shutdown of the runtime or of the sign-in has begun.
        /// <see cref="KitErrorCode.FeatureUnavailable"/> when <see cref="KitFeatures.Leaderboards"/>
        /// is off in the settings asset. <see cref="KitErrorCode.PoolFull"/> when the
        /// runtime has no room for another subsystem or for more SDK task queues.
        /// </returns>
        /// <remarks>
        /// <para>
        /// Create them after the sign-in. The runtime shuts the subsystems down in reverse order,
        /// so the leaderboards stop before the sign-in closes the player's entity.
        /// </para>
        /// <para>
        /// The settings give the size of the tables: <see cref="LeaderboardsSettings.OperationCapacity"/> operations,
        /// and <see cref="LeaderboardsSettings.CallCapacity"/> PlayFab calls of each kind, submits and reads.
        /// The leaderboards allocate their tables here, so create them at start-up.
        /// </para>
        /// </remarks>
        public static KitResult Create(
            KitRuntime runtime,
            PlayerSignIn signIn,
            LeaderboardsSettings settings,
            out PlayerLeaderboards leaderboards)
        {
            leaderboards = null;
            if (runtime is null || signIn is null || settings is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            SignInState signInState = signIn.State;
            if (runtime.State != KitRuntimeState.Running
                || signInState == SignInState.ShuttingDown
                || signInState == SignInState.ShutDown)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (!runtime.Configuration.IsEnabled(KitFeatures.Leaderboards))
            {
                runtime.Log.Write(LogLevel.Error, NoFeatureMessage);
                return KitResult.Failure(KitErrorCode.FeatureUnavailable);
            }

            KitResult queued =
                LeaderboardTasks.Create(runtime.SdkTasks, settings.CallCapacity, out LeaderboardTasks tasks);
            if (queued.Failed)
            {
                return queued;
            }

            var created = new PlayerLeaderboards(runtime, signIn, settings, tasks);
            KitResult added = runtime.AddSubsystem(created);
            if (added.Failed)
            {
                return added;
            }

            leaderboards = created;
            return KitResult.Success;
        }

        /// <summary>
        /// Submits a score of the signed-in player to a leaderboard.
        /// </summary>
        /// <param name="leaderboardName">
        /// The name of the leaderboard, for example "GlobalScore": 1 to <see cref="MaxLeaderboardNameLength"/>
        /// printable ASCII characters. Use a constant, so that the call makes no string.
        /// </param>
        /// <param name="score">The score. The PlayFab adapter writes it into the first score column of the
        /// leaderboard.</param>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the submit started. <see cref="KitErrorCode.InvalidArgument"/> for a null name.
        /// <see cref="KitErrorCode.InvalidText"/> or <see cref="KitErrorCode.TextTooLong"/> for a name that is
        /// not valid. <see cref="KitErrorCode.InvalidState"/> with a retry hint when no player is signed in.
        /// <see cref="KitErrorCode.PoolFull"/> when too many handles are not released,
        /// or too many earlier submits still run. <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// <see cref="KitErrorCode.FeatureUnavailable"/> on a platform where the SDK has no call that writes
        /// leaderboard entries. <see cref="KitErrorCode.SdkError"/> when the SDK failed, with its HRESULT.
        /// </returns>
        /// <remarks>
        /// <para>
        /// The operation succeeds when PlayFab has accepted the score. Read the leaderboard later to see it:
        /// PlayFab can take some time. It writes the player's row, with one score. So the leaderboard must have exactly
        /// one score column. A standalone leaderboard keeps the last score that a player submits, also a lower one.
        /// </para>
        /// <para>
        /// For a player who signed in with an Xbox user, it also writes the player's Xbox user ID into the metadata
        /// of the row, as decimal text. A read gives it back as <see cref="LeaderboardEntry.ClaimedXboxUserId"/>,
        /// so that a game can open the Xbox profile card of a row's player. The PlayFab adapter takes the ID from the
        /// sign-in, never from the game. Every client of the title can read the rows, and so the ID.
        /// The PlayFab adapter never logs the metadata.
        /// </para>
        /// <para>
        /// The PlayFab title must allow game clients to call UpdateLeaderboardEntries.
        /// Otherwise the operation ends with <see cref="KitErrorCode.ClientAccessDenied"/>.
        /// A missing leaderboard ends it with <see cref="KitErrorCode.NotFound"/>. Other failures of PlayFab
        /// end it with <see cref="KitErrorCode.SdkError"/>, the HRESULT of PlayFab and a retry hint.
        /// </para>
        /// <para>
        /// The SDK takes a score only as text. So each submit makes one string,
        /// the decimal text of the score. For a player who signed in with an Xbox user,
        /// the first command of each sign-in session makes one more string, the decimal text of the ID.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult SubmitScore(string leaderboardName, long score, out OperationHandle operation)
        {
            operation = default;
            KitResult allowed = CheckCommand(leaderboardName);
            if (allowed.Failed)
            {
                return allowed;
            }

            KitResult prepared = PreparePlayer(out LeaderboardPlayer player);
            if (prepared.Failed)
            {
                return prepared;
            }

            KitResult started = StartOperation(_submits.Count, out operation);
            if (started.Failed)
            {
                return started;
            }

            KitResult called = _calls.SubmitScore(in player, leaderboardName, score, out Task<PF.PFResult> task);
            return KeepTask(_submits, called, task, ref operation);
        }

        /// <summary>
        /// Reads the top rows of a leaderboard into a page that the game owns.
        /// </summary>
        /// <param name="leaderboardName">The name of the leaderboard,
        /// with the rules of <see cref="SubmitScore"/>.</param>
        /// <param name="page">The page that gets the rows. It must not be busy with another read.</param>
        /// <param name="count">
        /// The number of rows to read from the first position, from 1 to the capacity of the page.
        /// </param>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the read started. <see cref="KitErrorCode.InvalidArgument"/> for a null name or page, or for a
        /// count outside the range. <see cref="KitErrorCode.InvalidText"/> or <see cref="KitErrorCode.TextTooLong"/>
        /// for a name that is not valid. <see cref="KitErrorCode.InvalidState"/> when the page is busy with another
        /// read. The same code with a retry hint when no player is signed in. <see cref="KitErrorCode.PoolFull"/> when
        /// too many handles are not released, or too many earlier reads still run. <see cref="KitErrorCode.ShutDown"/>
        /// after the shutdown has begun. <see cref="KitErrorCode.SdkError"/> when the SDK failed, with its HRESULT.
        /// </returns>
        /// <remarks>
        /// <para>
        /// The page empties when the read starts. During the pump that ends the read with success,
        /// the page gets the rows. A leaderboard without rows gives success,
        /// an empty page, and a <see cref="LeaderboardPage.SkippedCount"/> of 0.
        /// A missing leaderboard ends the read with <see cref="KitErrorCode.NotFound"/>.
        /// Other failures of PlayFab end it with <see cref="KitErrorCode.SdkError"/>,
        /// the HRESULT of PlayFab and a retry hint. After a failure, a cancel or the deadline, the page stays empty.
        /// </para>
        /// <para>
        /// The read uses the player's entity, but it reads the rows of every player.
        /// It reads the current version of the leaderboard.
        /// </para>
        /// <para>
        /// For a count of 2 or more, use the SDK copy in Packages/microsoft.playfab.sdk.
        /// Read only a leaderboard with one column.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult ReadTop(string leaderboardName, LeaderboardPage page, int count, out OperationHandle operation)
        {
            operation = default;
            KitResult allowed = CheckRead(leaderboardName, page, count, 0);
            if (allowed.Failed)
            {
                return allowed;
            }

            KitResult prepared = PreparePlayer(out LeaderboardPlayer player);
            if (prepared.Failed)
            {
                return prepared;
            }

            KitResult started = StartOperation(_reads.Count, out operation);
            if (started.Failed)
            {
                return started;
            }

            KitResult called = LeaderboardCalls.ReadTop(
                player.Entity,
                leaderboardName,
                count,
                out Task<PF.PFResult<PF.PFLeaderboardsGetEntityLeaderboardResponse>> task);
            return KeepRead(called, task, page, ref operation);
        }

        /// <summary>
        /// Reads the rows around the signed-in player's row of a leaderboard into a page that the game owns.
        /// </summary>
        /// <param name="leaderboardName">The name of the leaderboard,
        /// with the rules of <see cref="SubmitScore"/>.</param>
        /// <param name="page">The page that gets the rows. It must not be busy with another read.</param>
        /// <param name="surroundingCount">
        /// The number of rows around the player's row, from 1 to <see cref="MaxSurroundingEntries"/>.
        /// The page needs room for these rows and the player's own row.
        /// </param>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// The same results as <see cref="ReadTop"/>.
        /// </returns>
        /// <remarks>
        /// <para>
        /// The answer can hold the player's row and at least one more row. So use the SDK commit
        /// that Packages/manifest.json pins, as for <see cref="ReadTop"/> with a count of 2 or more.
        /// </para>
        /// <para>
        /// PlayFab splits the rows above and below the player's row in half. Near the top or the bottom
        /// of the leaderboard, it gives more rows on one side, and it can give fewer rows in all.
        /// Find the player's own row with <see cref="LeaderboardPage.IndexOf"/> and <c>PlayerSignIn.EntityId</c>.
        /// When the player has no row on the leaderboard, the page can be empty.
        /// </para>
        /// <para>
        /// The page, the failures, a cancel and the deadline work as for <see cref="ReadTop"/>.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult ReadAroundPlayer(
            string leaderboardName,
            LeaderboardPage page,
            int surroundingCount,
            out OperationHandle operation)
        {
            operation = default;
            KitResult allowed = CheckRead(leaderboardName, page, surroundingCount, 1);
            if (allowed.Failed)
            {
                return allowed;
            }

            KitResult prepared = PreparePlayer(out LeaderboardPlayer player);
            if (prepared.Failed)
            {
                return prepared;
            }

            KitResult started = StartOperation(_reads.Count, out operation);
            if (started.Failed)
            {
                return started;
            }

            KitResult called = LeaderboardCalls.ReadAround(
                in player,
                leaderboardName,
                surroundingCount,
                out Task<PF.PFResult<PF.PFLeaderboardsGetEntityLeaderboardResponse>> task);
            return KeepRead(called, task, page, ref operation);
        }

        /// <inheritdoc/>
        /// <remarks>
        /// It ends the operations of an earlier sign-in session, ends the operations whose deadline passed,
        /// and takes the answers of the PlayFab calls that ended. A read fills its page here.
        /// </remarks>
        [HotPath]
        public void Pump(MonotonicTime now)
        {
            LeaderboardsState state = _state.Current;
            if (state == LeaderboardsState.ShutDown)
            {
                return;
            }

            PumpMarker.Begin();
            try
            {
                if (state == LeaderboardsState.Running)
                {
                    SyncSession();
                }

                _operations.ExpireDeadlines(now);
                _submits.DeliverEnded(_submitReceiver);
                _reads.DeliverEnded(_readReceiver);
                if (state == LeaderboardsState.ShuttingDown)
                {
                    FinishShutdownWhenIdle();
                }
            }
            finally
            {
                PumpMarker.End();
            }
        }

        /// <inheritdoc/>
        /// <remarks>
        /// The running operations end with <see cref="KitErrorCode.ShutDown"/>.
        /// Then the leaderboards wait until the PlayFab calls that they started have ended, and they drop the answers.
        /// </remarks>
        public void BeginShutdown()
        {
            if (_state.Current != LeaderboardsState.Running)
            {
                return;
            }

            CloseSession();
            FinishShutdownWhenIdle();
        }

        /// <inheritdoc/>
        /// <remarks>
        /// No answer of a PlayFab call reaches the game after this call.
        /// The answers hold no native handle, so the leaderboards drop them. They report
        /// <see cref="IsShutDown"/> only after every call has ended, so PlayFab services close after the calls.
        /// </remarks>
        public void ForceShutdown()
        {
            LeaderboardsState state = _state.Current;
            if (state == LeaderboardsState.ShutDown)
            {
                return;
            }

            if (state == LeaderboardsState.Running)
            {
                CloseSession();
            }

            _submits.Abandon();
            _reads.Abandon();
            _readTargets.Clear();

            // The queues have dropped the answers that ended,
            // so each call that they still hold had not ended at the last collection.
            if (HasCalls())
            {
                _log.Write(LogLevel.Warning, CallsStillRunMessage);
            }

            MoveTo(LeaderboardsState.ShutDown);
        }

        // A leaderboard name: 1 to MaxLeaderboardNameLength printable ASCII characters.
        [HotPath]
        private static KitResult CheckLeaderboardName(string leaderboardName)
        {
            if (leaderboardName is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (leaderboardName.Length == 0)
            {
                return KitResult.Failure(KitErrorCode.InvalidText);
            }

            if (leaderboardName.Length > MaxLeaderboardNameLength)
            {
                return KitResult.Failure(KitErrorCode.TextTooLong);
            }

            for (int index = 0; index < leaderboardName.Length; index++)
            {
                char character = leaderboardName[index];
                if (character < FirstNameCharacter || character > LastNameCharacter)
                {
                    return KitResult.Failure(KitErrorCode.InvalidText);
                }
            }

            return KitResult.Success;
        }

        [HotPath]
        private KitResult CheckCommand(string leaderboardName)
        {
            if (_state.Current != LeaderboardsState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            return CheckLeaderboardName(leaderboardName);
        }

        // count: the number of rows to ask for. ownRow:
        // 1 when the answer also holds the player's own row, which needs room in the page.
        [HotPath]
        private KitResult CheckRead(string leaderboardName, LeaderboardPage page, int count, int ownRow)
        {
            KitResult allowed = CheckCommand(leaderboardName);
            if (allowed.Failed)
            {
                return allowed;
            }

            if (page is null || count < 1 || count > page.Capacity - ownRow)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (page.IsReading)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            return KitResult.Success;
        }

        // Gives the signed-in player: the entity that the sign-in gives now,
        // and the key and the Xbox ID claim of that entity, made once in each session.
        [HotPath]
        private KitResult PreparePlayer(out LeaderboardPlayer player)
        {
            player = default;
            SyncSession();
            PF.PFEntity entity = _sessionEntity;
            if (entity is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true);
            }

            if (!_hasPlayerKey)
            {
                KitResult read = LeaderboardCalls.GetEntityKey(entity, out _playerKey);
                if (read.Failed)
                {
                    _log.Write(LogLevel.Warning, KeyUnreadableMessage, in read);
                    return read;
                }

                _xboxIdClaim = MakeXboxIdClaim();
                _hasPlayerKey = true;
            }

            player = new LeaderboardPlayer(entity, _playerKey, _xboxIdClaim);
            return KitResult.Success;
        }

        // The claim is the decimal text of the Xbox user ID of a player who signed in with an Xbox user.
        // The PlayFab adapter takes the ID from the sign-in, so a game cannot claim another player's ID through it.
        // A refresh needs the same Xbox user, so the ID stays the same in the session.
        [HotPath]
        private string MakeXboxIdClaim()
        {
            XboxUserId xboxUserId = _signIn.XboxUserId;
            if (_signIn.Method != SignInMethod.XboxUser || xboxUserId.IsEmpty)
            {
                return null;
            }

            return xboxUserId.CopyToString();
        }

        // A result that belongs to an earlier sign-in session never reaches the game. When the sign-in gives another
        // entity, or none, the running operations end with Canceled, and their answers are dropped when they come.
        // The entity of a refresh stays the same object, so a refresh keeps the session.
        [HotPath]
        private void SyncSession()
        {
            PF.PFEntity current = _signIn.Entity;
            if (ReferenceEquals(current, _sessionEntity))
            {
                return;
            }

            if (_operations.PendingCount > 0)
            {
                _ = _operations.EndAll(KitErrorCode.Canceled);
                _log.Write(LogLevel.Info, SessionEndedMessage);
            }

            _sessionEntity = current;
            _playerKey = default;
            _hasPlayerKey = false;
            _xboxIdClaim = null;
        }

        // Checks for room before the SDK call, because the SDK cannot cancel a call that started:
        // each call keeps its place in its queue until it ends.
        [HotPath]
        private KitResult StartOperation(int runningCalls, out OperationHandle operation)
        {
            operation = default;
            if (runningCalls >= _callCapacity)
            {
                return KitResult.Failure(KitErrorCode.PoolFull);
            }

            return _operations.Start(_clock.Now + _operationTimeout, out operation);
        }

        // Keeps the task of a PlayFab call until it ends, so the runtime waits for it at shutdown.
        // StartOperation checked the room before the call, so Add fails only for a bug.
        [HotPath]
        private KitResult KeepTask<TResult>(
            SdkTaskQueue<TResult> queue,
            KitResult called,
            Task<TResult> task,
            ref OperationHandle operation)
            where TResult : class
        {
            KitResult kept = called.Succeeded ? queue.Add(task, operation) : called;
            if (kept.Failed)
            {
                if (called.Succeeded)
                {
                    _log.Write(LogLevel.Error, TaskNotKeptMessage, in kept);
                }

                EndFailedCommand(ref operation, kept);
            }

            return kept;
        }

        // Keeps the task of a read, and gives the page to the read.
        // The page empties now, and only this read may fill it.
        [HotPath]
        private KitResult KeepRead(
            KitResult called,
            Task<PF.PFResult<PF.PFLeaderboardsGetEntityLeaderboardResponse>> task,
            LeaderboardPage page,
            ref OperationHandle operation)
        {
            KitResult kept = KeepTask(_reads, called, task, ref operation);
            if (kept.Failed)
            {
                return kept;
            }

            if (!_readTargets.TryAdd(operation, page))
            {
                _log.Write(LogLevel.Error, ReadTargetLostMessage);
            }

            page.BeginRead(operation);
            return KitResult.Success;
        }

        // A command that fails after its operation started gives the game no handle, so the operation ends here.
        [HotPath]
        private void EndFailedCommand(ref OperationHandle operation, KitResult failure)
        {
            _ = _operations.Complete(operation, failure);
            _ = operation.Release();
            operation = default;
        }

        // Each answer of a submit reaches this method once. An answer of an operation that ended before is dropped.
        [HotPath]
        private void OnSubmitEnded(OperationHandle operation, PF.PFResult result, KitResult failure)
        {
            KitResult outcome = failure.Failed ? failure : LeaderboardCalls.ReadSubmit(result);
            if (_operations.Complete(operation, outcome).Failed)
            {
                return;
            }

            if (outcome.Succeeded)
            {
                _log.Write(LogLevel.Info, SubmittedMessage);
            }
            else
            {
                _log.Write(LogLevel.Warning, SubmitFailedMessage, in outcome);
            }
        }

        // Each answer of a read reaches this method once. Only a read that still runs fills its page.
        // The answer of a read that ended before, by a cancel, the deadline,
        // the end of the session, the shutdown or the release of its handle, reaches no page.
        [HotPath]
        private void OnReadEnded(
            OperationHandle operation,
            PF.PFResult<PF.PFLeaderboardsGetEntityLeaderboardResponse> result,
            KitResult failure)
        {
            LeaderboardPage page = _readTargets.Take(operation);
            if (operation.Status != OperationStatus.Pending)
            {
                // A released operation that still runs ends here, so its place comes free.
                _ = _operations.Complete(operation, failure);
                return;
            }

            KitResult outcome = failure.Failed ? failure : FillPage(result, page, operation);
            _ = _operations.Complete(operation, outcome);
            if (outcome.Succeeded)
            {
                _log.Write(LogLevel.Info, ReadMessage, page.Count);
            }
            else
            {
                _log.Write(LogLevel.Warning, ReadFailedMessage, in outcome);
            }
        }

        [HotPath]
        private KitResult FillPage(
            PF.PFResult<PF.PFLeaderboardsGetEntityLeaderboardResponse> result,
            LeaderboardPage page,
            OperationHandle operation)
        {
            if (page is null || !page.IsReadBy(operation))
            {
                _log.Write(LogLevel.Error, ReadTargetLostMessage);
                return KitResult.Failure(KitErrorCode.InternalError);
            }

            KitResult read = LeaderboardCalls.ReadPage(result, page);
            if (read.Failed)
            {
                page.Clear();
            }

            return read;
        }

        // The first step of the shutdown: the running operations end with ShutDown, and the session ends.
        private void CloseSession()
        {
            _operations.Close();
            _sessionEntity = null;
            _playerKey = default;
            _hasPlayerKey = false;
            _xboxIdClaim = null;
            MoveTo(LeaderboardsState.ShuttingDown);
        }

        [HotPath]
        private bool HasCalls() => _submits.Count > 0 || _reads.Count > 0;

        // The shutdown ends when every PlayFab call of the leaderboards has ended, and the pump has taken each answer.
        [HotPath]
        private void FinishShutdownWhenIdle()
        {
            if (!HasCalls())
            {
                _readTargets.Clear();
                MoveTo(LeaderboardsState.ShutDown);
            }
        }

        [HotPath]
        private void MoveTo(LeaderboardsState next)
        {
            KitResult moved = _state.MoveTo(next);
            if (moved.Failed)
            {
                _log.Write(LogLevel.Error, StateChangeRefusedMessage, (long)next);
            }
        }

        // The SDK task queues of the leaderboards. Create makes them before the leaderboards.
        // When a later step of Create fails, the queues that it made stay with the runtime, empty.
        private readonly struct LeaderboardTasks
        {
            private LeaderboardTasks(
                int capacity,
                SdkTaskQueue<PF.PFResult> submits,
                SdkTaskQueue<PF.PFResult<PF.PFLeaderboardsGetEntityLeaderboardResponse>> reads)
            {
                Capacity = capacity;
                Submits = submits;
                Reads = reads;
            }

            internal int Capacity { get; }

            internal SdkTaskQueue<PF.PFResult> Submits { get; }

            internal SdkTaskQueue<PF.PFResult<PF.PFLeaderboardsGetEntityLeaderboardResponse>> Reads { get; }

            // capacity: the most calls of each kind that can run at once.
            internal static KitResult Create(SdkTaskCollector collector, int capacity, out LeaderboardTasks tasks)
            {
                tasks = default;
                KitResult made = collector.CreateQueue(capacity, out SdkTaskQueue<PF.PFResult> submits);
                if (made.Failed)
                {
                    return made;
                }

                made = collector.CreateQueue(
                    capacity,
                    out SdkTaskQueue<PF.PFResult<PF.PFLeaderboardsGetEntityLeaderboardResponse>> reads);
                if (made.Failed)
                {
                    return made;
                }

                tasks = new LeaderboardTasks(capacity, submits, reads);
                return KitResult.Success;
            }
        }

        // Gives the answer of each ended submit call to the leaderboards, during their pump step.
        private sealed class SubmitReceiver : ISdkTaskReceiver<PF.PFResult>
        {
            private readonly PlayerLeaderboards _owner;

            internal SubmitReceiver(PlayerLeaderboards owner)
            {
                _owner = owner;
            }

            [HotPath]
            public void OnSdkTaskEnded(OperationHandle operation, PF.PFResult result, KitResult failure) =>
                _owner.OnSubmitEnded(operation, result, failure);
        }

        // Gives the answer of each ended read call to the leaderboards, during their pump step.
        private sealed class ReadReceiver : ISdkTaskReceiver<PF.PFResult<PF.PFLeaderboardsGetEntityLeaderboardResponse>>
        {
            private readonly PlayerLeaderboards _owner;

            internal ReadReceiver(PlayerLeaderboards owner)
            {
                _owner = owner;
            }

            [HotPath]
            public void OnSdkTaskEnded(
                OperationHandle operation,
                PF.PFResult<PF.PFLeaderboardsGetEntityLeaderboardResponse> result,
                KitResult failure) =>
                _owner.OnReadEnded(operation, result, failure);
        }
    }
}
