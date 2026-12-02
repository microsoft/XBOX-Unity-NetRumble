using System;
using System.Threading.Tasks;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.PlayFab.SignIn;
using Unity.Profiling;
using PF = global::PlayFab;

namespace NetRumble.Adapters.PlayFab.CloudSaves
{
    /// <summary>
    /// Reads and writes the signed-in player's PlayFab user data:
    /// a text value under each key, which the player's game client can read and write.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It uses PlayFab's client calls of player data with the entity of the <see cref="PlayerSignIn"/>, as the cloud
    /// tier of MonoGame NetRumble's saves does: <see cref="Write"/> sets the value of one key (UpdateUserData),
    /// and <see cref="Read"/> gets the value of one key (GetUserData). A write changes only its own key.
    /// PlayFab keeps each key that the PlayFab adapter writes as private, so other players cannot read it.
    /// </para>
    /// <para>
    /// <b>The limits.</b> A key has 1 to <see cref="MaxKeyLength"/> printable ASCII characters,
    /// with no space at either end and no '!' as its first character: PlayFab removes the spaces at the ends of a key,
    /// and it refuses a key that starts with '!'. A value has at most <see cref="MaxValueLength"/> ASCII characters,
    /// without U+0000. The PlayFab adapter refuses another key or value before it calls PlayFab.
    /// To keep bytes, encode them first, for example as Base64: 750 bytes give 1,000 characters.
    /// </para>
    /// <para>
    /// Each write and each read is an operation with a deadline, and the game can cancel it. The PlayFab SDK cannot
    /// cancel its calls. So a cancel or a deadline ends the operation at once, with exactly one final result,
    /// while the PlayFab call goes on. When that call ends, the PlayFab adapter drops its answer. A write that ends
    /// this way may still reach PlayFab. A read copies the value into a <see cref="UserDataValue"/> that the game owns.
    /// </para>
    /// <para>
    /// The operations belong to the sign-in session. When the player signs out, or another sign-in gives a new entity,
    /// the running operations end with <see cref="KitErrorCode.Canceled"/>, and their answers never reach the game.
    /// The player data owns no native handle: it uses the entity of the sign-in, which the sign-in owns.
    /// </para>
    /// <para>
    /// The player's game client writes the data, so a player can change it.
    /// Do not keep in it what a player must not change, such as a reward. The PlayFab adapter never logs a key or a
    /// value. The runtime pumps the player data as an <see cref="IKitSubsystem"/>. Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class PlayerUserData : IKitSubsystem
    {
        /// <summary>
        /// The default time limit of a write and of a read, in seconds.
        /// </summary>
        public const int DefaultOperationTimeoutSeconds = 30;

        /// <summary>
        /// The longest key that the PlayFab adapter accepts.
        /// </summary>
        /// <remarks>
        /// This is the PlayFab adapter's own limit. The PlayFab API reference says only that keys are limited in size.
        /// </remarks>
        public const int MaxKeyLength = 64;

        /// <summary>
        /// The longest value that the PlayFab adapter accepts, in characters.
        /// </summary>
        /// <remarks>
        /// MonoGame NetRumble's cloud tier keeps each value within 1,000 characters, which it names PlayFab's
        /// limit of a user data value by default (src/NetRumble.Platform.PlayFab/PlayFabGameSaveService.cs,
        /// lines 17-21, at ff49202). The PlayFab API reference says only that values are limited in size,
        /// and a title's limits can differ. A longer value gets <see cref="KitErrorCode.TextTooLong"/> before any call.
        /// </remarks>
        public const int MaxValueLength = 1000;

        private const char FirstKeyCharacter = ' ';
        private const char LastKeyCharacter = '~';
        private const char ReservedKeyStart = '!';
        private const char LastValueCharacter = '\u007F';
        private const string NoFeatureMessage =
            "The PlayFab adapter player data needs KitFeatures.PlayerData. Turn it on in the settings.";
        private const string WrittenMessage = "PlayFab accepted a write of the player's user data.";
        private const string WriteFailedMessage = "The PlayFab adapter could not write the player's user data.";
        private const string ReadMessage = "The PlayFab adapter read the player's user data.";
        private const string ReadFailedMessage = "The PlayFab adapter could not read the player's user data.";
        private const string SessionEndedMessage =
            "The player signed out, or signed in again. "
                + "The PlayFab adapter ended the player data operations of the earlier session.";
        private const string TaskNotKeptMessage =
            "The PlayFab adapter could not keep the task of a player data call. This is a bug.";
        private const string ReadTargetLostMessage = "The PlayFab adapter lost the value of a player data read. This "
            + "is a bug.";
        private const string CallsStillRunMessage =
            "A PlayFab call of the player data still runs after the time limit of the shutdown. "
                + "The PlayFab adapter drops its answer, and closes PlayFab services only after the call ends.";
        private const string StateChangeRefusedMessage =
            "The PlayFab adapter refused a change of the player data's state. This is a bug. Refused state:";

        private static readonly ProfilerMarker PumpMarker =
            new ProfilerMarker(KitMarkerNames.Package + "PlayerData.Pump");

        private readonly KitLog _log;
        private readonly IMonotonicClock _clock;
        private readonly PlayerSignIn _signIn;
        private readonly TimeSpan _operationTimeout;
        private readonly int _callCapacity;
        private readonly OperationTable _operations;
        private readonly StateMachine<PlayerDataState> _state;
        private readonly SdkTaskQueue<PF.PFResult<PF.PFPlayerDataManagementUpdateUserDataResult>> _writes;
        private readonly SdkTaskQueue<PF.PFResult<PF.PFPlayerDataManagementClientGetUserDataResult>> _reads;
        private readonly UserDataCalls _calls;
        private readonly SdkTaskTargets<UserDataValue> _readTargets;
        private readonly WriteReceiver _writeReceiver;
        private readonly ReadReceiver _readReceiver;

        // The entity of the sign-in session that the running operations belong to.
        // The PlayFab adapter only compares it with the entity that the sign-in gives now.
        // Each call into the SDK uses the entity of the sign-in at that moment, never a kept one.
        private PF.PFEntity _sessionEntity;

        // Creation is the warm-up of the player data: it allocates its tables here.
        private PlayerUserData(
            KitRuntime runtime,
            PlayerSignIn signIn,
            TimeSpan operationTimeout,
            PlayerDataTasks tasks)
        {
            _log = runtime.Log;
            _clock = runtime.Clock;
            _signIn = signIn;
            _operationTimeout = operationTimeout;
            _callCapacity = tasks.Capacity;
            _operations = new OperationTable(tasks.Capacity);
            _state = new StateMachine<PlayerDataState>(
                PlayerDataState.Running,
                new StateTransition<PlayerDataState>(PlayerDataState.Running, PlayerDataState.ShuttingDown),
                new StateTransition<PlayerDataState>(PlayerDataState.ShuttingDown, PlayerDataState.ShutDown));
            _writes = tasks.Writes;
            _reads = tasks.Reads;
            _calls = new UserDataCalls();
            _readTargets = new SdkTaskTargets<UserDataValue>(tasks.Capacity);
            _writeReceiver = new WriteReceiver(this);
            _readReceiver = new ReadReceiver(this);
        }

        /// <summary>
        /// Gets the current state.
        /// </summary>
        public PlayerDataState State
        {
            [HotPath]
            get => _state.Current;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// It becomes true when every PlayFab call that the player data started has ended.
        /// This holds after a forced shutdown too.
        /// </remarks>
        public bool IsShutDown => _state.Current == PlayerDataState.ShutDown && !HasCalls();

        /// <summary>
        /// Creates the player data, and adds it to the runtime as a subsystem.
        /// </summary>
        /// <param name="runtime">The running runtime.</param>
        /// <param name="signIn">The sign-in of the same runtime.
        /// The player data uses the entity of its signed-in player.</param>
        /// <param name="operationTimeout">The time limit of each write and each read.
        /// It must be more than zero.</param>
        /// <param name="playerData">The player data, or null when the creation failed.</param>
        /// <returns>
        /// Success. <see cref="KitErrorCode.InvalidArgument"/> for a null runtime or sign-in,
        /// or for a time limit that is not more than zero. <see cref="KitErrorCode.ShutDown"/> after the shutdown
        /// of the runtime or of the sign-in has begun. <see cref="KitErrorCode.FeatureUnavailable"/> when
        /// <see cref="KitFeatures.PlayerData"/> is off in the settings asset. <see cref="KitErrorCode.PoolFull"/>
        /// when the runtime has no room for another subsystem or for more SDK task queues.
        /// </returns>
        /// <remarks>
        /// <para>
        /// Create it after the sign-in. The runtime shuts the subsystems down in reverse order,
        /// so the player data stops before the sign-in closes the player's entity.
        /// </para>
        /// <para>
        /// The player data has no settings type of its own. The operation capacity of the settings asset
        /// gives the size of its tables: that many live operations, and that many PlayFab calls of each kind,
        /// writes and reads. It allocates its tables here, so create it at start-up.
        /// </para>
        /// </remarks>
        public static KitResult Create(
            KitRuntime runtime,
            PlayerSignIn signIn,
            TimeSpan operationTimeout,
            out PlayerUserData playerData)
        {
            playerData = null;
            if (runtime is null || signIn is null || operationTimeout <= TimeSpan.Zero)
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

            KitConfiguration configuration = runtime.Configuration;
            if (!configuration.IsEnabled(KitFeatures.PlayerData))
            {
                runtime.Log.Write(LogLevel.Error, NoFeatureMessage);
                return KitResult.Failure(KitErrorCode.FeatureUnavailable);
            }

            KitResult queued =
                PlayerDataTasks.Create(runtime.SdkTasks, configuration.PoolSizes.Operations, out PlayerDataTasks tasks);
            if (queued.Failed)
            {
                return queued;
            }

            var created = new PlayerUserData(runtime, signIn, operationTimeout, tasks);
            KitResult added = runtime.AddSubsystem(created);
            if (added.Failed)
            {
                return added;
            }

            playerData = created;
            return KitResult.Success;
        }

        /// <summary>
        /// Writes the value of one key of the signed-in player's user data.
        /// </summary>
        /// <param name="key">The key, with the rules of <see cref="MaxKeyLength"/>.
        /// Use a constant, so that the call makes no string.</param>
        /// <param name="value">The value: at most <see cref="MaxValueLength"/>
        /// ASCII characters, without U+0000. It can be empty.</param>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the write started. <see cref="KitErrorCode.InvalidArgument"/> for a null key or value.
        /// <see cref="KitErrorCode.InvalidText"/> or <see cref="KitErrorCode.TextTooLong"/> for a key or a value
        /// that is not valid. <see cref="KitErrorCode.InvalidState"/> with a retry hint when no player is signed in.
        /// <see cref="KitErrorCode.PoolFull"/> when too many handles are not released,
        /// or too many earlier writes still run. <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// <see cref="KitErrorCode.SdkError"/> when the SDK failed, with its HRESULT.
        /// </returns>
        /// <remarks>
        /// <para>
        /// The operation succeeds when PlayFab has kept the value. The other keys of the player stay as they are.
        /// PlayFab keeps the key as private, so only the player and the title read it.
        /// </para>
        /// <para>
        /// The PlayFab title must allow game clients to call UpdateUserData.
        /// Otherwise the operation ends with <see cref="KitErrorCode.ClientAccessDenied"/>.
        /// When the title's limits refuse the data, the operation ends with <see cref="KitErrorCode.SdkError"/>,
        /// the HRESULT of PlayFab and no retry hint, for example <c>E_PF_DATA_LENGTH_EXCEEDED</c>. Other failures
        /// of PlayFab end it with <see cref="KitErrorCode.SdkError"/>, the HRESULT of PlayFab and a retry hint.
        /// </para>
        /// <para>
        /// The SDK takes the data of a write only as a <c>Dictionary</c>, so each write creates
        /// one map with the key and the value. The SDK copies the map before the call returns.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult Write(string key, string value, out OperationHandle operation)
        {
            operation = default;
            KitResult allowed = CheckWrite(key, value);
            if (allowed.Failed)
            {
                return allowed;
            }

            KitResult prepared = PreparePlayer(out PF.PFPlayerEntity entity);
            if (prepared.Failed)
            {
                return prepared;
            }

            KitResult started = StartOperation(_writes.Count, out operation);
            if (started.Failed)
            {
                return started;
            }

            KitResult called = _calls.Write(
                entity,
                key,
                value,
                out Task<PF.PFResult<PF.PFPlayerDataManagementUpdateUserDataResult>> task);
            return KeepTask(_writes, called, task, ref operation);
        }

        /// <summary>
        /// Reads the value of one key of the signed-in player's user data into a value that the game owns.
        /// </summary>
        /// <param name="key">The key, with the rules of <see cref="Write"/>.</param>
        /// <param name="value">The value that gets the text of the key. It must not be busy with another read.</param>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the read started. <see cref="KitErrorCode.InvalidArgument"/> for a null key or value.
        /// <see cref="KitErrorCode.InvalidText"/> or <see cref="KitErrorCode.TextTooLong"/> for a key that
        /// is not valid. <see cref="KitErrorCode.InvalidState"/> when the value is busy with another read.
        /// The same code with a retry hint when no player is signed in. <see cref="KitErrorCode.PoolFull"/> when too
        /// many handles are not released, or too many earlier reads still run. <see cref="KitErrorCode.ShutDown"/>
        /// after the shutdown has begun. <see cref="KitErrorCode.SdkError"/> when the SDK failed, with its HRESULT.
        /// </returns>
        /// <remarks>
        /// The value empties when the read starts. During the pump that ends the read with success,
        /// the value gets the text of the key. A key that the player never wrote gives success,
        /// an empty value, and <see cref="UserDataValue.Exists"/> false. A text that is longer than
        /// <see cref="MaxValueLength"/> ends the read with <see cref="KitErrorCode.BufferTooSmall"/>:
        /// something other than the PlayFab adapter wrote it. Failures of PlayFab end the read as for
        /// <see cref="Write"/>. After a failure, a cancel or the deadline, the value stays empty.
        /// </remarks>
        [HotPath]
        public KitResult Read(string key, UserDataValue value, out OperationHandle operation)
        {
            operation = default;
            KitResult allowed = CheckRead(key, value);
            if (allowed.Failed)
            {
                return allowed;
            }

            KitResult prepared = PreparePlayer(out PF.PFPlayerEntity entity);
            if (prepared.Failed)
            {
                return prepared;
            }

            KitResult started = StartOperation(_reads.Count, out operation);
            if (started.Failed)
            {
                return started;
            }

            KitResult called =
                _calls.Read(entity, key, out Task<PF.PFResult<PF.PFPlayerDataManagementClientGetUserDataResult>> task);
            return KeepRead(called, task, key, value, ref operation);
        }

        /// <inheritdoc/>
        /// <remarks>
        /// It ends the operations of an earlier sign-in session, ends the operations whose deadline passed,
        /// and takes the answers of the PlayFab calls that ended. A read fills its value here.
        /// </remarks>
        [HotPath]
        public void Pump(MonotonicTime now)
        {
            PlayerDataState state = _state.Current;
            if (state == PlayerDataState.ShutDown)
            {
                return;
            }

            PumpMarker.Begin();
            try
            {
                if (state == PlayerDataState.Running)
                {
                    SyncSession();
                }

                _operations.ExpireDeadlines(now);
                _writes.DeliverEnded(_writeReceiver);
                _reads.DeliverEnded(_readReceiver);
                if (state == PlayerDataState.ShuttingDown)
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
        /// Then the player data waits until the PlayFab calls that it started have ended, and it drops the answers.
        /// </remarks>
        public void BeginShutdown()
        {
            if (_state.Current != PlayerDataState.Running)
            {
                return;
            }

            CloseSession();
            FinishShutdownWhenIdle();
        }

        /// <inheritdoc/>
        /// <remarks>
        /// No answer of a PlayFab call reaches the game after this call.
        /// The answers hold no native handle, so the player data drops them. It reports
        /// <see cref="IsShutDown"/> only after every call has ended, so PlayFab services close after the calls.
        /// </remarks>
        public void ForceShutdown()
        {
            PlayerDataState state = _state.Current;
            if (state == PlayerDataState.ShutDown)
            {
                return;
            }

            if (state == PlayerDataState.Running)
            {
                CloseSession();
            }

            _writes.Abandon();
            _reads.Abandon();
            _readTargets.Clear();

            // The queues have dropped the answers that ended,
            // so each call that they still hold had not ended at the last collection.
            if (HasCalls())
            {
                _log.Write(LogLevel.Warning, CallsStillRunMessage);
            }

            MoveTo(PlayerDataState.ShutDown);
        }

        // A key: 1 to MaxKeyLength printable ASCII characters,
        // no space at either end, and no '!' as its first character.
        [HotPath]
        private static KitResult CheckKey(string key)
        {
            if (key is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (key.Length == 0)
            {
                return KitResult.Failure(KitErrorCode.InvalidText);
            }

            if (key.Length > MaxKeyLength)
            {
                return KitResult.Failure(KitErrorCode.TextTooLong);
            }

            if (key[0] == ReservedKeyStart || key[0] == FirstKeyCharacter || key[key.Length - 1] == FirstKeyCharacter)
            {
                return KitResult.Failure(KitErrorCode.InvalidText);
            }

            for (int index = 0; index < key.Length; index++)
            {
                char character = key[index];
                if (character < FirstKeyCharacter || character > LastKeyCharacter)
                {
                    return KitResult.Failure(KitErrorCode.InvalidText);
                }
            }

            return KitResult.Success;
        }

        // A value: at most MaxValueLength characters from U+0001 to U+007F.
        [HotPath]
        private static KitResult CheckValue(string value)
        {
            if (value is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (value.Length > MaxValueLength)
            {
                return KitResult.Failure(KitErrorCode.TextTooLong);
            }

            for (int index = 0; index < value.Length; index++)
            {
                char character = value[index];
                if (character == '\0' || character > LastValueCharacter)
                {
                    return KitResult.Failure(KitErrorCode.InvalidText);
                }
            }

            return KitResult.Success;
        }

        [HotPath]
        private KitResult CheckWrite(string key, string value)
        {
            if (_state.Current != PlayerDataState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            KitResult checkedKey = CheckKey(key);
            return checkedKey.Failed ? checkedKey : CheckValue(value);
        }

        [HotPath]
        private KitResult CheckRead(string key, UserDataValue value)
        {
            if (_state.Current != PlayerDataState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            KitResult checkedKey = CheckKey(key);
            if (checkedKey.Failed)
            {
                return checkedKey;
            }

            if (value is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            return value.IsReading ? KitResult.Failure(KitErrorCode.InvalidState) : KitResult.Success;
        }

        // Gives the entity that the sign-in gives now: the player's entity, which the client calls of player data need.
        [HotPath]
        private KitResult PreparePlayer(out PF.PFPlayerEntity entity)
        {
            SyncSession();
            entity = _sessionEntity as PF.PFPlayerEntity;
            return entity is null
                ? KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true)
                : KitResult.Success;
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

        // Keeps the task of a read, and gives the value to the read.
        // The value empties now, and only this read may fill it.
        [HotPath]
        private KitResult KeepRead(
            KitResult called,
            Task<PF.PFResult<PF.PFPlayerDataManagementClientGetUserDataResult>> task,
            string key,
            UserDataValue value,
            ref OperationHandle operation)
        {
            KitResult kept = KeepTask(_reads, called, task, ref operation);
            if (kept.Failed)
            {
                return kept;
            }

            if (!_readTargets.TryAdd(operation, value))
            {
                _log.Write(LogLevel.Error, ReadTargetLostMessage);
            }

            value.BeginRead(operation, key);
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

        // Each answer of a write reaches this method once. An answer of an operation that ended before is dropped.
        [HotPath]
        private void OnWriteEnded(
            OperationHandle operation,
            PF.PFResult<PF.PFPlayerDataManagementUpdateUserDataResult> result,
            KitResult failure)
        {
            KitResult outcome = failure.Failed ? failure : UserDataCalls.ReadWrite(result);
            if (_operations.Complete(operation, outcome).Failed)
            {
                return;
            }

            if (outcome.Succeeded)
            {
                _log.Write(LogLevel.Info, WrittenMessage);
            }
            else
            {
                _log.Write(LogLevel.Warning, WriteFailedMessage, in outcome);
            }
        }

        // Each answer of a read reaches this method once. Only a read that still runs fills its value.
        // The answer of a read that ended before, by a cancel, the deadline,
        // the end of the session, the shutdown or the release of its handle, reaches no value.
        [HotPath]
        private void OnReadEnded(
            OperationHandle operation,
            PF.PFResult<PF.PFPlayerDataManagementClientGetUserDataResult> result,
            KitResult failure)
        {
            UserDataValue value = _readTargets.Take(operation);
            if (operation.Status != OperationStatus.Pending)
            {
                // A released operation that still runs ends here, so its place comes free.
                _ = _operations.Complete(operation, failure);
                return;
            }

            KitResult outcome = failure.Failed ? failure : FillValue(result, value, operation);
            _ = _operations.Complete(operation, outcome);
            if (outcome.Succeeded)
            {
                _log.Write(LogLevel.Info, ReadMessage);
            }
            else
            {
                _log.Write(LogLevel.Warning, ReadFailedMessage, in outcome);
            }
        }

        [HotPath]
        private KitResult FillValue(
            PF.PFResult<PF.PFPlayerDataManagementClientGetUserDataResult> result,
            UserDataValue value,
            OperationHandle operation)
        {
            if (value is null || !value.IsReadBy(operation))
            {
                _log.Write(LogLevel.Error, ReadTargetLostMessage);
                return KitResult.Failure(KitErrorCode.InternalError);
            }

            KitResult read = UserDataCalls.ReadValue(result, value);
            if (read.Failed)
            {
                value.Clear();
            }

            return read;
        }

        // The first step of the shutdown: the running operations end with ShutDown, and the session ends.
        private void CloseSession()
        {
            _operations.Close();
            _sessionEntity = null;
            MoveTo(PlayerDataState.ShuttingDown);
        }

        [HotPath]
        private bool HasCalls() => _writes.Count > 0 || _reads.Count > 0;

        // The shutdown ends when every PlayFab call of the player data has ended, and the pump has taken each answer.
        [HotPath]
        private void FinishShutdownWhenIdle()
        {
            if (!HasCalls())
            {
                _readTargets.Clear();
                MoveTo(PlayerDataState.ShutDown);
            }
        }

        [HotPath]
        private void MoveTo(PlayerDataState next)
        {
            KitResult moved = _state.MoveTo(next);
            if (moved.Failed)
            {
                _log.Write(LogLevel.Error, StateChangeRefusedMessage, (long)next);
            }
        }

        // The SDK task queues of the player data. Create makes them before the player data.
        // When a later step of Create fails, the queues that it made stay with the runtime, empty.
        private readonly struct PlayerDataTasks
        {
            private PlayerDataTasks(
                int capacity,
                SdkTaskQueue<PF.PFResult<PF.PFPlayerDataManagementUpdateUserDataResult>> writes,
                SdkTaskQueue<PF.PFResult<PF.PFPlayerDataManagementClientGetUserDataResult>> reads)
            {
                Capacity = capacity;
                Writes = writes;
                Reads = reads;
            }

            internal int Capacity { get; }

            internal SdkTaskQueue<PF.PFResult<PF.PFPlayerDataManagementUpdateUserDataResult>> Writes { get; }

            internal SdkTaskQueue<PF.PFResult<PF.PFPlayerDataManagementClientGetUserDataResult>> Reads { get; }

            // capacity: the most calls of each kind that can run at once.
            internal static KitResult Create(SdkTaskCollector collector, int capacity, out PlayerDataTasks tasks)
            {
                tasks = default;
                KitResult made = collector.CreateQueue(
                    capacity,
                    out SdkTaskQueue<PF.PFResult<PF.PFPlayerDataManagementUpdateUserDataResult>> writes);
                if (made.Failed)
                {
                    return made;
                }

                made = collector.CreateQueue(
                    capacity,
                    out SdkTaskQueue<PF.PFResult<PF.PFPlayerDataManagementClientGetUserDataResult>> reads);
                if (made.Failed)
                {
                    return made;
                }

                tasks = new PlayerDataTasks(capacity, writes, reads);
                return KitResult.Success;
            }
        }

        // Gives the answer of each ended write call to the player data, during its pump step.
        private sealed class WriteReceiver
            : ISdkTaskReceiver<PF.PFResult<PF.PFPlayerDataManagementUpdateUserDataResult>>
        {
            private readonly PlayerUserData _owner;

            internal WriteReceiver(PlayerUserData owner)
            {
                _owner = owner;
            }

            [HotPath]
            public void OnSdkTaskEnded(
                OperationHandle operation,
                PF.PFResult<PF.PFPlayerDataManagementUpdateUserDataResult> result,
                KitResult failure) =>
                _owner.OnWriteEnded(operation, result, failure);
        }

        // Gives the answer of each ended read call to the player data, during its pump step.
        private sealed class ReadReceiver
            : ISdkTaskReceiver<PF.PFResult<PF.PFPlayerDataManagementClientGetUserDataResult>>
        {
            private readonly PlayerUserData _owner;

            internal ReadReceiver(PlayerUserData owner)
            {
                _owner = owner;
            }

            [HotPath]
            public void OnSdkTaskEnded(
                OperationHandle operation,
                PF.PFResult<PF.PFPlayerDataManagementClientGetUserDataResult> result,
                KitResult failure) =>
                _owner.OnReadEnded(operation, result, failure);
        }
    }
}
