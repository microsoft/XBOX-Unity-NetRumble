// The PlayFab adapter's Party network: one network at a time for the local player, its remote players and its messages.
// It reads Party's state changes from the Party owner, after the owner and before the chat,
// and it ends each network with one reason. It watches the connection with the runtime's
// connectivity gate, and it drops its network when the platform suspends the game.

using System;
using System.Runtime.InteropServices;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;
using Unity.Profiling;

namespace NetRumble.Adapters.PlayFab.Networking
{
    /// <summary>
    /// The Party network of the local player. It creates or joins one network at a time, sends and receives
    /// the game's messages, and tells the game when players join and leave, and why the network ended.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The network builds on the <see cref="PartyOwner"/>, which owns Party.
    /// Add the local player to the owner first: a create or a join needs the state
    /// <see cref="PartyOwnerState.LocalPlayerReady"/>, so that the player's chat can join the same network.
    /// The owner gives Party's state changes to the network after its own handling, and before the chat.
    /// </para>
    /// <para>
    /// One player creates a network and shares its <see cref="Descriptor"/>, for example in a lobby property. The other
    /// players join with that descriptor. All players give the same invitation ID, which the creator chose. All traffic
    /// goes through the relay servers of PlayFab Party: the network allows no direct connection between devices.
    /// </para>
    /// <para>
    /// The game sends bytes with <see cref="SendToAll"/> and <see cref="SendTo"/>,
    /// with best-effort or reliable delivery (<see cref="PartyMessageDelivery"/>).
    /// Each message that arrives goes to the game's <see cref="IPartyMessageReceiver"/> during the pump,
    /// with the sender that Party authenticated. The PlayFab adapter sends its own messages in the same network,
    /// such as the claim of the local player's Xbox user ID that the chat rules check. The game never sees them.
    /// </para>
    /// <para>
    /// The network watches the connection. It ends with one <see cref="NetworkEndReason"/>
    /// when Party loses the network, when the connectivity gate says "offline" for longer than
    /// <see cref="PartyNetworkSettings.OfflineGracePeriod"/>, when the platform suspends the game, and when a
    /// reliable message cannot reach the game. <see cref="IPartyNetworkListener.OnNetworkEnded"/> gives the reason.
    /// </para>
    /// <para>
    /// The network makes its tables and its buffers when it is created. After that, a send, a received message,
    /// and a player who joins or leaves make no garbage in the PlayFab adapter's own code. The runtime pumps the
    /// network as an <see cref="IKitSubsystem"/>, after the Party owner. Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed partial class PartyNetwork : IKitSubsystem, ISuspendableSubsystem, IPartyPeerSender
    {
        /// <summary>
        /// The largest number of characters in an invitation ID.
        /// </summary>
        /// <remarks>
        /// It is Party's limit, <c>c_maxInvitationIdentifierStringLength</c> in the GDK header <c>Party.h</c>.
        /// </remarks>
        public const int MaxInvitationIdLength = PartyConstants.c_maxInvitationIdentifierStringLength;

        /// <summary>
        /// The peer ID of no player, for example the value of
        /// <see cref="LocalPeerId"/> before the network is connected.
        /// </summary>
        public const int NoPeerId = -1;

        // The number of tags. A tag is the custom context of one network, and the async identifier of its create.
        // A tag stays busy while Party has not reported the end of its create,
        // also after its network ended, because Party reports the end of every create that it accepted.
        // So a late report of an old create never matches a newer network. When every tag is busy,
        // a create or a join returns PoolFull until Party reports one of those creates.
        private const int TagCount = 4;

        private const string NetworkOffMessage =
            "The PlayFab adapter's Party network needs KitFeatures.PartyNetwork. Turn it on in the settings.";
        private const string StartStepFailedMessage =
            "Party could not create, connect or authenticate in a network. The PlayFab adapter leaves the network.";
        private const string StartAbandonedMessage =
            "Party refused a step of a create or a join. The PlayFab adapter left the network at once.";
        private const string LeaveFailedMessage =
            "Party could not start to leave a network. The PlayFab adapter ends the network in the next pump.";
        private const string LeaveTimedOutMessage =
            "Party did not end a network within PartyNetworkSettings.OperationTimeout after the leave. "
                + "The PlayFab adapter forgets the network.";
        private const string NetworkLostMessage = "Party destroyed a network that the local player had not left.";
        private const string LocalEndpointLostMessage =
            "Party destroyed the local endpoint of a network. The PlayFab adapter leaves the network.";
        private const string LocalPlayerRemovedMessage =
            "Party removed the local player from a network. The network ends.";
        private const string SessionEndedMessage =
            "The Party owner ended the session of the local player, so the network ends without a call to Party.";
        private const string OwnerRemovesPlayerMessage =
            "The Party owner removes the local player, so the PlayFab adapter leaves the Party network.";
        private const string RemoteEndpointUnreadableMessage =
            "The PlayFab adapter could not read a remote endpoint of a network. It does not track that player.";
        private const string RemotePlayersFullMessage =
            "A player joined a network, but the PlayFab adapter tracks PartyNetworkSettings.MaxPlayers players "
                + "already. It does not track that player.";
        private const string UnknownSenderMessage = "A message arrived from a player whom the PlayFab adapter does not "
            + "track.";
        private const string MessageSizeMessage =
            "A message arrived that is empty or larger than PartyNetworkSettings.MaxMessageBytes.";
        private const string UnreadableMessage = "A message arrived that the PlayFab adapter cannot read.";
        private const string MessageRefusedMessage = "The game's message receiver refused a message.";
        private const string ReliableRefusedMessage =
            "The message was reliable, so the PlayFab adapter leaves the network with the reason "
                + "ReliableMessageRefused.";
        private const string FirstDropMessage =
            "The PlayFab adapter dropped a best-effort message. "
                + "It counts each drop in PartyNetwork.DroppedMessageCount, and it logs only the first drop of each "
                + "network.";
        private const string DropCountMessage =
            "The number of best-effort messages that the PlayFab adapter dropped in the network that ended:";
        private const string ReceiverThrewMessage =
            "The game's message receiver threw an exception. "
                + "The PlayFab adapter handles the message as refused, and it logs the number of later exceptions at "
                + "shutdown.";
        private const string ReceiverThrewAgainMessage =
            "The game's message receiver threw more exceptions. Their number:";
        private const string ClaimUnreadableMessage = "The PlayFab adapter dropped an Xbox user ID claim that it "
            + "cannot read.";
        private const string ClaimFailedMessage =
            "Party could not send the Xbox user ID claim of the local player. "
            + "The PlayFab adapter tries again in the next pump.";
        private const string DescriptorUnreadableMessage =
            "The PlayFab adapter could not read the new descriptor of a network. "
                + "A player who joins with the old descriptor may fail.";
        private const string CreatedDescriptorUnreadableMessage =
            "The PlayFab adapter could not read the descriptor of the network that it created, so no other player "
                + "could join. The PlayFab adapter leaves the network.";
        private const string ContextFailedMessage = "Party could not clear the custom context of a network.";
        private const string OfflineMessage =
            "The connectivity gate says that the device is offline. "
                + "The PlayFab adapter leaves the network if the device stays offline for "
                + "PartyNetworkSettings.OfflineGracePeriod.";
        private const string OnlineAgainMessage =
            "The connectivity gate says that the device is online again. The network goes on.";
        private const string ConnectivityLostMessage =
            "The device stayed offline for PartyNetworkSettings.OfflineGracePeriod, so the PlayFab adapter leaves the "
                + "network.";
        private const string SuspendMessage =
            "The platform suspends the game, so the PlayFab adapter leaves the Party network.";
        private const string NetworkEndedMessage = "A Party network ended. The number of the NetworkEndReason:";
        private const string ForcedMessage =
            "The Party network shut down before Party ended its network. The PlayFab adapter forgets the network.";
        private const string StateChangeRefusedMessage =
            "The PlayFab adapter refused a change of the Party network state. This is a bug. Refused state:";

        private static readonly ProfilerMarker PumpMarker =
            new ProfilerMarker(KitMarkerNames.Package + "Party.Network.Pump");

        // How often the network reads the connectivity gate while it is in a network.
        // The gate's read makes garbage in Unity's GDK package.
        private static readonly TimeSpan ConnectivityCheckInterval = TimeSpan.FromSeconds(1);

        private readonly PartyOwner _owner;
        private readonly PartyNetworkSettings _settings;
        private readonly IPartyMessageReceiver _receiver;
        private readonly ConnectivityGate _connectivityGate;
        private readonly KitLog _log;
        private readonly IMonotonicClock _clock;
        private readonly OperationTable _operations;
        private readonly ListenerRegistry<IPartyNetworkListener> _listeners;
        private readonly StateMachine<PartyNetworkState> _state;
        private readonly StateChangeReader _stateChanges;
        private readonly RemoteNetworkPlayers _players;
        private readonly FirstExceptionLog _receiverThrows;
        private readonly NetworkTag[] _tags;

        // Party's settings objects, made once and reused. The SDK copies them during each call.
        private readonly PARTY_NETWORK_CONFIGURATION _networkConfiguration;
        private readonly PARTY_INVITATION_CONFIGURATION _invitation;
        private readonly PARTY_SEND_MESSAGE_QUEUING_CONFIGURATION _queuing;

        // The send buffer stays pinned from creation to shutdown, so that each send gives Party its
        // address with no garbage. Each message starts with the frame header (NetworkMessageFrame).
        // The receive buffer takes a copy of each received message.
        private readonly byte[] _sendBuffer;
        private readonly byte[] _receiveBuffer;
        private GCHandle _sendBufferPin;
        private IntPtr _sendBufferAddress;

        // The network of the session, or null. The tag is its custom context, and the async identifier of its create.
        private PARTY_NETWORK_HANDLE _network;
        private NetworkTag _tag;

        // The local user of the Party owner when the network started.
        // When the owner has another one, or none, the session has ended.
        private PARTY_LOCAL_USER_HANDLE _sessionLocalUser;
        private PARTY_ENDPOINT_HANDLE _localEndpoint;
        private NetworkDescriptor _descriptor;
        private int _localPeerId = NoPeerId;

        private OperationHandle _startOperation;
        private OperationHandle _leaveOperation;

        // The end of the network: the first reason wins. The leave runs until Party destroys the network
        // or the deadline passes. When the network ends at the next pump on purpose (DropNetwork),
        // or because Party refused the leave, the deadline is now, and no time-out is logged.
        private bool _endChosen;
        private NetworkEndReason _endReason;
        private bool _hasPartyEndFailure;
        private KitResult _partyEndFailure;
        private MonotonicTime _leaveDeadline;
        private bool _endsAtNextPump;
        private bool _shuttingDown;

        // The connectivity of the device while the network is in a network, and the start of the offline time.
        private ConnectivityStatus _connectivity;
        private bool _offline;
        private MonotonicTime _offlineSince;
        private MonotonicTime _nextConnectivityCheck;

        private long _droppedMessages;
        private long _droppedAtStart;
        private bool _dropLogged;
        private bool _claimFailureLogged;

        // Creation is the warm-up of the network: it allocates its tables,
        // its buffers and Party's settings objects here.
        private PartyNetwork(
            KitRuntime runtime,
            PartyOwner owner,
            PartyNetworkSettings settings,
            IPartyMessageReceiver receiver)
        {
            _owner = owner;
            _settings = settings;
            _receiver = receiver;
            _connectivityGate = runtime.Connectivity;
            _log = runtime.Log;
            _clock = runtime.Clock;
            _operations = new OperationTable(settings.MaxOperations);
            _listeners = new ListenerRegistry<IPartyNetworkListener>(settings.MaxListeners, _log);
            _state = CreateStateMachine();
            _stateChanges = new StateChangeReader(this);
            _players = new RemoteNetworkPlayers(settings.MaxPlayers - 1);
            _receiverThrows = new FirstExceptionLog(_log);
            _tags = new NetworkTag[TagCount];
            for (int index = 0; index < TagCount; index++)
            {
                _tags[index] = new NetworkTag();
            }

            // Each player has one device with one endpoint.
            // Direct peer connections stay off, so all traffic goes through the relay.
            _networkConfiguration = new PARTY_NETWORK_CONFIGURATION
            {
                MaxUserCount = (uint)settings.MaxPlayers,
                MaxDeviceCount = (uint)settings.MaxPlayers,
                MaxUsersPerDeviceCount = 1,
                MaxDevicesPerUserCount = 1,
                MaxEndpointsPerDeviceCount = 1,
                DirectPeerConnectivityOptions =
                    PARTY_DIRECT_PEER_CONNECTIVITY_OPTIONS.PARTY_DIRECT_PEER_CONNECTIVITY_OPTIONS_NONE,
            };

            // Party asks for this revocability when the creator gives
            // the initial invitation (Party.h, CreateNewNetwork).
            _invitation = new PARTY_INVITATION_CONFIGURATION
            {
                Revocability = PARTY_INVITATION_REVOCABILITY.PARTY_INVITATION_REVOCABILITY_ANYONE,
            };

            // The default values are the defaults of Party's C API:
            // the default priority, and no time limit in the queue.
            _queuing = new PARTY_SEND_MESSAGE_QUEUING_CONFIGURATION();
            int bufferBytes = Math.Max(
                NetworkMessageFrame.HeaderBytes + settings.MaxMessageBytes,
                NetworkMessageFrame.XboxIdClaimBytes);
            _sendBuffer = new byte[bufferBytes];
            _receiveBuffer = new byte[bufferBytes];
            _sendBufferPin = GCHandle.Alloc(_sendBuffer, GCHandleType.Pinned);
            _sendBufferAddress = _sendBufferPin.AddrOfPinnedObject();
        }

        /// <summary>
        /// Gets the current state.
        /// </summary>
        public PartyNetworkState State
        {
            [HotPath]
            get => _state.Current;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// It becomes true when Party has ended the network after
        /// <see cref="BeginShutdown"/>, or at once when no network runs.
        /// </remarks>
        public bool IsShutDown => _state.Current == PartyNetworkState.ShutDown;

        /// <summary>
        /// Gets the registry of the network's listeners. Add each listener once, for example at start-up.
        /// </summary>
        /// <remarks>
        /// <see cref="PartyNetworkSettings.MaxListeners"/> limits the number of listeners.
        /// </remarks>
        public IListenerRegistry<IPartyNetworkListener> Listeners => _listeners;

        /// <summary>
        /// Gets the descriptor of the network, which the other players need to join it.
        /// It is empty when no network runs, and while a network that the local player creates is not connected yet.
        /// </summary>
        /// <remarks>
        /// After <see cref="CreateNetwork"/>, share the descriptor when the create has succeeded and
        /// the state is <see cref="PartyNetworkState.Connected"/>, for example in a lobby property.
        /// When Party moves the network to another server, the descriptor changes,
        /// and <see cref="IPartyNetworkListener.OnDescriptorChanged"/> tells the game. Each read gives a copy.
        /// </remarks>
        public NetworkDescriptor Descriptor
        {
            [HotPath]
            get => _descriptor;
        }

        /// <summary>
        /// Gets the peer ID of the local player in the network, or <see cref="NoPeerId"/>
        /// before the state is <see cref="PartyNetworkState.Connected"/>.
        /// </summary>
        /// <remarks>
        /// Party gives each player of a network a peer ID that is the same on every device.
        /// A peer ID belongs to one network only.
        /// </remarks>
        public int LocalPeerId
        {
            [HotPath]
            get => _localPeerId;
        }

        /// <summary>
        /// Gets the number of remote players while the state is <see cref="PartyNetworkState.Connected"/>,
        /// and 0 in the other states. <see cref="GetRemotePlayer"/> reads each one.
        /// </summary>
        /// <remarks>
        /// The order of the players changes when a player leaves.
        /// <see cref="PartyNetworkSettings.MaxPlayers"/> limits the number.
        /// </remarks>
        public int RemotePlayerCount
        {
            [HotPath]
            get => _state.Current == PartyNetworkState.Connected ? _players.Count : 0;
        }

        /// <summary>
        /// Gets the last answer of the connectivity gate while the local player
        /// is in a network, or <see cref="ConnectivityStatus.Unknown"/>.
        /// </summary>
        /// <remarks>
        /// While a network runs, the network reads the gate once a second. When the answer is offline, the grace period
        /// <see cref="PartyNetworkSettings.OfflineGracePeriod"/> runs.
        /// </remarks>
        public ConnectivityStatus Connectivity
        {
            [HotPath]
            get => _connectivity;
        }

        /// <summary>
        /// Gets the number of best-effort messages that the PlayFab adapter dropped since the network was created.
        /// </summary>
        /// <remarks>
        /// The PlayFab adapter drops a best-effort message when the game's <see cref="IPartyMessageReceiver"/>
        /// refuses it or throws, when it is larger than <see cref="PartyNetworkSettings.MaxMessageBytes"/>,
        /// and when its sender is a player that the PlayFab adapter does not track.
        /// </remarks>
        public long DroppedMessageCount
        {
            [HotPath]
            get => _droppedMessages;
        }

        /// <summary>
        /// Creates the network feature, and adds it to the runtime as a subsystem.
        /// </summary>
        /// <param name="runtime">The running runtime.</param>
        /// <param name="partyOwner">The Party owner.
        /// Add it to the runtime before the network, because the network uses it.</param>
        /// <param name="settings">The settings. Give every player of a game the same settings.</param>
        /// <param name="receiver">The game's receiver of the messages. The network keeps it.</param>
        /// <param name="network">The network feature, or null when the creation failed.</param>
        /// <returns>
        /// Success. <see cref="KitErrorCode.InvalidArgument"/> for a null argument.
        /// <see cref="KitErrorCode.ShutDown"/> after the shutdown of the runtime or of the Party owner has begun.
        /// <see cref="KitErrorCode.FeatureUnavailable"/> when the settings turn <see cref="KitFeatures.PartyNetwork"/>
        /// off. <see cref="KitErrorCode.AlreadyExists"/> when the Party owner has a network feature already.
        /// <see cref="KitErrorCode.PoolFull"/> when the runtime has no room for another subsystem.
        /// </returns>
        /// <remarks>
        /// The network allocates its tables and its buffers here, so create it at start-up.
        /// The runtime shuts the network down before the Party owner.
        /// </remarks>
        public static KitResult Create(
            KitRuntime runtime,
            PartyOwner partyOwner,
            PartyNetworkSettings settings,
            IPartyMessageReceiver receiver,
            out PartyNetwork network)
        {
            network = null;
            if (runtime is null || partyOwner is null || settings is null || receiver is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (runtime.State != KitRuntimeState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (!runtime.Configuration.IsEnabled(KitFeatures.PartyNetwork))
            {
                runtime.Log.Write(LogLevel.Error, NetworkOffMessage);
                return KitResult.Failure(KitErrorCode.FeatureUnavailable);
            }

            var created = new PartyNetwork(runtime, partyOwner, settings, receiver);
            KitResult attached = partyOwner.AttachNetwork(created._stateChanges);
            if (attached.Failed)
            {
                created.FreeSendBuffer();
                return attached;
            }

            KitResult added = runtime.AddSubsystem(created);
            if (added.Failed)
            {
                partyOwner.DetachNetwork(created._stateChanges);
                created.FreeSendBuffer();
                return added;
            }

            network = created;
            return KitResult.Success;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// It ends the operations whose deadline passed, ends a create or a join that the game canceled,
        /// leaves when the Party owner removes the local player, follows the session of the Party owner, ends a
        /// leave that Party did not finish in time, checks the connectivity gate once a second while a network runs,
        /// and sends the local player's Xbox user ID claim to each new player. Party's state changes come through
        /// the Party owner's pump, which runs first. So the network also does the first five steps before it reads
        /// each state change: a deadline, a cancel or a removal always counts before a later answer of Party.
        /// </remarks>
        [HotPath]
        public void Pump(MonotonicTime now)
        {
            if (_state.Current == PartyNetworkState.ShutDown)
            {
                return;
            }

            PumpMarker.Begin();
            try
            {
                ApplyPendingEnds(now);
                CheckConnectivity(now);
                SendPendingClaims();
            }
            finally
            {
                PumpMarker.End();
            }
        }

        /// <inheritdoc/>
        /// <remarks>
        /// The network ends its running operations with <see cref="KitErrorCode.ShutDown"/>,
        /// closes its listener registry, and leaves its network. It is shut down when Party has ended the network,
        /// or when the leave's time limit passes. When the game's message receiver threw more
        /// than one exception, the network logs the number of the exceptions after the first.
        /// </remarks>
        public void BeginShutdown()
        {
            if (_shuttingDown || _state.Current == PartyNetworkState.ShutDown)
            {
                return;
            }

            _shuttingDown = true;
            _operations.Close();
            _listeners.Close();
            _receiverThrows.ReportRepeated(ReceiverThrewAgainMessage);
            if (_network is null)
            {
                FinishShutdown();
                return;
            }

            StartLeave(NetworkEndReason.Left, KitResult.Failure(KitErrorCode.ShutDown));
        }

        /// <inheritdoc/>
        /// <remarks>
        /// The network forgets its network at once.
        /// The Party owner shuts down after it, and Party's cleanup reclaims the network.
        /// </remarks>
        public void ForceShutdown()
        {
            if (_state.Current == PartyNetworkState.ShutDown)
            {
                return;
            }

            if (!_shuttingDown)
            {
                _shuttingDown = true;
                _operations.Close();
                _listeners.Close();
                _receiverThrows.ReportRepeated(ReceiverThrewAgainMessage);
            }

            if (_network is not null)
            {
                _log.Write(LogLevel.Warning, ForcedMessage);
                if (IsSessionAlive())
                {
                    ClearTag();
                }

                ForgetNetwork();
            }

            FinishShutdown();
        }

        /// <inheritdoc/>
        /// <remarks>
        /// While a create, a join, a network or a leave runs, the network starts to leave, with the reason
        /// <see cref="NetworkEndReason.Suspended"/> when no other reason came first, and it waits for nothing. A cancel
        /// or the deadline of the create or the join is such a reason, also when no pump has run since. A running
        /// create or join ends with <see cref="KitErrorCode.Canceled"/>. The first pump after the suspend ends the
        /// network without a wait for Party, and the listeners get <see cref="IPartyNetworkListener.OnNetworkEnded"/>.
        /// The state is <see cref="PartyNetworkState.NoNetwork"/> then.
        /// </remarks>
        [HotPath]
        public void Suspend()
        {
            PartyNetworkState state = _state.Current;
            if (state == PartyNetworkState.NoNetwork || state == PartyNetworkState.ShutDown)
            {
                return;
            }

            // A cancel or a deadline that ended the create or the join before the suspend keeps its reason.
            ApplyEndedStart(_clock.Now);
            _log.Write(LogLevel.Info, SuspendMessage);
            DropNetwork(NetworkEndReason.Suspended, KitResult.Failure(KitErrorCode.Canceled));
        }

        // Gives one player who joined to one listener, without boxing.
        private readonly struct PlayerJoinedEvent : IListenerEvent<IPartyNetworkListener>
        {
            private readonly NetworkPlayer _player;

            internal PlayerJoinedEvent(in NetworkPlayer player)
            {
                _player = player;
            }

            [HotPath]
            public void DeliverTo(IPartyNetworkListener listener) => listener.OnPlayerJoined(in _player);
        }

        // Gives one player who left to one listener, without boxing.
        private readonly struct PlayerLeftEvent : IListenerEvent<IPartyNetworkListener>
        {
            private readonly NetworkPlayer _player;

            internal PlayerLeftEvent(in NetworkPlayer player)
            {
                _player = player;
            }

            [HotPath]
            public void DeliverTo(IPartyNetworkListener listener) => listener.OnPlayerLeft(in _player);
        }

        // Gives the end of a network to one listener, without boxing.
        private readonly struct NetworkEndedEvent : IListenerEvent<IPartyNetworkListener>
        {
            private readonly NetworkEndReason _reason;
            private readonly KitResult _partyFailure;

            internal NetworkEndedEvent(NetworkEndReason reason, in KitResult partyFailure)
            {
                _reason = reason;
                _partyFailure = partyFailure;
            }

            [HotPath]
            public void DeliverTo(IPartyNetworkListener listener)
            {
                if (listener is IPartyNetworkEndDetailsListener detailsListener)
                {
                    detailsListener.OnNetworkEnded(_reason, in _partyFailure);
                    return;
                }

                listener.OnNetworkEnded(_reason);
            }
        }

        // Tells one listener that the descriptor changed, without boxing.
        private readonly struct DescriptorChangedEvent : IListenerEvent<IPartyNetworkListener>
        {
            [HotPath]
            public void DeliverTo(IPartyNetworkListener listener) => listener.OnDescriptorChanged();
        }

        // Gives Party's state changes from the Party owner to the network, during the owner's pump.
        private sealed class StateChangeReader : IPartyStateChangeHandler
        {
            private readonly PartyNetwork _network;

            internal StateChangeReader(PartyNetwork network)
            {
                _network = network;
            }

            [HotPath]
            public void OnStateChange(PARTY_STATE_CHANGE stateChange) => _network.OnStateChange(stateChange);

            [HotPath]
            public void OnPartyCleaningUp() => _network.ReleasePartyContexts();
        }

        // The custom context of one network, and the async identifier of its create. The SDK holds it with a GC handle
        // until Party reports the end of the create, and it holds a context until the context changes.
        private sealed class NetworkTag
        {
            // The Party session of a create that Party has not ended yet, or null.
            private PARTY_HANDLE _createParty;

            // True while a create of this Party session holds the tag.
            // Party's cleanup ends the creates of a session without a report.
            [HotPath]
            internal bool IsCreating(PARTY_HANDLE party) => _createParty is not null
                && ReferenceEquals(_createParty, party);

            [HotPath]
            internal void StartCreate(PARTY_HANDLE party) => _createParty = party;

            [HotPath]
            internal void EndCreate() => _createParty = null;
        }
    }
}
