#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Threading;
using NetRumble.Adapters.PlayFab.Runtime;
using Unity.Profiling;
using Gdk = global::Unity.XGamingRuntime;
using XUserHandle = Unity.XGamingRuntime.XUserHandle;

namespace NetRumble.Adapters.PlayFab.SignIn
{
    /// <summary>
    /// DEVELOPMENT ONLY. A simple Xbox identity for development runs.
    /// It adds the default Xbox user, the user who started the game, without a window.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It exists only in the Editor and in development builds. A game uses its own identity,
    /// with its own screens for Xbox users. This identity calls <c>SDK.XUserAddAsync</c> of Unity's GDK package with
    /// the option <c>AddDefaultUserSilently</c>. That is the only add of the GDK's simplified user model, the model of
    /// a game configuration with <c>AdvancedUserModel</c> off: the GDK refuses <c>AddDefaultUserAllowingUI</c> there
    /// with <c>E_INVALIDARG</c>. So sign in to the Xbox app before the game starts. When no default user is signed in,
    /// the add fails, or the system ends the game and starts the PC Bootstrapper to sign a user in. The identity
    /// keeps one user. It closes the handle of that user when the game removes the user, and at shutdown. It also
    /// reads the user's classic gamertag once, so a development run can give it to
    /// <see cref="PlayerSignIn.SetDisplayName"/>.
    /// </para>
    /// <para>
    /// When the game created the default task queue of Unity's GDK package, the GDK call completes when the
    /// game dispatches that queue. So dispatch that queue each frame, and give <c>KitRuntime.Create</c> your
    /// GDK completion dispatcher. When the game created no queue, the call uses the process task queue,
    /// which calls back on the thread pool by default. The GDK package gives no way to cancel this call.
    /// So a cancel or the deadline ends the operation at once, and the identity closes the user that the
    /// call gives later. The identity reports <see cref="IsShutDown"/> only when the GDK has called it back.
    /// </para>
    /// <para>
    /// The runtime pumps the identity as an <see cref="IKitSubsystem"/>.
    /// Create it before the <see cref="PlayerSignIn"/> and the Party owner,
    /// so that it shuts down after them. Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class DevelopmentXboxIdentity : IXboxIdentity, IKitSubsystem
    {
        private const string UserAddedMessage =
            "DEVELOPMENT ONLY. The development identity added the default Xbox user.";
        private const string AddFailedMessage =
            "DEVELOPMENT ONLY. The development identity could not add the default Xbox user.";
        private const string GamertagUnreadableMessage =
            "DEVELOPMENT ONLY. The development identity added the Xbox user, but it could not read the user's "
                + "gamertag. The identity has no gamertag.";
        private const string AddEndedEarlyMessage =
            "DEVELOPMENT ONLY. Adding the default Xbox user ended before the GDK answered: "
                + "the game canceled it, or its time limit passed. The identity closes the user when the answer comes.";
        private const string CallbackPendingMessage =
            "DEVELOPMENT ONLY. The GDK has not called the development identity back yet. "
                + "The identity reports that it is shut down when the GDK has.";
        private const string StateChangeRefusedMessage =
            "The PlayFab adapter refused a change of the development identity's state. This is a bug. Refused state:";

        // E_UNEXPECTED: the GDK reported success without a user.
        private const int MissingUser = unchecked((int)0x8000FFFF);

        // One operation runs at a time, and the game releases each handle.
        private const int OperationCapacity = 4;

        private static readonly ProfilerMarker PumpMarker =
            new ProfilerMarker(KitMarkerNames.Package + "SignIn.DevelopmentIdentity.Pump");

        private readonly object _sync = new object();
        private readonly KitLog _log;
        private readonly IMonotonicClock _clock;
        private readonly TimeSpan _operationTimeout;
        private readonly OperationTable _operations;
        private readonly StateMachine<DevelopmentXboxIdentityState> _state;

        // The completion delegate exists once, so a call allocates none in the PlayFab adapter's code.
        private readonly Gdk.XUserAddCompleted _userAdded;

        // The GDK calls that can still call back. Changed with Interlocked only.
        private int _callsInFlight;

        // The answer of the GDK call, until the pump takes it,
        // and whether later answers close their users at once. Guarded by _sync.
        private bool _hasReply;
        private int _replyHResult;
        private XUserHandle _replyUser;
        private bool _dropReplies;

        // Used on the main thread only.
        private OperationHandle _addOperation;
        private MonotonicTime _addDeadline;
        private XUserHandle _user;

        // The classic gamertag of the user, read once when the add succeeds, so each read of Gamertag makes no garbage.
        private string _gamertag;

        private DevelopmentXboxIdentity(KitLog log, IMonotonicClock clock, TimeSpan operationTimeout)
        {
            _log = log;
            _clock = clock;
            _operationTimeout = operationTimeout;
            _operations = new OperationTable(OperationCapacity);
            _state = new StateMachine<DevelopmentXboxIdentityState>(
                DevelopmentXboxIdentityState.NoUser,
                new StateTransition<DevelopmentXboxIdentityState>(
                    DevelopmentXboxIdentityState.NoUser,
                    DevelopmentXboxIdentityState.AddingUser),
                new StateTransition<DevelopmentXboxIdentityState>(
                    DevelopmentXboxIdentityState.AddingUser,
                    DevelopmentXboxIdentityState.UserAdded),
                new StateTransition<DevelopmentXboxIdentityState>(
                    DevelopmentXboxIdentityState.AddingUser,
                    DevelopmentXboxIdentityState.NoUser),
                new StateTransition<DevelopmentXboxIdentityState>(
                    DevelopmentXboxIdentityState.UserAdded,
                    DevelopmentXboxIdentityState.NoUser),
                new StateTransition<DevelopmentXboxIdentityState>(
                    DevelopmentXboxIdentityState.NoUser,
                    DevelopmentXboxIdentityState.ShuttingDown),
                new StateTransition<DevelopmentXboxIdentityState>(
                    DevelopmentXboxIdentityState.AddingUser,
                    DevelopmentXboxIdentityState.ShuttingDown),
                new StateTransition<DevelopmentXboxIdentityState>(
                    DevelopmentXboxIdentityState.UserAdded,
                    DevelopmentXboxIdentityState.ShuttingDown),
                new StateTransition<DevelopmentXboxIdentityState>(
                    DevelopmentXboxIdentityState.ShuttingDown,
                    DevelopmentXboxIdentityState.ShutDown));
            _userAdded = OnUserAdded;
        }

        /// <summary>
        /// Gets the current state.
        /// </summary>
        public DevelopmentXboxIdentityState State
        {
            [HotPath]
            get => _state.Current;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// It is null until <see cref="AddDefaultUser"/> has succeeded, and after
        /// <see cref="RemoveUser"/> or the shutdown. The identity owns the handle, so do not close it.
        /// </remarks>
        public XUserHandle XboxUser
        {
            [HotPath]
            get => _state.Current == DevelopmentXboxIdentityState.UserAdded ? _user : null;
        }

        /// <summary>
        /// DEVELOPMENT ONLY. Gets the classic gamertag of the user,
        /// or null when the identity has no user or could not read the gamertag.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The identity reads it once, when <see cref="AddDefaultUser"/> succeeds, with <c>SDK.XUserGetGamertag</c>
        /// of Unity's GDK package. A classic gamertag holds only ASCII letters, digits, commas and spaces, at most 15
        /// of them. After an Xbox sign-in with this identity, give it to <see cref="PlayerSignIn.SetDisplayName"/>.
        /// </para>
        /// <para>
        /// The gamertag names the player, so do not log it.
        /// A change of the gamertag while the identity keeps the user does not reach it.
        /// </para>
        /// </remarks>
        public string Gamertag
        {
            [HotPath]
            get => _state.Current == DevelopmentXboxIdentityState.UserAdded ? _gamertag : null;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// It becomes true when the identity has closed its user and
        /// the GDK has called it back for each call that it started.
        /// </remarks>
        public bool IsShutDown
            => _state.Current == DevelopmentXboxIdentityState.ShutDown && Volatile.Read(ref _callsInFlight) == 0;

        /// <summary>
        /// DEVELOPMENT ONLY. Creates the development identity, and adds it to the runtime as a subsystem.
        /// </summary>
        /// <param name="runtime">The running runtime.</param>
        /// <param name="operationTimeout">
        /// The time limit of <see cref="AddDefaultUser"/>. It must be more than zero.
        /// Leave enough time for the system to sign in the default user.
        /// </param>
        /// <param name="identity">The identity, or null when the creation failed.</param>
        /// <returns>
        /// Success, <see cref="KitErrorCode.InvalidArgument"/> for a null runtime or a time limit that is not
        /// more than zero, <see cref="KitErrorCode.ShutDown"/> after the shutdown of the runtime has begun,
        /// or <see cref="KitErrorCode.PoolFull"/> when the runtime has no room for another subsystem.
        /// </returns>
        /// <remarks>
        /// Create it before the <see cref="PlayerSignIn"/>. It allocates its pool here, so create it at start-up.
        /// </remarks>
        public static KitResult Create(
            KitRuntime runtime,
            TimeSpan operationTimeout,
            out DevelopmentXboxIdentity identity)
        {
            identity = null;
            if (runtime is null || operationTimeout <= TimeSpan.Zero)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (runtime.State != KitRuntimeState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            var created = new DevelopmentXboxIdentity(runtime.Log, runtime.Clock, operationTimeout);
            KitResult added = runtime.AddSubsystem(created);
            if (added.Failed)
            {
                return added;
            }

            identity = created;
            return KitResult.Success;
        }

        /// <summary>
        /// DEVELOPMENT ONLY. Adds the default Xbox user, the user who started the game, without a window.
        /// </summary>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the add started. <see cref="KitErrorCode.InvalidState"/> when the identity has a user
        /// or adds one. The same code with a retry hint when the GDK has not answered an earlier call yet.
        /// <see cref="KitErrorCode.PoolFull"/> when too many handles are not released.
        /// <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun. <see cref="KitErrorCode.SdkError"/>
        /// when the call of Unity's GDK package threw, with the HRESULT of the exception.
        /// </returns>
        /// <remarks>
        /// The operation succeeds when the GDK gives the user. Then <see cref="XboxUser"/> gives it.
        /// A failure of the GDK ends the operation with <see cref="KitErrorCode.SdkError"/> and the HRESULT of the GDK,
        /// for example <c>E_GAMEUSER_NO_DEFAULT_USER</c> when no default user is signed in.
        /// </remarks>
        [HotPath]
        public KitResult AddDefaultUser(out OperationHandle operation)
        {
            operation = default;
            DevelopmentXboxIdentityState state = _state.Current;
            if (state == DevelopmentXboxIdentityState.ShuttingDown || state == DevelopmentXboxIdentityState.ShutDown)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (state != DevelopmentXboxIdentityState.NoUser)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            // One GDK call at a time, because the answers carry no call number. A count of 0 shows that each earlier
            // answer is stored, so TakeReply closes the user of an answer that came after its call had ended.
            if (Volatile.Read(ref _callsInFlight) != 0)
            {
                return KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true);
            }

            TakeReply();
            MonotonicTime deadline = _clock.Now + _operationTimeout;
            KitResult started = _operations.Start(deadline, out operation);
            if (started.Failed)
            {
                return started;
            }

            _addOperation = operation;
            _addDeadline = deadline;
            MoveTo(DevelopmentXboxIdentityState.AddingUser);

            // The count goes up before the call, because the GDK can call back before the call returns.
            Interlocked.Increment(ref _callsInFlight);
            KitResult called = SignInCalls.StartAddDefaultUser(_userAdded);
            if (called.Failed)
            {
                // The call threw before the GDK took it, so no answer comes.
                Interlocked.Decrement(ref _callsInFlight);
                _ = _operations.Complete(operation, called);
                _ = operation.Release();
                operation = default;
                _addOperation = default;
                MoveTo(DevelopmentXboxIdentityState.NoUser);
                return called;
            }

            return KitResult.Success;
        }

        /// <summary>
        /// DEVELOPMENT ONLY. Removes the user, and closes its handle.
        /// An add that runs ends with <see cref="KitErrorCode.Canceled"/>.
        /// </summary>
        /// <returns>
        /// Success, <see cref="KitErrorCode.InvalidState"/> when the identity has no user and adds none,
        /// or <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// </returns>
        /// <remarks>
        /// Sign the player out of PlayFab first, with <see cref="PlayerSignIn.SignOut"/>,
        /// and remove the user only when <see cref="PlayerSignIn.IsXboxUserInUse"/> is false.
        /// The identity does not check this, so a development run can show what happens without it.
        /// </remarks>
        [HotPath]
        public KitResult RemoveUser()
        {
            DevelopmentXboxIdentityState state = _state.Current;
            if (state == DevelopmentXboxIdentityState.ShuttingDown || state == DevelopmentXboxIdentityState.ShutDown)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (state == DevelopmentXboxIdentityState.AddingUser)
            {
                _ = _operations.Complete(_addOperation, KitResult.Failure(KitErrorCode.Canceled));
                _addOperation = default;
            }
            else if (state == DevelopmentXboxIdentityState.UserAdded)
            {
                CloseUser();
            }
            else
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            MoveTo(DevelopmentXboxIdentityState.NoUser);
            return KitResult.Success;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// It takes the answer of the GDK, and it ends the add when the game canceled it or its deadline passed.
        /// </remarks>
        [HotPath]
        public void Pump(MonotonicTime now)
        {
            if (_state.Current == DevelopmentXboxIdentityState.ShutDown)
            {
                return;
            }

            PumpMarker.Begin();
            try
            {
                _operations.ExpireDeadlines(now);
                TakeReply();
                CheckAddEnded(now);
                if (_state.Current == DevelopmentXboxIdentityState.ShuttingDown)
                {
                    FinishShutdownWhenAnswered();
                }
            }
            finally
            {
                PumpMarker.End();
            }
        }

        /// <inheritdoc/>
        /// <remarks>
        /// An add that runs ends with <see cref="KitErrorCode.ShutDown"/>, and the identity closes its user.
        /// Then it waits until the GDK has called it back for its call.
        /// </remarks>
        public void BeginShutdown()
        {
            DevelopmentXboxIdentityState state = _state.Current;
            if (state == DevelopmentXboxIdentityState.ShuttingDown || state == DevelopmentXboxIdentityState.ShutDown)
            {
                return;
            }

            CloseForShutdown(state);
            FinishShutdownWhenAnswered();
        }

        /// <inheritdoc/>
        /// <remarks>
        /// A later answer of the GDK closes its user in the callback.
        /// <see cref="IsShutDown"/> stays false until the GDK has called back.
        /// </remarks>
        public void ForceShutdown()
        {
            DevelopmentXboxIdentityState state = _state.Current;
            if (state == DevelopmentXboxIdentityState.ShutDown)
            {
                return;
            }

            if (state != DevelopmentXboxIdentityState.ShuttingDown)
            {
                CloseForShutdown(state);
            }

            lock (_sync)
            {
                _dropReplies = true;
            }

            TakeReply();
            if (Volatile.Read(ref _callsInFlight) != 0)
            {
                _log.Write(LogLevel.Warning, CallbackPendingMessage);
            }

            MoveTo(DevelopmentXboxIdentityState.ShutDown);
        }

        // The GDK calls it once for each call, on the thread that dispatches its queue.
        // The count goes down as its last step.
        [HotPath]
        private void OnUserAdded(int hresult, XUserHandle user)
        {
            bool closeNow = false;
            lock (_sync)
            {
                if (_dropReplies)
                {
                    closeNow = true;
                }
                else
                {
                    _replyHResult = hresult;
                    _replyUser = user;
                    _hasReply = true;
                }
            }

            if (closeNow && user is not null)
            {
                SignInCalls.CloseUser(user);
            }

            Interlocked.Decrement(ref _callsInFlight);
        }

        // Takes the stored answer. Only the add that runs may keep its user. Every other answer's user is closed here.
        [HotPath]
        private void TakeReply()
        {
            int hresult;
            XUserHandle user;
            lock (_sync)
            {
                if (!_hasReply)
                {
                    return;
                }

                hresult = _replyHResult;
                user = _replyUser;
                _hasReply = false;
                _replyUser = null;
            }

            KitResult outcome = KitResult.Success;
            if (hresult < 0 || user is null)
            {
                outcome =
                    KitResult.Failure(KitErrorCode.SdkError, hresult < 0 ? hresult : MissingUser, retryMayHelp: true);
            }

            bool running = _state.Current == DevelopmentXboxIdentityState.AddingUser;
            KitResult completed = running
                ? _operations.Complete(_addOperation, outcome)
                : KitResult.Failure(KitErrorCode.OperationEnded);
            if (running && completed.Succeeded && outcome.Succeeded)
            {
                _addOperation = default;
                _user = user;
                _gamertag = ReadGamertag(user);
                MoveTo(DevelopmentXboxIdentityState.UserAdded);
                _log.Write(LogLevel.Info, UserAddedMessage);
                return;
            }

            if (user is not null)
            {
                SignInCalls.CloseUser(user);
            }

            if (!running)
            {
                return;
            }

            _addOperation = default;
            if (completed.Succeeded)
            {
                _log.Write(LogLevel.Warning, AddFailedMessage, in outcome);
            }
            else
            {
                _log.Write(LogLevel.Info, AddEndedEarlyMessage);
            }

            MoveTo(DevelopmentXboxIdentityState.NoUser);
        }

        // The game canceled the add, or its deadline passed. The GDK call goes on, and TakeReply closes its user.
        // A released handle reads Invalid, so the table tells whether the add runs:
        // a cancel and a release in the same frame end it in the next pump,
        // and a release without a cancel leaves it running until the GDK answers or the deadline passes.
        [HotPath]
        private void CheckAddEnded(MonotonicTime now)
        {
            if (_state.Current != DevelopmentXboxIdentityState.AddingUser)
            {
                return;
            }

            if (now < _addDeadline && _operations.IsRunning(_addOperation))
            {
                return;
            }

            _addOperation = default;
            _log.Write(LogLevel.Info, AddEndedEarlyMessage);
            MoveTo(DevelopmentXboxIdentityState.NoUser);
        }

        [HotPath]
        private void CloseUser()
        {
            XUserHandle user = _user;
            _user = null;
            _gamertag = null;
            if (user is not null)
            {
                SignInCalls.CloseUser(user);
            }
        }

        // The gamertag of a user that the add just gave, or null. The add still succeeds without it:
        // the user can sign in, and only the display name has to wait for a gamertag.
        [HotPath]
        private string ReadGamertag(XUserHandle user)
        {
            KitResult read = SignInCalls.GetGamertag(user, out string gamertag);
            if (read.Failed)
            {
                _log.Write(LogLevel.Warning, GamertagUnreadableMessage, in read);
            }

            return gamertag;
        }

        private void CloseForShutdown(DevelopmentXboxIdentityState state)
        {
            _operations.Close();
            _addOperation = default;
            if (state == DevelopmentXboxIdentityState.UserAdded)
            {
                CloseUser();
            }

            MoveTo(DevelopmentXboxIdentityState.ShuttingDown);
        }

        // A count of 0 shows that each answer is stored, so TakeReply closes the last user before the shutdown ends.
        [HotPath]
        private void FinishShutdownWhenAnswered()
        {
            bool answered = Volatile.Read(ref _callsInFlight) == 0;
            TakeReply();
            if (answered)
            {
                MoveTo(DevelopmentXboxIdentityState.ShutDown);
            }
        }

        [HotPath]
        private void MoveTo(DevelopmentXboxIdentityState next)
        {
            KitResult moved = _state.MoveTo(next);
            if (moved.Failed)
            {
                _log.Write(LogLevel.Error, StateChangeRefusedMessage, (long)next);
            }
        }
    }
}
#endif
