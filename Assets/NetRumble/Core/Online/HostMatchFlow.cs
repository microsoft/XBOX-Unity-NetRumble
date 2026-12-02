// The opening of a hosted match: the lobby, the Party network, then the code and descriptor in one checked update.
// Ported from Godot NetRumble net_manager.gd and party_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core.Net;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Online
{
    /// <summary>
    /// The state machine of one Host Match opening: it makes the lobby, then the Party network, and
    /// then it publishes the match's code with the network's descriptor, so that a search by the code
    /// finds the lobby only when its network can take players.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>One result.</b> The opening ends exactly once (<see cref="Ended"/>). <see cref="OpeningEnd.Hosted"/>
    /// hands the lobby, the network and the seat to the receiver. Every other end gives back the open
    /// request, and gives the lobby, its network and every request that the opening made to the shared
    /// cleanup, through the seat. Nothing in an end starts the work of a service, so a sign-out or a
    /// suspend can end the opening from its own callback.
    /// </para>
    /// <para>
    /// <b>One budget.</b> The opening has 45 seconds from its start for all its requests and for the count
    /// of its success, and nothing renews them. Each answer, each input and each tick checks the budget
    /// first. The success counts at the next tick, so a cancel that comes first wins.
    /// </para>
    /// <para>
    /// <b>The network.</b> The match network takes players from its creation, before its descriptor and
    /// the code are in the lobby. No player can find the lobby before then. Host Match gives the network
    /// no rules, so it takes every choice and every newcomer that passes the handshake, while it has room.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    internal sealed class HostMatchFlow
    {
        private static readonly TimeSpan Budget = TimeSpan.FromSeconds(OnlineTimeBudgets.MatchEstablishmentSeconds);

        private readonly OnlineContext _context;
        private readonly OnlineSeat _seat;
        private readonly List<RequestId> _madeLobbyRequests = new List<RequestId>();
        private readonly List<RequestId> _madeNetworkRequests = new List<RequestId>();
        private Step _step;
        private Deadline _ends;
        private RequestId _lobbyRequest;
        private RequestId _networkRequest;
        private LobbyHandle _lobby;
        private PartyMatchNetwork? _network;

        /// <param name="context">The services, the clock, the device's connection and the setup.</param>
        /// <param name="seat">The open seat of the session, from the online entry.
        /// The opening closes it at every end but success.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public HostMatchFlow(OnlineContext context, OnlineSeat seat)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _seat = seat ?? throw new ArgumentNullException(nameof(seat));
            Code = context.Setup.NewJoinCode();
        }

        private enum Step : byte
        {
            Idle = 0,

            /// <summary>The lobby: four places, public, with this build's search properties and no code yet.</summary>
            CreatingLobby = 1,

            /// <summary>
            /// The Party network, with the code as its invitation. The adapter readies the local Party player first.
            /// </summary>
            PreparingNetwork = 2,

            /// <summary>The descriptor and the code, in one checked update of the lobby.</summary>
            Publishing = 3,

            /// <summary>
            /// The match is open. It counts at the next tick, inside the budget, unless a cancel came first.
            /// </summary>
            StartingSession = 4,

            Ended = 5,
        }

        /// <summary>The opening ended. Raised exactly once, with its result.</summary>
        public event Action<OpeningResult>? Ended;

        /// <summary>The match's code, for the host's screen. Never write it to a log.</summary>
        public JoinCode Code { get; }

        /// <summary>True from <see cref="Begin"/> until <see cref="Ended"/>.</summary>
        public bool IsRunning => _step != Step.Idle && _step != Step.Ended;

        /// <summary>
        /// True while the opening runs and holds its match network, from the answer of the network until its end.
        /// </summary>
        public bool HasNetwork => IsRunning && _network is not null;

        /// <summary>
        /// Starts the opening: asks for the lobby, within the budget of the opening. Does nothing after the first call.
        /// </summary>
        public void Begin()
        {
            if (_step != Step.Idle)
            {
                return;
            }

            Subscribe();
            _ends = Deadline.After(_context.Clock, Budget);
            var setup = _context.Setup;
            var lobby = new LobbySetup(
                setup.GameMode.PlayerCount,
                LobbyAccess.Public,
                LobbySearch.AdvertisedProperties(setup.GameMode.ModeType, setup.BuildId),
                Array.Empty<LobbyEntry>());
            _lobbyRequest = _context.Services.Lobbies.Create(lobby, Array.Empty<LobbyEntry>(), _ends);
            _madeLobbyRequests.Add(_lobbyRequest);
            _step = Step.CreatingLobby;
        }

        /// <summary>
        /// The player canceled. The opening ends with no message.
        /// After the budget, it ends as the next tick would end it.
        /// </summary>
        public void Cancel()
        {
            if (IsRunning && !EndIfOverdue())
            {
                End(OpeningResult.Of(OpeningKind.Host, OpeningEnd.Canceled));
            }
        }

        /// <summary>
        /// A newer join takes this opening's place. The opening ends with no message,
        /// and it starts no work of a service. The newer join waits outside this opening
        /// until the shared cleanup is clear, then passes the entry with its own seat.
        /// </summary>
        public void Replace()
        {
            if (IsRunning)
            {
                End(OpeningResult.Of(OpeningKind.Host, OpeningEnd.Replaced));
            }
        }

        /// <summary>
        /// A suspend, a sign-out, a quit or a change of account. The opening ends with no message, because
        /// that event shows its own. Starts no work of a service.
        /// </summary>
        public void Retire()
        {
            if (IsRunning)
            {
                End(OpeningResult.Of(OpeningKind.Host, OpeningEnd.Retired));
            }
        }

        /// <summary>
        /// Checks the budget, and counts the success of the last tick.
        /// Call it once at each fixed step. Allocates nothing.
        /// </summary>
        public void Tick()
        {
            if (!IsRunning || EndIfOverdue())
            {
                return;
            }

            if (_step == Step.StartingSession)
            {
                Establish();
            }
        }

        private void OnLobbyRequestCompleted(RequestId request, LobbyResult result)
        {
            if (!IsRunning || request != _lobbyRequest)
            {
                return;
            }

            _lobbyRequest = RequestId.None;

            // A lobby that the service made is the opening's from here, also when the opening ends now.
            _lobby = result.Lobby;
            if (FailureOf(result.Outcome) is { } end)
            {
                End(end);
                return;
            }

            _networkRequest = _context.Services.Networks.PrepareHost(_lobby, Code.Text, _ends);
            _madeNetworkRequests.Add(_networkRequest);
            _step = Step.PreparingNetwork;
        }

        private void OnNetworkRequestCompleted(RequestId request, NetworkResult result)
        {
            if (!IsRunning || request != _networkRequest)
            {
                return;
            }

            _networkRequest = RequestId.None;
            if (FailureOf(result.Outcome) is { } end)
            {
                End(end);
                return;
            }

            if (_step == Step.PreparingNetwork)
            {
                OnNetworkPrepared(result);
                return;
            }

            // The code and the descriptor are in the lobby: a search by the code finds it now.
            _step = Step.StartingSession;
        }

        private void OnNetworkPrepared(NetworkResult result)
        {
            if (result.Transport is null)
            {
                End(OpeningResult.ServiceFailed(OpeningKind.Host, PlatformStatus.Failed));
                return;
            }

            var setup = _context.Setup;
            _network = new PartyMatchNetwork(
                result.Transport,
                setup.NewLocalPlayer(),
                setup.BuildId,
                setup.GameMode,
                setup.Diagnostics);
            _network.ConnectionLost += OnConnectionLost;
            var code = new LobbyChange(
                null,
                new[] { new LobbyProperty(LobbySearch.JoinCodeKey, Code.Text) },
                Array.Empty<LobbyEntry>(),
                Array.Empty<LobbyEntry>());
            _networkRequest = _context.Services.Networks.Publish(_lobby, code, _ends);
            _madeNetworkRequests.Add(_networkRequest);
            _step = Step.Publishing;
        }

        private void OnConnectionLost(ConnectionEnd end)
        {
            if (IsRunning && !EndIfOverdue())
            {
                End(OpeningResult.NetworkLost(OpeningKind.Host, end));
            }
        }

        private void OnLobbyLost(LobbyHandle lobby)
        {
            if (IsRunning && lobby == _lobby && !_lobby.IsNone && !EndIfOverdue())
            {
                End(OpeningResult.ServiceFailed(OpeningKind.Host, PlatformStatus.Failed));
            }
        }

        private void OnConnectivityChanged()
        {
            if (IsRunning && _context.Connectivity.IsSurelyOffline && !EndIfOverdue())
            {
                End(OpeningResult.Offline(OpeningKind.Host, _context.Connectivity.Status));
            }
        }

        // How an answer ends the opening: its budget passed, also for an answer that worked; or the answer failed.
        private OpeningResult? FailureOf(PlatformResult outcome)
        {
            if (_ends.HasPassed(_context.Clock) || outcome.Status == PlatformStatus.TimedOut)
            {
                return OpeningResult.Of(OpeningKind.Host, OpeningEnd.TimedOut);
            }

            return outcome.Failed
                ? OpeningResult.ServiceFailed(OpeningKind.Host, outcome.Status)
                : (OpeningResult?)null;
        }

        // The budget ends the opening before any input or success counts.
        private bool EndIfOverdue()
        {
            if (!_ends.HasPassed(_context.Clock))
            {
                return false;
            }

            End(OpeningResult.Of(OpeningKind.Host, OpeningEnd.TimedOut));
            return true;
        }

        // The success: the lobby, the network and the seat go to the receiver of the result. No request is open.
        private void Establish()
        {
            var network = _network!;
            _step = Step.Ended;
            Unsubscribe();
            network.ConnectionLost -= OnConnectionLost;
            Ended?.Invoke(
                OpeningResult.Established(new OpenedSession(OpeningKind.Host, _lobby, network, _seat, Code, null)));
        }

        // Every end but success: the open request goes back, and the lobby,
        // its network and every request that the opening made go to the shared cleanup.
        // A request that has its answer goes too: one that timed out can still make its object.
        private void End(OpeningResult result)
        {
            _step = Step.Ended;
            AbandonOpenRequests();
            Unsubscribe();
            if (_network is { } network)
            {
                network.ConnectionLost -= OnConnectionLost;
                network.Dispose();
                _network = null;
            }

            var handOver = new SessionHandOver();
            foreach (var request in _madeLobbyRequests)
            {
                handOver.AddLobbyRequest(request);
            }

            foreach (var request in _madeNetworkRequests)
            {
                handOver.AddNetworkRequest(request);
            }

            handOver.AddLobby(_lobby);
            _seat.Close(handOver);
            Ended?.Invoke(result);
        }

        private void AbandonOpenRequests()
        {
            var services = _context.Services;
            services.Lobbies.Abandon(_lobbyRequest);
            services.Networks.Abandon(_networkRequest);
            _lobbyRequest = RequestId.None;
            _networkRequest = RequestId.None;
        }

        private void Subscribe()
        {
            var services = _context.Services;
            services.Lobbies.RequestCompleted += OnLobbyRequestCompleted;
            services.Lobbies.LobbyLost += OnLobbyLost;
            services.Networks.RequestCompleted += OnNetworkRequestCompleted;
            _context.Connectivity.Changed += OnConnectivityChanged;
        }

        private void Unsubscribe()
        {
            var services = _context.Services;
            services.Lobbies.RequestCompleted -= OnLobbyRequestCompleted;
            services.Lobbies.LobbyLost -= OnLobbyLost;
            services.Networks.RequestCompleted -= OnNetworkRequestCompleted;
            _context.Connectivity.Changed -= OnConnectivityChanged;
        }
    }
}
