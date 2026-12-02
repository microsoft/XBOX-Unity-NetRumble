using System;
using NetRumble.Adapters.PlayFab.Chat;
using NetRumble.Adapters.PlayFab.Privacy;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.PlayFab.SignIn;
using PartyCSharpSDK;
using Unity.Profiling;
using PF = global::PlayFab;
using XUserHandle = Unity.XGamingRuntime.XUserHandle;

namespace NetRumble.Adapters.PlayFab.Networking
{
    /// <summary>
    /// The PlayFab adapter's owner of PlayFab Party.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The owner calls the SDK's public lower-level Party layer, <c>PartyCSharpSDK.SDK</c>, not the SDK's Party
    /// component. When the game adds the signed-in player, the owner initializes Party with the player's title,
    /// creates the local user and its chat control, and selects the player's voice devices.
    /// It processes Party's state changes in its pump, and it cleans Party up in order. While the PlayFab adapter owns
    /// Party, the game must not use <c>PlayFabMultiplayerManager</c>, and it must not call the Party layer itself.
    /// </para>
    /// <para>
    /// The owner also does the Xbox chat jobs, as Godot NetRumble and MonoGame NetRumble do.
    /// It keeps chat with each remote player off until it confirms the player's Xbox ID claim against the PlayFab
    /// entity that Party authenticated, and until the Xbox privacy check answers for voice and for text separately,
    /// with the mute list and the avoid list. Then it sets Party's chat permissions and incoming mutes for that player.
    /// It sends typed text only to the players whom these rules allow. When Party keeps a chat permission
    /// that the rules took back, the owner removes the local player, so that Party ends the chat.
    /// </para>
    /// <para>
    /// <see cref="PartyNetwork"/> gives the game the Party networks of the local player, and <see cref="PlayerChat"/>
    /// gives the game the voice and text chat of the local player, both on top of the owner.
    /// </para>
    /// <para>
    /// <see cref="Runtime.KitRuntime.RestartMultiplayerServices"/> removes the local player as
    /// <see cref="RemoveLocalPlayer"/> does, and cleans Party up. When its time limit passes first,
    /// the owner cleans Party up at once. Until the restart ends, an add of the local player returns
    /// <see cref="KitErrorCode.InvalidState"/> with a retry hint. Then the next add initializes Party again.
    /// </para>
    /// <para>
    /// <see cref="Runtime.KitRuntime.Suspend"/> cleans Party up at once, because the GDK asks a game to clean Party
    /// up when the app is suspended, and to initialize it again after the resume, when the networking stack is
    /// ready (<c>Party.h</c>, <c>PartyManager::Initialize</c> and <c>PartyManager::Cleanup</c>). The local player
    /// and its chat control go, and the other players see a lost connection. After the resume, the next add of the
    /// local player initializes Party again. Each add first checks the connectivity gate of the runtime, and it
    /// returns <see cref="KitErrorCode.Offline"/> with a retry hint while the gate says that the device is offline.
    /// </para>
    /// <para>
    /// The runtime pumps the owner as an <see cref="IKitSubsystem"/>,
    /// and it shuts the owner down before the PlayFab services. Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed partial class PartyOwner : IKitSubsystem, ISuspendableSubsystem, IMultiplayerService
    {
        // The game adds and removes the local player now and then, and it releases each handle.
        private const int OperationCapacity = 4;

        // Tries in a row before the owner stops a safe change of a chat setting,
        // or removes the local player over a revocation. The pump tries once each frame.
        private const int MaxLeverAttempts = 3;

        private const string TitleIdFailedMessage =
            "The PlayFab adapter could not read the title ID of the player's PlayFab entity.";
        private const string PartyLibraryFailedMessage =
            "The PlayFab adapter could not call the PlayFab Party library. Check that the player has the Party "
                + "library.";
        private const string InitializeFailedMessage = "The PlayFab adapter could not initialize PlayFab Party.";
        private const string LocalUserFailedMessage =
            "The PlayFab adapter could not create the Party local user or start its chat control.";
        private const string ChatControlFailedMessage =
            "Party could not create the local chat control. The PlayFab adapter removes the local player.";
        private const string ChatControlTimedOutMessage =
            "Party did not create the local chat control in time. The PlayFab adapter removes the local player.";
        private const string AddEndedMessage =
            "The game ended the operation that adds the local player. The PlayFab adapter removes the local player.";
        private const string DestroyLocalUserFailedMessage =
            "Party could not remove the local user in order. The PlayFab adapter cleans Party up at once.";
        private const string RemovalTimedOutMessage =
            "Party did not remove the local user in time. The PlayFab adapter cleaned Party up at once.";
        private const string ForcedCleanupMessage =
            "Party did not shut down in time. The PlayFab adapter cleaned Party up at once.";
        private const string CleanupFailedMessage = "The PlayFab adapter could not clean up PlayFab Party.";
        private const string StartProcessingFailedMessage = "The PlayFab adapter could not read Party's state changes.";
        private const string FinishProcessingFailedMessage =
            "The PlayFab adapter could not give Party's state changes back to Party.";
        private const string VoiceInputUnavailableMessage = "Party could not use the local microphone for voice chat.";
        private const string VoiceOutputUnavailableMessage = "Party could not use the local speakers for voice chat.";
        private const string RemoteChatControlUnreadableMessage =
            "The PlayFab adapter could not read a remote chat control. Chat with that player stays off.";
        private const string RemoteChatPlayersFullMessage =
            "The PlayFab adapter tracks the largest number of remote chat players. Chat with the new player stays off.";
        private const string ContextFailedMessage =
            "The PlayFab adapter could not mark or unmark a remote chat control in Party.";
        private const string LeverFailedMessage =
            "The PlayFab adapter could not change a chat permission or an incoming mute in Party.";
        private const string SafeChangeStoppedMessage =
            "The PlayFab adapter stops trying to change a chat setting in Party. "
            + "Chat with that player stays within its checks. The PlayFab adapter tries again when the checks change.";
        private const string RevokeFailedMessage =
            "The PlayFab adapter could not take a chat permission back in Party. "
            + "It removes the local player, so that Party ends the chat.";
        private const string LocalChatControlLostMessage =
            "Party destroyed the local chat control. The PlayFab adapter removes the local player.";
        private const string ChatControlUnknownMessage =
            "The PlayFab adapter could not tell which chat control Party destroyed. "
            + "It ends the session and does not use the remote chat controls again.";
        private const string CallbacksPendingMessage =
            "Xbox privacy calls of Unity's GDK package have not called back yet. "
            + "The Party owner reports that it is shut down when they have.";
        private const string SuspendMessage =
            "The platform suspends the game. The PlayFab adapter cleans PlayFab Party up at once.";
        private const string StateChangeRefusedMessage =
            "The PlayFab adapter refused a change of the Party owner's state. This is a bug. Refused state:";

        private static readonly ProfilerMarker PumpMarker = new ProfilerMarker("PlayFabAdapter.Party.Pump");

        private readonly PartySettings _settings;
        private readonly KitLog _log;
        private readonly IMonotonicClock _clock;
        private readonly ConnectivityGate _connectivity;
        private readonly OperationTable _operations;
        private readonly StateMachine<PartyOwnerState> _state;
        private readonly RemoteChatPlayers _players;
        private readonly XboxChatPolicy _xboxPolicy;

        // The chat rules of the current session, or null when no session runs.
        private IChatPolicy _policy;

        // Party's local user uses the entity's handle, so the owner keeps the entity alive until Party is cleaned up.
        private PF.PFEntity _entity;
        private PARTY_HANDLE _party;
        private PARTY_LOCAL_USER_HANDLE _localUser;
        private PARTY_CHAT_CONTROL_HANDLE _localChatControl;
        private PartyVoiceDeviceState _voiceInputDeviceState;
        private PartyVoiceDeviceState _voiceOutputDeviceState;
        private bool _voiceInputStateObserved;
        private bool _voiceOutputStateObserved;
        private OperationHandle _addOperation;
        private OperationHandle _removeOperation;

        // The deadline of the step that runs: adding or removing the local player.
        private MonotonicTime _stepDeadline;

        // Party may not clean up while the owner processes its state changes, so the cleanup waits for the finish.
        private bool _cleanupPending;

        // False after the owner could not tell which chat control Party destroyed. A tracked control may be gone then,
        // so the cleanup leaves the custom contexts of the remote chat controls, and their GC handles stay allocated.
        private bool _contextsTrusted = true;

        // The Party network (PartyNetwork), which reads Party's state
        // changes after the owner and before the chat, or null.
        private IPartyStateChangeHandler _network;

        // The player's chat (PlayerChat), which reads Party's state changes after the owner and the network, or null.
        private IPartyStateChangeHandler _chat;

        // False while the game does not allow chat, for example when its communications privilege is denied.
        // Then every decision denies chat. It stays from session to session.
        private bool _chatAllowed = true;

        // True while a restart of the multiplayer services keeps Party stopped, from its start to its end.
        // The first cleanup of Party after the start is the stop of the restart:
        // then _restartStopped is true, and _restartResult is the result of the cleanup.
        private bool _restartHold;
        private bool _restartStopped;
        private KitResult _restartResult;

        /// <summary>
        /// Makes a Party owner. It does not call Party yet.
        /// </summary>
        /// <param name="settings">The settings.</param>
        /// <param name="log">The log.</param>
        /// <param name="clock">The clock of the deadlines.</param>
        /// <param name="connectivity">
        /// The connectivity gate of the runtime, <see cref="Runtime.KitRuntime.Connectivity"/>.
        /// Each add of the local player checks it first, because the GDK asks a
        /// game to wait for the networking stack before it initializes Party.
        /// </param>
        /// <remarks>
        /// The owner allocates its pools here, at setup.
        /// </remarks>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public PartyOwner(PartySettings settings, KitLog log, IMonotonicClock clock, ConnectivityGate connectivity)
            : this(settings, log, clock, connectivity, CreateGdkXboxPrivacy(settings))
        {
        }

        internal PartyOwner(
            PartySettings settings,
            KitLog log,
            IMonotonicClock clock,
            ConnectivityGate connectivity,
            IXboxPrivacy xboxPrivacy)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _log = log ?? throw new ArgumentNullException(nameof(log));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _connectivity = connectivity ?? throw new ArgumentNullException(nameof(connectivity));
            if (xboxPrivacy is null)
            {
                throw new ArgumentNullException(nameof(xboxPrivacy));
            }

            _operations = new OperationTable(OperationCapacity);
            _state = CreateStateMachine();
            _players = new RemoteChatPlayers(settings.MaxRemoteChatPlayers);
            _xboxPolicy =
                new XboxChatPolicy(xboxPrivacy, log, settings.MaxRemoteChatPlayers, settings.OperationTimeout);
        }

        /// <summary>
        /// Gets the current state.
        /// </summary>
        public PartyOwnerState State
        {
            [HotPath]
            get => _state.Current;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// It becomes true when the owner has cleaned Party up, and no privacy call of Unity's GDK package
        /// that the owner started can still call back. The GDK package has no way to cancel these calls.
        /// They call back when the game dispatches the GDK task queue, or when the GDK package closes that queue.
        /// </remarks>
        public bool IsShutDown => _state.Current == PartyOwnerState.ShutDown && !_xboxPolicy.HasPendingCallbacks;

        // The local player's XUID, which the PlayFab adapter's own messages carry to the other players as a claim.
        // It is empty without an Xbox player.
        internal XboxUserId LocalXboxUserId
        {
            [HotPath]
            get => _policy is null ? default : _policy.LocalXboxUserId;
        }

        internal PartyVoiceDeviceState VoiceInputDeviceState
        {
            [HotPath]
            get => _voiceInputDeviceState;
        }

        internal PartyVoiceDeviceState VoiceOutputDeviceState
        {
            [HotPath]
            get => _voiceOutputDeviceState;
        }

        /// <summary>
        /// Adds the player who signed in with an Xbox user to Party,
        /// so that the player can join Party networks and chat.
        /// </summary>
        /// <param name="signIn">
        /// The sign-in of the player, with a player who signed in with an Xbox user. The owner takes the
        /// player's PlayFab entity, the Xbox user and <see cref="PlayerSignIn.XboxIdOwnerLookup"/> from it.
        /// Do not sign the player out until the local player is removed.
        /// </param>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the operation started. <see cref="KitErrorCode.InvalidState"/> when the owner has a local
        /// player, when no player is signed in with an Xbox user, or when the game's identity gives another Xbox
        /// user than the user who signed in. The same code with a retry hint when the identity has no Xbox user now,
        /// and while a restart of the multiplayer services runs. <see cref="KitErrorCode.Offline"/> with a retry
        /// hint while the connectivity gate says that the device is offline, for example right after a resume.
        /// <see cref="KitErrorCode.ShutDown"/> after shutdown, <see cref="KitErrorCode.InvalidArgument"/> for
        /// a null sign-in, <see cref="KitErrorCode.PoolFull"/> when too many handles are not released, or
        /// <see cref="KitErrorCode.SdkError"/> when the GDK or Party failed. After a failure, the owner keeps nothing.
        /// </returns>
        /// <remarks>
        /// <para>
        /// The owner reads the Xbox user from the game's identity again, through the sign-in
        /// (<see cref="IXboxIdentity"/>). It refuses a user who is not the user who signed in.
        /// So the privacy checks and the voice devices always belong to the player of the PlayFab entity that
        /// Party authenticates.
        /// </para>
        /// <para>
        /// The owner initializes Party with the entity's title, and it creates the Party local user.
        /// The operation succeeds when Party has created the local chat control.
        /// The owner then selects the player's own default microphone and speakers with the player's XUID.
        /// </para>
        /// <para>
        /// Before you call it, initialize Xbox services with Unity's GDK package,
        /// and dispatch the GDK's task queue on the main thread each frame. The privacy checks need both.
        /// </para>
        /// <para>
        /// The method takes the sign-in, so a game can add the player
        /// without the types of the PlayFab SDK or of Unity's GDK package.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult AddXboxPlayer(PlayerSignIn signIn, out OperationHandle operation)
        {
            operation = default;
            KitResult allowed = CheckCanAddPlayer();
            if (allowed.Failed)
            {
                return allowed;
            }

            if (signIn is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            PF.PFEntity entity = signIn.Entity;
            if (entity is null || signIn.Method != SignInMethod.XboxUser)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            KitResult read = signIn.GetSignedInXboxUser(out XUserHandle xboxUser);
            if (read.Failed)
            {
                return read;
            }

            return AddXboxPlayer(entity, xboxUser, signIn.XboxIdOwnerLookup, out operation);
        }

        // The caller gives the entity, the Xbox user and the owner lookup of one sign-in, and it has checked
        // that the user is the user who signed in, as AddXboxPlayer(PlayerSignIn, out OperationHandle) does.
        [HotPath]
        internal KitResult AddXboxPlayer(
            PF.PFEntity entity,
            XUserHandle xboxUser,
            IXboxIdOwnerLookup xboxIdOwnerLookup,
            out OperationHandle operation)
        {
            operation = default;
            KitResult allowed = CheckCanAddPlayer();
            if (allowed.Failed)
            {
                return allowed;
            }

            if (entity is null || xboxUser is null || xboxIdOwnerLookup is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            KitResult opened = _xboxPolicy.Begin(xboxUser, xboxIdOwnerLookup);
            if (opened.Failed)
            {
                return opened;
            }

            KitResult added = AddLocalPlayer(entity, _xboxPolicy, out operation);
            if (added.Failed)
            {
                _xboxPolicy.End();
            }

            return added;
        }

        /// <summary>
        /// Removes the local player from Party, for example after the player signs out.
        /// </summary>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the operation started. <see cref="KitErrorCode.InvalidState"/> when the owner has
        /// no local player or removes it already, <see cref="KitErrorCode.ShutDown"/> after shutdown,
        /// or <see cref="KitErrorCode.PoolFull"/> when too many handles are not released.
        /// </returns>
        /// <remarks>
        /// Party removes the local user from every network and destroys its chat control.
        /// Then the owner cleans Party up. The operation ends when Party is cleaned up.
        /// An operation that still adds the local player ends with <see cref="KitErrorCode.Canceled"/>.
        /// Cancel cannot stop a removal that has started. Read <see cref="State"/> to see when the removal is done.
        /// </remarks>
        [HotPath]
        public KitResult RemoveLocalPlayer(out OperationHandle operation)
        {
            operation = default;
            PartyOwnerState state = _state.Current;
            if (state == PartyOwnerState.ShuttingDown || state == PartyOwnerState.ShutDown)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (state != PartyOwnerState.AddingLocalPlayer && state != PartyOwnerState.LocalPlayerReady)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            KitResult started = _operations.Start(_clock.Now + _settings.OperationTimeout, out operation);
            if (started.Failed)
            {
                return started;
            }

            _removeOperation = operation;
            CompleteOperation(ref _addOperation, KitResult.Failure(KitErrorCode.Canceled));
            StartRemoval();
            return KitResult.Success;
        }

        /// <summary>
        /// Gets the Xbox user ID of a remote player, when the PlayFab adapter has confirmed the player's claim.
        /// </summary>
        /// <param name="remotePlayer">The PlayFab entity that Party authenticated for the remote player.</param>
        /// <param name="xboxUserId">The confirmed XUID, or the default value.</param>
        /// <returns>True when the PlayFab adapter confirmed the player's XUID claim.</returns>
        /// <remarks>
        /// Use only a confirmed XUID for a privacy, privilege, profile, report or mute action.
        /// </remarks>
        [HotPath]
        public bool TryGetVerifiedXboxUserId(in EntityId remotePlayer, out XboxUserId xboxUserId) =>
            _players.TryGetVerifiedXboxUserId(remotePlayer, out xboxUserId);

        /// <inheritdoc/>
        [HotPath]
        public void Pump(MonotonicTime now)
        {
            if (_state.Current == PartyOwnerState.ShutDown)
            {
                return;
            }

            PumpMarker.Begin();
            try
            {
                _operations.ExpireDeadlines(now);
                if (_party is not null)
                {
                    ProcessStateChanges();
                }

                if (_cleanupPending)
                {
                    FinishCleanup();
                }

                CheckStepDeadline(now);
                if (_state.Current == PartyOwnerState.LocalPlayerReady)
                {
                    _policy.Update(_players, now);
                    UpdateChat();
                }
            }
            finally
            {
                PumpMarker.End();
            }
        }

        /// <inheritdoc/>
        /// <remarks>
        /// The owner ends its running operations with <see cref="KitErrorCode.ShutDown"/>, drops its running checks,
        /// and starts to destroy the local user. Party removes the user from every network and destroys its
        /// chat control. When Party reports that the user is gone, the owner cleans Party up and is shut down.
        /// </remarks>
        public void BeginShutdown()
        {
            PartyOwnerState state = _state.Current;
            if (state == PartyOwnerState.ShuttingDown || state == PartyOwnerState.ShutDown)
            {
                return;
            }

            CloseOperations();
            EndChecks();
            MoveTo(PartyOwnerState.ShuttingDown);
            if (_party is null)
            {
                MoveTo(PartyOwnerState.ShutDown);
                return;
            }

            if (state == PartyOwnerState.RemovingLocalPlayer || _cleanupPending)
            {
                return;
            }

            uint error = PartyCalls.DestroyLocalUser(_party, _localUser);
            if (error != PartyCalls.Success)
            {
                _log.Write(
                    LogLevel.Warning,
                    DestroyLocalUserFailedMessage,
                    KitResult.PartyFailure(KitErrorCode.SdkError, error, false));
                _cleanupPending = true;
            }
        }

        /// <inheritdoc/>
        /// <remarks>
        /// The owner cleans Party up at once. Party's cleanup reclaims
        /// every Party resource, also those of unfinished operations.
        /// </remarks>
        public void ForceShutdown()
        {
            PartyOwnerState state = _state.Current;
            if (state == PartyOwnerState.ShutDown)
            {
                return;
            }

            if (state != PartyOwnerState.ShuttingDown)
            {
                CloseOperations();
                MoveTo(PartyOwnerState.ShuttingDown);
            }

            if (_party is not null)
            {
                _log.Write(LogLevel.Warning, ForcedCleanupMessage);
            }

            _cleanupPending = false;
            CleanUpParty();
            MoveTo(PartyOwnerState.ShutDown);
            if (_xboxPolicy.HasPendingCallbacks)
            {
                _log.Write(LogLevel.Warning, CallbacksPendingMessage);
            }
        }

        /// <inheritdoc/>
        /// <remarks>
        /// <para>
        /// The GDK asks a game to clean Party up when the app is suspended (<c>Party.h</c>,
        /// <c>PartyManager::Cleanup</c>). So the owner cleans Party up at once,
        /// as at the time limit of a restart of the multiplayer services, and it waits for nothing.
        /// The local player and its chat control go. Party's cleanup removes the player from
        /// its networks without a graceful leave, so the other players see a lost connection.
        /// </para>
        /// <para>
        /// An add of the local player that runs ends with <see cref="KitErrorCode.Canceled"/>.
        /// A removal that the game started ends with success, because the player is out of Party.
        /// A restart of the multiplayer services that runs takes the cleanup as the stop of Party.
        /// The state is <see cref="PartyOwnerState.NoLocalPlayer"/> after the call. After the resume,
        /// the next add initializes Party again, when the connectivity gate says that the device is not offline.
        /// </para>
        /// </remarks>
        [HotPath]
        public void Suspend()
        {
            PartyOwnerState state = _state.Current;
            if (_party is null || state == PartyOwnerState.ShuttingDown || state == PartyOwnerState.ShutDown)
            {
                return;
            }

            _log.Write(LogLevel.Info, SuspendMessage);
            if (IsAddingOrReady())
            {
                // No completion of Party can come before the process freezes,
                // so the owner destroys no local user first.
                CompleteOperation(ref _addOperation, KitResult.Failure(KitErrorCode.Canceled));
                MoveTo(PartyOwnerState.RemovingLocalPlayer);
            }

            _cleanupPending = false;
            CleanUpParty();
            if (_state.Current == PartyOwnerState.RemovingLocalPlayer)
            {
                MoveTo(PartyOwnerState.NoLocalPlayer);
            }

            CompleteOperation(ref _removeOperation, KitResult.Success);
        }

        // Party's state changes come only in the owner's pump,
        // and the runtime starts no restart in its pump. So only a shutdown refuses.
        [HotPath]
        KitResult IMultiplayerService.CheckRestart()
        {
            PartyOwnerState state = _state.Current;
            return state == PartyOwnerState.ShuttingDown || state == PartyOwnerState.ShutDown
                ? KitResult.Failure(KitErrorCode.ShutDown)
                : KitResult.Success;
        }

        // Removes the local player as RemoveLocalPlayer does: Party removes the player from every network and
        // destroys its chat control, and then the owner cleans Party up. A removal that runs already goes on.
        // Without a local player, Party does not run, so the stop has returned already.
        // When the restart's time limit passes first, StopNow cleans Party up at once.
        [HotPath]
        void IMultiplayerService.BeginRestart()
        {
            _restartHold = true;
            _restartStopped = false;
            _restartResult = KitResult.Success;
            PartyOwnerState state = _state.Current;
            if (IsAddingOrReady())
            {
                CompleteOperation(ref _addOperation, KitResult.Failure(KitErrorCode.Canceled));
                StartRemoval();
            }
            else if (state == PartyOwnerState.NoLocalPlayer)
            {
                _restartStopped = true;
            }
        }

        // The time limit of the restart passed before Party removed
        // the local player, so the owner cleans Party up at once.
        [HotPath]
        void IMultiplayerService.StopNow()
        {
            if (_state.Current != PartyOwnerState.RemovingLocalPlayer)
            {
                return;
            }

            if (_cleanupPending)
            {
                FinishCleanup();
                return;
            }

            CleanUpLateRemoval();
        }

        [HotPath]
        bool IMultiplayerService.TryGetRestartResult(out KitResult result)
        {
            result = _restartResult;
            return _restartStopped;
        }

        [HotPath]
        void IMultiplayerService.EndRestart()
        {
            _restartHold = false;
            _restartStopped = false;
            _restartResult = KitResult.Success;
        }

        // Decides again for each player whose checks changed. The typed text follows each decision at once.
        // In the ready state, it also brings Party's chat settings to each decision.
        // During a removal and during the shutdown, it changes no chat setting:
        // Party destroys the local chat control with the local user, and that ends the chat.
        [HotPath]
        private void UpdateChat()
        {
            for (int index = 0; index < _players.Count; index++)
            {
                RemoteChatPlayer player = _players.At(index);
                if (player.NeedsDecision)
                {
                    player.SetDecision(_policy is null || !_chatAllowed ? ChatDecision.Denied : _policy.Decide(player));
                }

                if (_state.Current == PartyOwnerState.LocalPlayerReady && _localChatControl is not null)
                {
                    ConvergeLevers(player);
                }
            }
        }

        // Brings Party's settings for the player to the decision and the local player's own mute,
        // and tries again at each update while they differ. A safe change gets MaxLeverAttempts tries,
        // then it waits for the next decision: chat stays within the checks.
        // A grant that the checks or the mute took back must not stay. When the revocation keeps failing,
        // the owner removes the local player, and Party ends the chat with the local chat control.
        [HotPath]
        private void ConvergeLevers(RemoteChatPlayer player)
        {
            ChatLevers wanted = player.WantedLevers;
            if (player.AppliedLevers.Matches(wanted) || player.FailedSafeChanges >= MaxLeverAttempts)
            {
                return;
            }

            ApplyLevers(player, wanted);
            if (player.FailedRevocations >= MaxLeverAttempts)
            {
                _log.Write(LogLevel.Error, RevokeFailedMessage);
                StartRemoval();
            }
            else if (player.FailedSafeChanges == MaxLeverAttempts)
            {
                _log.Write(LogLevel.Warning, SafeChangeStoppedMessage);
            }
        }

        // Sets the incoming mutes first and the permissions last. A call that fails leaves its old setting,
        // and the player records the settings that Party has now.
        [HotPath]
        private void ApplyLevers(RemoteChatPlayer player, ChatLevers wanted)
        {
            PARTY_CHAT_CONTROL_HANDLE remote = player.ChatControl;
            ChatLevers applied = player.AppliedLevers;
            PARTY_CHAT_PERMISSION_OPTIONS permissions = applied.Permissions;
            bool audioMuted = applied.IncomingAudioMuted;
            bool textMuted = applied.IncomingTextMuted;
            if (wanted.IncomingAudioMuted != audioMuted
                && SetLever(PartyCalls.SetIncomingAudioMuted(_localChatControl, remote, wanted.IncomingAudioMuted)))
            {
                audioMuted = wanted.IncomingAudioMuted;
            }

            if (wanted.IncomingTextMuted != textMuted
                && SetLever(PartyCalls.SetIncomingTextMuted(_localChatControl, remote, wanted.IncomingTextMuted)))
            {
                textMuted = wanted.IncomingTextMuted;
            }

            if (wanted.Permissions != permissions
                && SetLever(PartyCalls.SetPermissions(_localChatControl, remote, wanted.Permissions)))
            {
                permissions = wanted.Permissions;
            }

            player.RecordLevers(new ChatLevers(permissions, audioMuted, textMuted));
        }

        [HotPath]
        private bool SetLever(uint error)
        {
            if (error == PartyCalls.Success)
            {
                return true;
            }

            _log.Write(
                LogLevel.Warning,
                LeverFailedMessage,
                KitResult.PartyFailure(KitErrorCode.SdkError, error, false));
            return false;
        }

        // Gives the operation its final result.
        // Fails when the operation had ended already, by cancel or by its deadline.
        [HotPath]
        private KitResult CompleteOperation(ref OperationHandle operation, KitResult result)
        {
            if (operation == default)
            {
                return KitResult.Success;
            }

            KitResult completed = _operations.Complete(operation, result);
            operation = default;
            return completed;
        }

        private void CloseOperations()
        {
            _operations.Close();
            _addOperation = default;
            _removeOperation = default;
        }

        [HotPath]
        private bool IsAddingOrReady()
        {
            PartyOwnerState state = _state.Current;
            return state == PartyOwnerState.AddingLocalPlayer || state == PartyOwnerState.LocalPlayerReady;
        }

        [HotPath]
        private void MoveTo(PartyOwnerState next)
        {
            KitResult moved = _state.MoveTo(next);
            if (moved.Failed)
            {
                _log.Write(LogLevel.Error, StateChangeRefusedMessage, (long)next);
            }
        }
    }
}
