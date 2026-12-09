using System;
using NetRumble.Adapters.PlayFab.Privacy;
using NetRumble.Adapters.PlayFab.Runtime;
using Unity.Profiling;
using PF = global::PlayFab;

namespace NetRumble.Adapters.PlayFab.SignIn
{
    /// <summary>
    /// Signs the local player in to PlayFab, and keeps the player's PlayFab entity for the other features.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The game signs the player in with the Xbox user that its identity gives, with <see cref="SignInWithXboxUser"/>.
    /// The game also decides whether PlayFab may create an account for a user who has none,
    /// with <see cref="AccountCreation"/>.
    /// After the sign-in, <see cref="Entity"/> gives the player's PlayFab entity: the handle for each PlayFab call that
    /// needs the player's identity. <see cref="Refresh"/> signs the same entity in again, and <see cref="SignOut"/>
    /// closes it. <see cref="SetDisplayName"/> gives the player's account the name that other players see, for example
    /// the player's gamertag. <see cref="XboxIdOwnerLookup"/> checks other players' Xbox ID claims for the Party owner.
    /// </para>
    /// <para>
    /// Each sign-in, each refresh and each change of the display name is an operation with a deadline,
    /// and the game can cancel it. The PlayFab SDK cannot cancel its calls. So a cancel or a deadline
    /// ends the operation at once, with exactly one final result, while the PlayFab call goes on.
    /// When that call ends, the PlayFab adapter drops its answer, and it closes the entity that the call made.
    /// <see cref="IsXboxUserInUse"/> tells the game when no such call is left, so that it may remove its Xbox user.
    /// </para>
    /// <para>
    /// The PlayFab adapter never logs, shows or stores entity tokens, Xbox tokens or session tickets.
    /// The runtime pumps the sign-in as an <see cref="IKitSubsystem"/>. Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed partial class PlayerSignIn : IKitSubsystem
    {
        /// <summary>
        /// The default time limit of a sign-in, of a refresh and of a change of the display name, in seconds.
        /// </summary>
        public const int DefaultOperationTimeoutSeconds = 30;

        private const string NoSignInMessage =
            "The PlayFab adapter sign-in needs KitFeatures.XboxSignIn in a build with \"Build for GDK\" on.";
        private const string XboxSignInUnavailableMessage =
            "Xbox sign-in is not available. "
                + "Turn on KitFeatures.XboxSignIn in the settings, and build with \"Build for GDK\" on.";
        private const string SignedInMessage = "The player signed in to PlayFab.";
        private const string SignInFailedMessage = "The PlayFab adapter could not sign the player in to PlayFab.";
        private const string SignInEndedEarlyMessage =
            "The sign-in ended before PlayFab answered: the game canceled it, or its time limit passed. "
                + "The PlayFab adapter drops the answer when it comes.";
        private const string LateAnswerMessage =
            "PlayFab answered a sign-in that had ended. The PlayFab adapter dropped the answer.";
        private const string EntityIdUnreadableMessage =
            "The PlayFab adapter could not read the ID of the player's PlayFab entity, so the sign-in failed.";
        private const string EntityNotClosedMessage = "The PlayFab adapter could not close a PlayFab entity.";
        private const string SandboxUnreadableMessage =
            "The PlayFab adapter could not read the Xbox sandbox, so it cannot check other players' Xbox ID claims in "
                + "this session.";
        private const string RefreshedMessage = "The PlayFab adapter signed the player in to PlayFab again.";
        private const string RefreshFailedMessage = "The PlayFab adapter could not sign the player in to PlayFab "
            + "again.";
        private const string XboxUserChangedMessage =
            "The identity gives another Xbox user than the one who signed in. Sign out, and sign in again.";
        private const string SignedOutMessage = "The player signed out of PlayFab.";
        private const string DisplayNameSetMessage = "The PlayFab adapter changed the display name of the player.";
        private const string DisplayNameFailedMessage = "The PlayFab adapter could not change the display name of the "
            + "player.";
        private const string TaskNotKeptMessage =
            "The PlayFab adapter could not keep the task of a sign-in call. This is a bug.";
        private const string CallsStillRunMessage =
            "A PlayFab call of the sign-in still runs after the time limit of the shutdown. "
                + "The PlayFab adapter drops the answer of each such call. "
                + "When a sign-in call makes an entity, the PlayFab adapter closes it. "
                + "The PlayFab adapter closes PlayFab services only after every such call has ended.";
        private const string StateChangeRefusedMessage =
            "The PlayFab adapter refused a change of the sign-in state. This is a bug. Refused state:";

        // A display name holds only printable ASCII, spaces included.
        private const char FirstDisplayNameCharacter = ' ';
        private const char LastDisplayNameCharacter = '~';

        private static readonly ProfilerMarker PumpMarker = new ProfilerMarker(KitMarkerNames.Package + "SignIn.Pump");

        private readonly PlayFabServices _services;
        private readonly KitLog _log;
        private readonly IMonotonicClock _clock;
        private readonly TimeSpan _operationTimeout;

        // The result of CheckXboxSignIn, read once at creation.
        private readonly KitResult _xboxSignIn;
        private readonly OperationTable _operations;
        private readonly StateMachine<SignInState> _state;
        private readonly SdkTaskQueue<PF.PFResult<PF.PFPlayerEntity>> _signIns;
        private readonly SdkTaskQueue<PF.PFResult> _refreshes;
        private readonly SdkTaskQueue<PF.PFResult<PF.PFAccountManagementSetDisplayNameResponse>> _displayNames;
        private readonly int _taskCapacity;
        private readonly SignInReceiver _signInReceiver;
        private readonly RefreshReceiver _refreshReceiver;
        private readonly DisplayNameReceiver _displayNameReceiver;
        private readonly LateEntityCloser _lateEntities;
        private readonly PlayFabXboxIdOwnerLookup _lookup;

        // How the running sign-in or the session signs in. The identity, the XUID
        // and the account creation are kept for a refresh.
        private SignInMethod _method;
        private IXboxIdentity _identity;
        private XboxUserId _xboxUserId;
        private AccountCreation _accountCreation;

        // The PlayFab entity of the session. The PlayFab adapter owns it, and it closes it at sign-out and at shutdown.
        private PF.PFPlayerEntity _entity;
        private EntityId _entityId;

        private OperationHandle _signInOperation;
        private MonotonicTime _signInDeadline;
        private OperationHandle _refreshOperation;
        private MonotonicTime _refreshDeadline;
        private OperationHandle _displayNameOperation;
        private MonotonicTime _displayNameDeadline;

        // Creation is the warm-up of the sign-in: it allocates its pools here.
        private PlayerSignIn(KitRuntime runtime, TimeSpan operationTimeout, SignInTasks tasks)
        {
            KitConfiguration configuration = runtime.Configuration;
            _services = runtime.Services;
            _log = runtime.Log;
            _clock = runtime.Clock;
            _operationTimeout = operationTimeout;
            _xboxSignIn = CheckXboxSignIn(configuration);
            _taskCapacity = tasks.Capacity;
            _operations = new OperationTable(tasks.Capacity);
            _state = CreateStateMachine();
            _signIns = tasks.SignIns;
            _refreshes = tasks.Refreshes;
            _displayNames = tasks.DisplayNames;
            _signInReceiver = new SignInReceiver(this);
            _refreshReceiver = new RefreshReceiver(this);
            _displayNameReceiver = new DisplayNameReceiver(this);
            _lateEntities = new LateEntityCloser(this);
            _lookup = new PlayFabXboxIdOwnerLookup(_log, tasks.OwnerChecks, tasks.Capacity);
        }

        /// <summary>
        /// Gets the current state.
        /// </summary>
        public SignInState State
        {
            [HotPath]
            get => _state.Current;
        }

        /// <summary>
        /// Gets how the player signs in or signed in.
        /// It is <see cref="SignInMethod.None"/> when no sign-in runs and no player is signed in.
        /// </summary>
        public SignInMethod Method
        {
            [HotPath]
            get => _method;
        }

        /// <summary>
        /// Gets a value that tells whether the settings and the build have Xbox sign-in:
        /// the settings turn on <see cref="KitFeatures.XboxSignIn"/>, and the build has "Build for GDK" on.
        /// </summary>
        /// <remarks>
        /// When it is false, <see cref="SignInWithXboxUser"/> returns <see cref="KitErrorCode.FeatureUnavailable"/>.
        /// It does not tell whether the Xbox sign-in works on this PC:
        /// the Xbox sign-in may work only in a packaged build, not in the Editor.
        /// </remarks>
        public bool IsXboxSignInAvailable
        {
            [HotPath]
            get => _xboxSignIn.Succeeded;
        }

        /// <summary>
        /// Gets the signed-in player's PlayFab entity,
        /// or null when <see cref="State"/> is not <see cref="SignInState.SignedIn"/>.
        /// </summary>
        /// <remarks>
        /// <para>
        /// Use it for each PlayFab call that needs the player's identity. The features of the PlayFab adapter read
        /// it from the sign-in, for example <c>PartyOwner.AddXboxPlayer</c>. The PlayFab adapter owns the entity,
        /// so do not dispose it. It stays valid until <see cref="SignOut"/> or the shutdown.
        /// Stop using it before then: for example, remove the player from Party before the player signs out.
        /// </para>
        /// <para>
        /// The entity keeps the player's entity token in native memory. Each holder of the entity can read that token
        /// with <c>PFEntity.GetEntityTokenAsync</c>, so give the entity only to code that you trust.
        /// The PlayFab adapter never reads, logs or shows the token.
        /// The entity also keeps the SDK's login result in memory. That result has no tokens.
        /// </para>
        /// </remarks>
        public PF.PFEntity Entity
        {
            [HotPath]
            get => _state.Current == SignInState.SignedIn ? _entity : null;
        }

        /// <summary>
        /// Gets the ID of the signed-in player's title player account,
        /// or the default value when <see cref="State"/> is not <see cref="SignInState.SignedIn"/>.
        /// </summary>
        public EntityId EntityId
        {
            [HotPath]
            get => _state.Current == SignInState.SignedIn ? _entityId : default;
        }

        /// <summary>
        /// Gets the Xbox user ID of the player who signs in or signed in with an Xbox user, or the default value.
        /// </summary>
        public XboxUserId XboxUserId
        {
            [HotPath]
            get => _xboxUserId;
        }

        /// <summary>
        /// Gets the check of other players' Xbox ID claims. <c>PartyOwner.AddXboxPlayer</c> takes it from the sign-in.
        /// </summary>
        /// <remarks>
        /// <para>
        /// It asks PlayFab which title player account owns an Xbox user ID, with the signed-in player's entity.
        /// It works while a player is signed in with an Xbox user. At other times,
        /// its <see cref="IXboxIdOwnerLookup.Start"/> fails, and the Party owner keeps chat with that player off.
        /// </para>
        /// <para>
        /// The sign-in gives it the answers of PlayFab in its pump step. So create the sign-in before the Party owner,
        /// and the Party owner reads each answer in the same frame.
        /// </para>
        /// </remarks>
        public IXboxIdOwnerLookup XboxIdOwnerLookup
        {
            [HotPath]
            get => _lookup;
        }

        [HotPath]
        internal KitResult ReadSandboxId(out string sandboxId) => _lookup.ReadSandboxId(out sandboxId);

        /// <summary>
        /// Gets a value that tells whether the sign-in may still use the game's Xbox user.
        /// </summary>
        /// <remarks>
        /// <para>
        /// It is true while a player signs in or is signed in with an Xbox user, and while a PlayFab call that
        /// the sign-in started has not ended: a sign-in, a refresh, a change of the display name or a check of an
        /// Xbox ID claim. A call goes on after its operation has ended, for example after a cancel, a time-out or
        /// <see cref="SignOut"/>. So it counts until the PlayFab adapter has taken the call's answer, once a frame, and
        /// the sign-in closes the entity of a late answer at that time. This holds after a forced shutdown too.
        /// </para>
        /// <para>
        /// Keep the handle of the Xbox user open while it is true. When it is false, the sign-in no longer
        /// reads the user from the identity, and no PlayFab call of the sign-in can still use the user.
        /// Then the game may remove the Xbox user and close its handle. To remove the user of a signed-in player,
        /// call <see cref="SignOut"/>, and wait until this property is false. The Party owner uses the Xbox user too,
        /// through its own Xbox services context, so remove the player from Party before the sign-out.
        /// </para>
        /// <para>
        /// A sign-in and a refresh give the handle of the user to the PlayFab SDK. The public PlayFab C SDK copies
        /// the handle when the call starts, but the PlayFab adapter does not rely on that copy, so it counts
        /// each call until it ends. The other calls use the player's entity, which the SDK signed in with the user.
        /// </para>
        /// <para>
        /// It changes only on the main thread: when the game or a feature calls the sign-in,
        /// and during the pump and the shutdown of the PlayFab adapter. A PlayFab call that never ends keeps it true.
        /// When the sign-in reports <see cref="IsShutDown"/>, it is false. It allocates nothing. The end of a call's
        /// task does not prove that the SDK's callback has returned. The package documentation lists that limitation of
        /// the SDK.
        /// </para>
        /// </remarks>
        public bool IsXboxUserInUse
        {
            [HotPath]
            get => _method == SignInMethod.XboxUser || HasCalls();
        }

        /// <inheritdoc/>
        /// <remarks>
        /// It becomes true when the sign-in has closed its entity, every PlayFab call that it started has ended,
        /// and the sign-in has closed each entity that such a call made. This holds after a forced shutdown too.
        /// </remarks>
        public bool IsShutDown => _state.Current == SignInState.ShutDown && !HasCalls();

        /// <summary>
        /// Creates the sign-in, and adds it to the runtime as a subsystem.
        /// </summary>
        /// <param name="runtime">The running runtime.</param>
        /// <param name="operationTimeout">The time limit of each sign-in,
        /// each refresh and each change of the display name. It must be more than zero.</param>
        /// <param name="signIn">The sign-in, or null when the creation failed.</param>
        /// <returns>
        /// Success. <see cref="KitErrorCode.InvalidArgument"/> for a null runtime, or for a time limit that is
        /// not more than zero. <see cref="KitErrorCode.ShutDown"/> after the shutdown of the runtime has begun.
        /// <see cref="KitErrorCode.FeatureUnavailable"/> when the settings turn on no sign-in that this build contains.
        /// Xbox sign-in needs a build with "Build for GDK" on. <see cref="KitErrorCode.PoolFull"/>
        /// when the runtime has no room for another subsystem or for more SDK task queues.
        /// </returns>
        /// <remarks>
        /// <para>
        /// Create it right after the runtime, and before the subsystems that use the player's entity,
        /// such as the Party owner. The runtime shuts the subsystems down in reverse order,
        /// so they stop using the entity before the sign-in closes it.
        /// </para>
        /// <para>
        /// The sign-in reads <see cref="KitFeatures.XboxSignIn"/> from the settings.
        /// It allocates its pools and queues here, so create it at start-up.
        /// </para>
        /// </remarks>
        public static KitResult Create(KitRuntime runtime, TimeSpan operationTimeout, out PlayerSignIn signIn)
        {
            signIn = null;
            if (runtime is null || operationTimeout <= TimeSpan.Zero)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (runtime.State != KitRuntimeState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            KitConfiguration configuration = runtime.Configuration;
            if (CheckXboxSignIn(configuration).Failed)
            {
                runtime.Log.Write(LogLevel.Error, NoSignInMessage);
                return KitResult.Failure(KitErrorCode.FeatureUnavailable);
            }

            KitResult queued =
                SignInTasks.Create(runtime.SdkTasks, configuration.PoolSizes.Operations, out SignInTasks tasks);
            if (queued.Failed)
            {
                return queued;
            }

            var created = new PlayerSignIn(runtime, operationTimeout, tasks);
            KitResult added = runtime.AddSubsystem(created);
            if (added.Failed)
            {
                return added;
            }

            signIn = created;
            return KitResult.Success;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// It takes the answers of the PlayFab calls that ended, ends the operations whose deadline passed,
        /// and gives the answers of Xbox ID checks to <see cref="XboxIdOwnerLookup"/>.
        /// </remarks>
        [HotPath]
        public void Pump(MonotonicTime now)
        {
            if (_state.Current == SignInState.ShutDown)
            {
                return;
            }

            PumpMarker.Begin();
            try
            {
                _operations.ExpireDeadlines(now);
                _signIns.DeliverEnded(_signInReceiver);
                _refreshes.DeliverEnded(_refreshReceiver);
                _displayNames.DeliverEnded(_displayNameReceiver);
                _lookup.TakeAnswers();
                CheckSignInEnded(now);
                CheckRefreshEnded(now);
                CheckDisplayNameEnded(now);
                if (_state.Current == SignInState.ShuttingDown)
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
        /// The running operations end with <see cref="KitErrorCode.ShutDown"/>. The sign-in closes the player's entity.
        /// Then it waits until the PlayFab calls that it started have ended, and it closes each entity that they make.
        /// </remarks>
        public void BeginShutdown()
        {
            SignInState state = _state.Current;
            if (state == SignInState.ShuttingDown || state == SignInState.ShutDown)
            {
                return;
            }

            CloseSession(state);
            FinishShutdownWhenIdle();
        }

        /// <inheritdoc/>
        /// <remarks>
        /// No answer of a PlayFab call reaches the game after this call. The sign-in still closes the
        /// entity of each sign-in answer that it has not taken: at once, or when the call ends. It reports
        /// <see cref="IsShutDown"/> only after every call has ended, so PlayFab services close after these entities.
        /// </remarks>
        public void ForceShutdown()
        {
            SignInState state = _state.Current;
            if (state == SignInState.ShutDown)
            {
                return;
            }

            if (state != SignInState.ShuttingDown)
            {
                CloseSession(state);
            }

            // Only the answer of a sign-in holds a native handle, its entity. The answers of refreshes,
            // of changes of the display name and of owner checks are managed data, so their queues drop them.
            _signIns.Abandon(_lateEntities);
            _refreshes.Abandon();
            _displayNames.Abandon();
            _lookup.Abandon();

            // The queues have dropped the answers that ended,
            // so each call that they still hold had not ended at the last collection.
            if (HasCalls())
            {
                _log.Write(LogLevel.Warning, CallsStillRunMessage);
            }

            MoveTo(SignInState.ShutDown);
        }

        private static StateMachine<SignInState> CreateStateMachine() =>
            new StateMachine<SignInState>(
                SignInState.SignedOut,
                new StateTransition<SignInState>(SignInState.SignedOut, SignInState.SigningIn),
                new StateTransition<SignInState>(SignInState.SigningIn, SignInState.SignedIn),
                new StateTransition<SignInState>(SignInState.SigningIn, SignInState.SignedOut),
                new StateTransition<SignInState>(SignInState.SignedIn, SignInState.SignedOut),
                new StateTransition<SignInState>(SignInState.SignedOut, SignInState.ShuttingDown),
                new StateTransition<SignInState>(SignInState.SigningIn, SignInState.ShuttingDown),
                new StateTransition<SignInState>(SignInState.SignedIn, SignInState.ShuttingDown),
                new StateTransition<SignInState>(SignInState.ShuttingDown, SignInState.ShutDown));
    }
}
