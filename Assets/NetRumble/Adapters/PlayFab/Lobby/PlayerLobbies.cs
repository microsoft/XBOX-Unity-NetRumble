using System;
using NetRumble.Adapters.PlayFab.Multiplayer;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.PlayFab.SignIn;
using Unity.Profiling;
using PF = global::PlayFab;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    /// <summary>
    /// The lobbies of the local player: create, join with a join code or a connection string, find, leave,
    /// read and change lobby and member properties, and follow member and owner changes.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The player must be signed in with <see cref="PlayerSignIn"/>. Each command uses the player's
    /// PlayFab entity, and the PlayFab adapter uses only the entity-handle versions of the lobby functions.
    /// A command starts work and gives an operation handle. Each operation has a deadline, and the game can cancel it.
    /// PlayFab cannot cancel a lobby call. So when a create or a join ends early, by a cancel or its deadline,
    /// the PlayFab adapter leaves the lobby when PlayFab has made it. A release of a handle does not cancel its
    /// operation: the create, the join or the find goes on, as <see cref="OperationHandle.Release"/> says.
    /// </para>
    /// <para>
    /// The PlayFab adapter keeps a copy of each lobby: its information, its properties and its members.
    /// The queries read this copy, so they allocate nothing, and they copy text into buffers that the game owns.
    /// The listeners of <see cref="Listeners"/> get the changes, during the pump.
    /// Lobby names pass the game's <see cref="ILobbyNameCheck"/> before the PlayFab adapter sends or shows them.
    /// </para>
    /// <para>
    /// The PlayFab adapter owns the PlayFab Multiplayer library of the PlayFab SDK while it runs.
    /// It starts the library with the title of the player's entity, and it stops the library at shutdown.
    /// So a game must not use the SDK's <c>PlayFabMultiplayer</c> class or its <c>PlayfabMultiplayerEventProcessor</c>
    /// component itself. <see cref="Matchmaking.PlayerMatchmaking"/> shares the library.
    /// The runtime pumps the lobbies as an <see cref="IKitSubsystem"/>. Use them on the main thread only.
    /// </para>
    /// <para>
    /// A leave and an update need the entity that created or joined the lobby.
    /// So leave each lobby before the player signs out. When the player signs out while in a lobby,
    /// the PlayFab adapter stops the PlayFab Multiplayer library, and each lobby ends with
    /// <see cref="LobbyEndReason.SignedOut"/>. The other members then see the player lose the connection.
    /// </para>
    /// <para>
    /// When the platform suspends the game (<see cref="KitRuntime.Suspend"/>),
    /// the PlayFab adapter stops the PlayFab Multiplayer library at once, and each lobby ends
    /// with <see cref="LobbyEndReason.Suspended"/> in the first pump after the suspend.
    /// The next lobby command starts the library again, when the networking stack of the device is ready.
    /// </para>
    /// <para>
    /// <see cref="KitRuntime.RestartMultiplayerServices"/> also stops the library at once,
    /// and each lobby ends with <see cref="LobbyEndReason.Lost"/> in the first pump after the call.
    /// Until the restart ends, a command that must start the library returns <see cref="KitErrorCode.InvalidState"/>
    /// with a retry hint. Then the next lobby command starts the library again.
    /// </para>
    /// <para>
    /// <see cref="PrepareLibrary"/> loads the native file of the library on a background thread before the first start,
    /// so that the start does not wait for that load on the main thread. While the load runs, for at most 10 seconds,
    /// a command that must start the library returns <see cref="KitErrorCode.InvalidState"/> with a retry hint.
    /// The thread of the load is the only thread of the lobbies. It starts in <see cref="Create"/>,
    /// it waits until <see cref="PrepareLibrary"/>, and it touches no other state.
    /// </para>
    /// </remarks>
    public sealed partial class PlayerLobbies : IKitSubsystem, ISuspendableSubsystem, IMultiplayerService
    {
        /// <summary>
        /// The longest value of a property in a search filter.
        /// It is the PlayFab adapter's own rule, so that a filter needs no escaping.
        /// </summary>
        public const int MaxFilterValueLength = 64;

        /// <summary>
        /// The longest connection string that <see cref="JoinLobby"/> accepts. It is the PlayFab adapter's own limit:
        /// the SDK and the PlayFab reference give none. An invitation is data from the network, so the PlayFab adapter
        /// checks it.
        /// </summary>
        public const int MaxConnectionStringLength = 1024;

        private const string FeatureOffMessage =
            "The PlayFab adapter lobbies need KitFeatures.Lobby. Turn it on in the settings.";
        private const string CreateFailedMessage = "The PlayFab adapter could not create the lobby.";
        private const string JoinFailedMessage = "The PlayFab adapter could not join the lobby.";
        private const string SearchFailedMessage = "The PlayFab adapter could not search for lobbies.";
        private const string UpdateFailedMessage = "PlayFab did not update the lobby.";
        private const string LeaveFailedMessage =
            "The PlayFab adapter could not leave the lobby. It tries again once a second. "
                + "At shutdown, the PlayFab adapter stops the PlayFab Multiplayer library, and that removes the "
                + "player.";
        private const string SignedOutMessage =
            "The player signed out while in a lobby or a matchmaking search. "
                + "A leave needs the player's entity, so the PlayFab adapter stopped the PlayFab Multiplayer library. "
                + "The other members see the player lose the connection.";
        private const string ProcessFailedMessage =
            "The PlayFab SDK threw while it gave the lobby events, so the PlayFab adapter stopped the PlayFab "
                + "Multiplayer "
                + "library. Each lobby and search ended. The other members see the player lose the connection.";
        private const string ReadFailedMessage =
            "The PlayFab adapter could not read a lobby from the PlayFab SDK. Its copy can be old.";
        private const string LobbyTooBigMessage =
            "The lobby allows more members than LobbySettings.MaxMembers, or the PlayFab adapter could not read it. "
                + "The PlayFab adapter leaves the lobby.";
        private const string MembersFullMessage =
            "The lobby has more members than LobbySettings.MaxMembers. The PlayFab adapter does not track the new "
                + "member.";
        private const string LobbiesStillOpenMessage =
            "PlayFab did not close every lobby in time. The PlayFab adapter stopped the PlayFab Multiplayer library at "
                + "once.";
        private const string StateChangeRefusedMessage =
            "The PlayFab adapter refused a change of a lobby state. This is a bug. Refused state:";
        private const string SlotNotFreedMessage = "The PlayFab adapter could not free a lobby slot. This is a bug.";
        private const string SuspendMessage =
            "The platform suspends the game, so the PlayFab adapter stops the PlayFab Multiplayer library. "
                + "The other members see the player lose the connection.";
        private const string RestartMessage =
            "The game restarts the multiplayer services, so the PlayFab adapter stops the PlayFab Multiplayer library. "
                + "The other members see the player lose the connection.";
        private const string DeferredEndDroppedMessage =
            "The game suspended or restarted the multiplayer services again before a pump, so the PlayFab adapter "
                + "could not keep the end of a lobby for its listeners. The lobby has ended.";
        private const string FileLoadLateMessage =
            "The background load of the PlayFab Multiplayer library's file did not end within 10 seconds. "
                + "The PlayFab adapter starts the library now, and the start can wait for that load.";
        private const string FileLoadFailedMessage =
            "The PlayFab adapter could not load the PlayFab Multiplayer library's file in the background. "
                + "The start of the library loads it.";

        // E_ABORT: the lobby ended before an operation on it ended.
        private const int LobbyEndedHResult = unchecked((int)0x80004004);

        private static readonly ProfilerMarker PumpMarker = new ProfilerMarker(KitMarkerNames.Package + "Lobby.Pump");

        // The pause between two tries of a leave that PlayFab refused at once.
        private static readonly TimeSpan LeaveRetryInterval = TimeSpan.FromSeconds(1);

        private readonly PlayerSignIn _signIn;
        private readonly LobbySettings _settings;
        private readonly KitLog _log;
        private readonly IMonotonicClock _clock;
        private readonly OperationTable _operations;
        private readonly ListenerRegistry<ILobbyListener> _listeners;
        private readonly SlotAllocator _slotIds;
        private readonly LobbySlot[] _slots;
        private readonly LobbySearchResults _results;
        private readonly LobbyRequests _requests;
        private readonly MultiplayerLibrary _library;
        private readonly ConnectivityGate _connectivity;

        // The background load of the library's native file,
        // which PrepareLibrary asks for. It reports a late or failed load once.
        private readonly MultiplayerFilePreload _fileLoad;
        private bool _fileLoadReported;

        // The ends of the lobbies that the suspend step or a restart of the multiplayer services dropped.
        // Neither raises an event, so the first pump after them gives these ends.
        private readonly LobbyEndedEvent[] _deferredEnds;
        private int _deferredEndCount;
        private bool _deferringEnds;

        // A restart of the multiplayer services keeps the library stopped
        // from its start to its end, and this is the result of its stop.
        private bool _restartHold;
        private KitResult _restartResult;

        private ServiceState _state;

        // The one search that runs in the SDK. The SDK reports the end of a search without a way to tell
        // searches apart, so the PlayFab adapter runs one search at a time: a find, or the search of a join code.
        private SearchUse _search;
        private OperationHandle _findOperation;
        private SlotId _codeJoinSlot;

        // The entity whose title the Multiplayer library serves. The PlayFab adapter reads the title again only for a
        // new entity. Every lobby and search uses this entity, so CheckSignedOut ends them all when the player signs
        // out.
        private PF.PFEntity _libraryEntity;

        // Creation is the warm-up of the lobbies: they allocate their pools, their copies and the SDK's request objects
        // here. Every size comes from the lobby settings, so the lobbies never use the pool sizes of other features.
        private PlayerLobbies(
            KitRuntime runtime,
            PlayerSignIn signIn,
            LobbySettings settings,
            ILobbyNameCheck nameCheck)
        {
            _signIn = signIn;
            _settings = settings;
            _log = runtime.Log;
            _clock = runtime.Clock;
            _operations = new OperationTable(settings.MaxOperations);
            _listeners = new ListenerRegistry<ILobbyListener>(settings.MaxListeners, _log);
            _slotIds = new SlotAllocator(settings.MaxLobbies);
            _slots = new LobbySlot[settings.MaxLobbies];
            for (int index = 0; index < _slots.Length; index++)
            {
                _slots[index] = new LobbySlot(settings.MaxMembers, settings.JoinCodeKey);
            }

            _results = new LobbySearchResults(settings.MaxSearchResults, settings.JoinCodeKey);
            _requests =
                new LobbyRequests(settings, nameCheck is null ? null : new GuardedLobbyNameCheck(nameCheck, _log));
            _library = new MultiplayerLibrary(_log, new SdkEvents(this));
            _connectivity = runtime.Connectivity;
            _deferredEnds = new LobbyEndedEvent[settings.MaxLobbies];
            _fileLoad = new MultiplayerFilePreload();
        }

        private enum ServiceState
        {
            Running = 0,
            ShuttingDown = 1,
            ShutDown = 2,
        }

        private enum SearchUse
        {
            None = 0,
            Find = 1,
            JoinWithCode = 2,

            // The shutdown began while the search ran. The PlayFab adapter drops its answer when it comes.
            Dropped = 3,
        }

        /// <summary>
        /// Gets the listeners of lobby events. Add each listener once, for example at start-up.
        /// </summary>
        public IListenerRegistry<ILobbyListener> Listeners
        {
            [HotPath]
            get => _listeners;
        }

        /// <summary>
        /// Gets the number of lobbies of the local player:
        /// the lobbies that the PlayFab adapter creates, joins, has joined or leaves.
        /// </summary>
        public int LobbyCount
        {
            [HotPath]
            get => _slotIds.Count;
        }

        /// <summary>
        /// Gets the number of lobbies that the last successful search found and kept,
        /// from 0 to <see cref="LobbySettings.MaxSearchResults"/>.
        /// </summary>
        public int SearchResultCount
        {
            [HotPath]
            get => _results.Count;
        }

        /// <summary>
        /// Gets a value that is true while a search runs:
        /// a find, or the search of a join code. One search runs at a time.
        /// </summary>
        public bool IsSearching
        {
            [HotPath]
            get => _search != SearchUse.None;
        }

        /// <summary>
        /// Gets a value that is true while the load that <see cref="PrepareLibrary"/> asked for runs,
        /// for at most 10 seconds. While it is true, a command that must start the PlayFab
        /// Multiplayer library returns <see cref="KitErrorCode.InvalidState"/> with a retry hint.
        /// </summary>
        public bool IsPreparingLibrary
        {
            [HotPath]
            get => _fileLoad.IsLoading(_clock.Now);
        }

        /// <inheritdoc/>
        /// <remarks>
        /// It becomes true when every lobby has ended and the PlayFab adapter has stopped the PlayFab Multiplayer
        /// library. The library calls no managed code from native code, so no callback can reach the PlayFab adapter
        /// after that.
        /// </remarks>
        public bool IsShutDown => _state == ServiceState.ShutDown;

        // The PlayFab Multiplayer library, which PlayerMatchmaking shares.
        internal MultiplayerLibrary Library => _library;

        // The sign-in of the local player, whose entity every lobby and ticket uses.
        internal PlayerSignIn SignIn => _signIn;

        // The largest number of members that the PlayFab adapter tracks in a lobby, so also in the lobby of a match.
        internal int MaxLobbyMembers => _settings.MaxMembers;

        /// <summary>
        /// Creates the lobbies of the local player, and adds them to the runtime as a subsystem.
        /// </summary>
        /// <param name="runtime">The running runtime.</param>
        /// <param name="signIn">The sign-in of the local player.
        /// Create it before the lobbies, so that it shuts down after them.</param>
        /// <param name="settings">The sizes, the time limit and the search keys of the lobbies.</param>
        /// <param name="nameCheck">The game's check of lobby names.
        /// It is needed when <see cref="LobbySettings.NameKey"/> is set. Otherwise it may be null.</param>
        /// <param name="lobbies">The lobbies, or null when the creation failed.</param>
        /// <returns>
        /// Success. <see cref="KitErrorCode.InvalidArgument"/> for a null runtime,
        /// sign-in or settings, or for a null name check when the settings have a name key.
        /// <see cref="KitErrorCode.ShutDown"/> after the shutdown of the runtime has begun.
        /// <see cref="KitErrorCode.FeatureUnavailable"/> when the settings turn <see cref="KitFeatures.Lobby"/> off.
        /// <see cref="KitErrorCode.PoolFull"/> when the runtime has no room for another subsystem.
        /// </returns>
        /// <remarks>
        /// Create the lobbies after the sign-in. The runtime shuts the subsystems down in reverse order,
        /// so the lobbies leave and stop the PlayFab Multiplayer library before the sign-in closes the player's entity.
        /// The lobbies allocate their pools here, so create them at start-up. The PlayFab Multiplayer
        /// library starts later, with the first command that needs it. The lobbies also start the thread
        /// of <see cref="PrepareLibrary"/> here. It waits, with no work, until that call or the shutdown.
        /// </remarks>
        public static KitResult Create(
            KitRuntime runtime,
            PlayerSignIn signIn,
            LobbySettings settings,
            ILobbyNameCheck nameCheck,
            out PlayerLobbies lobbies)
        {
            lobbies = null;
            if (runtime is null
                || signIn is null
                || settings is null
                || (settings.NameKey != null && nameCheck is null))
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (runtime.State != KitRuntimeState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (!runtime.Configuration.IsEnabled(KitFeatures.Lobby))
            {
                runtime.Log.Write(LogLevel.Error, FeatureOffMessage);
                return KitResult.Failure(KitErrorCode.FeatureUnavailable);
            }

            var created = new PlayerLobbies(runtime, signIn, settings, nameCheck);
            KitResult added = runtime.AddSubsystem(created);
            if (added.Failed)
            {
                return added;
            }

            // The thread of the file load starts now, at start-up,
            // and waits for PrepareLibrary, so that call starts no thread.
            created._fileLoad.Start();
            lobbies = created;
            return KitResult.Success;
        }

        /// <summary>
        /// Loads the native file of the PlayFab Multiplayer library on a background thread, once,
        /// so that the first command that starts the library does not wait for that load on the main thread.
        /// </summary>
        /// <returns>
        /// Success, also when an earlier call asked for the load already.
        /// <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// </returns>
        /// <remarks>
        /// <para>
        /// On a PC, the first load of that file could wait in the kernel for about 3 seconds,
        /// and the start of the library then froze a frame. Call this method when your game waits for the player,
        /// for example when its main menu shows the first time. The load starts nothing in the library
        /// and sends nothing. Later calls do nothing, so you can call it each time the menu shows.
        /// </para>
        /// <para>
        /// While the load runs, a command that must start the library returns <see cref="KitErrorCode.InvalidState"/>
        /// with a retry hint, for at most 10 seconds (<see cref="IsPreparingLibrary"/>).
        /// Try the command again in a later frame. After 10 seconds, the command goes on,
        /// and its start of the library can wait for the load. A command whose library runs already never waits.
        /// </para>
        /// <para>
        /// The thread of the load starts in <see cref="Create"/> and waits there,
        /// because a thread start near the first main menu could also wait in the kernel.
        /// So this method starts no thread and allocates nothing. The shutdown ends a thread that still waits.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult PrepareLibrary()
        {
            if (_state != ServiceState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            _fileLoad.Ask(_clock.Now);
            return KitResult.Success;
        }

        /// <summary>
        /// Gets the state of a lobby.
        /// </summary>
        /// <param name="lobby">The handle of the lobby.</param>
        /// <returns>
        /// The state, or <see cref="LobbyState.None"/> when the handle is not valid or its lobby has ended.
        /// </returns>
        [HotPath]
        public LobbyState GetState(LobbyHandle lobby) => TryGetSlot(lobby, out LobbySlot slot)
            ? slot.State
            : LobbyState.None;

        // Stops the PlayFab Multiplayer library at once, for PlayerMatchmaking: after the SDK threw while it gave the
        // matchmaking events, or when the game restarts the library because PlayFab did not end a stopped ticket.
        // Every lobby and ticket ends, as at a sign-out, and the next command starts the library again.
        // Success when the library no longer runs, or the failure of its stop.
        // InvalidState with a retry hint inside the SDK's events, where the library must not stop.
        [HotPath]
        internal KitResult StopLibrary(KitResult runningEnd)
        {
            KitResult allowed = CheckCanStopLibrary();
            return allowed.Failed ? allowed : AbandonLibrary(runningEnd);
        }

        // The restart of the multiplayer services may stop the library only outside the SDK's events
        // and outside the lobbies' own events, which a lobby command can raise outside the pump.
        [HotPath]
        KitResult IMultiplayerService.CheckRestart()
        {
            KitResult allowed = CheckCanStopLibrary();
            if (allowed.Succeeded && _listeners.IsRaising)
            {
                allowed = KitResult.Failure(KitErrorCode.InvalidState, 0, retryMayHelp: true);
            }

            return allowed;
        }

        // Stops the library at once through StopLibrary, and keeps it stopped until the restart ends.
        // The stop removes the player from every lobby, and the listeners
        // get the ends in the first pump after the call, as after a suspend.
        [HotPath]
        void IMultiplayerService.BeginRestart()
        {
            _restartHold = true;
            if (_library.IsStarted)
            {
                _log.Write(LogLevel.Info, RestartMessage);
            }

            _deferringEnds = true;
            try
            {
                _restartResult = StopLibrary(KitResult.Failure(KitErrorCode.Canceled));
            }
            finally
            {
                _deferringEnds = false;
            }
        }

        // The library stopped in BeginRestart, so a stop at the time limit has nothing left to do.
        [HotPath]
        void IMultiplayerService.StopNow()
        {
        }

        // The stop returned in BeginRestart.
        [HotPath]
        bool IMultiplayerService.TryGetRestartResult(out KitResult result)
        {
            result = _restartResult;
            return _restartHold;
        }

        [HotPath]
        void IMultiplayerService.EndRestart()
        {
            _restartHold = false;
            _restartResult = KitResult.Success;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// It ends the operations whose deadline passed, and it lets the SDK give the state changes of the PlayFab
        /// Multiplayer library. The PlayFab adapter updates its copies of the lobbies and gives the events to the
        /// listeners here. It also tries again each leave that PlayFab refused at once, once a second. In the first
        /// pump after a suspend or a restart of the multiplayer services, it first gives the ends of the lobbies that
        /// they ended.
        /// </remarks>
        [HotPath]
        public void Pump(MonotonicTime now)
        {
            if (_state == ServiceState.ShutDown)
            {
                return;
            }

            PumpMarker.Begin();
            try
            {
                _operations.ExpireDeadlines(now);
                RaiseDeferredEnds();
                CheckEndedStarts();
                ProcessLibrary();
                CheckSignedOut();
                if (_state == ServiceState.Running)
                {
                    RetryLeaves(now);
                }
                else if (_state == ServiceState.ShuttingDown)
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
        /// The running operations end with <see cref="KitErrorCode.ShutDown"/>, and the listeners get no more events.
        /// The local player leaves each lobby. When every lobby has ended, the PlayFab adapter stops the PlayFab
        /// Multiplayer library. When a leave fails, that lobby ends at once, because the stop of the
        /// library removes the player from it. When the game's name check threw more than one exception,
        /// the end of the shutdown logs the number of the exceptions after the first.
        /// </remarks>
        public void BeginShutdown()
        {
            if (_state != ServiceState.Running)
            {
                return;
            }

            _state = ServiceState.ShuttingDown;
            _fileLoad.Stop();
            _operations.Close();
            _listeners.Close();
            if (_search != SearchUse.None)
            {
                _search = SearchUse.Dropped;
                _findOperation = default;
            }

            KitResult shutDown = KitResult.Failure(KitErrorCode.ShutDown);
            for (int index = 0; index < _slots.Length; index++)
            {
                LobbySlot slot = _slots[index];
                if (slot.State == LobbyState.None)
                {
                    continue;
                }

                WantLeave(slot, LobbyEndReason.Left);
                slot.EndStart();
                if (slot.Lobby == null)
                {
                    EndLobby(slot, shutDown);
                }
                else if (slot.StartReported)
                {
                    LeaveNow(slot);
                }
            }

            FinishShutdownWhenIdle();
        }

        /// <inheritdoc/>
        /// <remarks>
        /// The PlayFab adapter stops the PlayFab Multiplayer library at once.
        /// The library reclaims every lobby, and the other members see the local player lose its connection.
        /// The library calls no managed code from native code, so <see cref="IsShutDown"/> is true at once.
        /// </remarks>
        public void ForceShutdown()
        {
            if (_state == ServiceState.ShutDown)
            {
                return;
            }

            _fileLoad.Stop();
            if (_state == ServiceState.Running)
            {
                _operations.Close();
                _listeners.Close();
            }

            if (_slotIds.Count > 0)
            {
                _log.Write(LogLevel.Warning, LobbiesStillOpenMessage, _slotIds.Count);
            }

            _ = _library.Stop(KitResult.Failure(KitErrorCode.ShutDown));
            for (int index = 0; index < _slots.Length; index++)
            {
                if (_slots[index].State != LobbyState.None)
                {
                    FreeSlot(_slots[index]);
                }
            }

            _search = SearchUse.None;
            _findOperation = default;
            _codeJoinSlot = default;
            _libraryEntity = null;
            _results.Clear();
            _state = ServiceState.ShutDown;
            _requests.ReportRepeatedNameCheckThrows();
        }

        /// <inheritdoc/>
        /// <remarks>
        /// When the PlayFab Multiplayer library runs, the PlayFab adapter stops it at once, without a leave, as the
        /// PlayFab SDK asks for the GDK (<c>APIs/PlayFabMultiplayer/PlayFabMultiplayer.cs</c>, lines 1162-1166, in the
        /// SDK). The stop removes the local player from each lobby, and the other members see the player lose the
        /// connection. Each running create, join, update and find ends with <see cref="KitErrorCode.Canceled"/> at
        /// once, and each running leave succeeds. The first pump after the suspend gives
        /// <see cref="ILobbyListener.OnLobbyEnded"/> for each lobby, with <see cref="LobbyEndReason.Suspended"/>,
        /// or with the reason of a leave that the game asked for first. The next lobby command starts the
        /// library again, when the connectivity gate does not say that the networking stack is not ready.
        /// </remarks>
        [HotPath]
        public void Suspend()
        {
            if (_state != ServiceState.Running || !_library.IsStarted)
            {
                return;
            }

            _log.Write(LogLevel.Info, SuspendMessage);
            for (int index = 0; index < _slots.Length; index++)
            {
                if (_slots[index].State != LobbyState.None)
                {
                    _slots[index].MarkSuspended();
                }
            }

            _deferringEnds = true;
            try
            {
                _ = AbandonLibrary(KitResult.Failure(KitErrorCode.Canceled));
            }
            finally
            {
                _deferringEnds = false;
            }
        }
    }
}
