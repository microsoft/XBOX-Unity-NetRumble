// The join of a hosted match by code or invitation: the lobby, its check, the Party network and the host's admission.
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
    /// The state machine of one Join Match: it finds and joins the lobby of a code, checks the lobby,
    /// pins the lobby's owner as the host, joins the lobby's Party network and waits for the host's
    /// admission.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The check comes first.</b> Right after the lobby join, the opening checks the lobby's game and
    /// protocol version, before any Party call, before any screen shows the lobby, and before any roster.
    /// A lobby that the check refuses goes to the shared cleanup once, and the opening ends with
    /// <see cref="OpeningEnd.Incompatible"/>, whose words name both versions. The search finds only lobbies
    /// of this game, and it does not filter the version, so that a player on another version reads why.
    /// </para>
    /// <para>
    /// <b>The host.</b> The opening pins the lobby's owner as the host, and it trusts peer 1 only while its
    /// authenticated key is that owner and the lobby still shows it (<see cref="HostAuthority"/>). A change of
    /// the owner before the admission ends the opening with <see cref="OpeningEnd.HostChangedBeforeJoin"/>.
    /// The host decides the roster, the start and whether the match is full at its door, from its network.
    /// The lobby's members decide nothing.
    /// </para>
    /// <para>
    /// <b>One result and one budget.</b> The opening ends exactly once (<see cref="Ended"/>), within 45 seconds
    /// for the whole join, the host's admission and its count included, and nothing renews them. Each
    /// answer, each input and each tick checks the budget first. The admission counts at the next tick,
    /// once the host is proven, so a cancel that comes first wins, and the host then sees the player
    /// leave. Every end but success gives back the open request, and gives the lobby, its
    /// network and every request that the opening made to the shared cleanup, through the seat. Nothing in
    /// an end starts the work of a service.
    /// </para>
    /// <para>
    /// <b>The join of an invitation.</b> <see cref="ForInvitation"/> starts in the lobby that the
    /// invitation's join entered by its connection string, with that join's deadline. At the next tick,
    /// the opening checks that lobby as above, and it reads the match's code that the lobby advertises,
    /// which is the network's invitation, as a typed code is. From there, the join is the same as after a typed code.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    internal sealed class JoinMatchFlow
    {
        private static readonly TimeSpan Budget = TimeSpan.FromSeconds(OnlineTimeBudgets.JoinCodeTimeoutSeconds);

        private readonly OnlineContext _context;
        private readonly OnlineSeat _seat;
        private readonly List<RequestId> _madeLobbyRequests = new List<RequestId>();
        private readonly List<RequestId> _madeNetworkRequests = new List<RequestId>();

        // True for the join of an invitation: it starts in the lobby
        // that the invitation's join entered, with that join's deadline.
        private readonly bool _invited;
        private Step _step;
        private Deadline _ends;
        private RequestId _lobbyRequest;
        private RequestId _networkRequest;
        private LobbyHandle _lobby;
        private HostAuthority? _authority;
        private PartyMatchNetwork? _network;

        /// <param name="context">The services, the clock, the device's connection and the setup.</param>
        /// <param name="seat">The open seat of the session, from the online entry.
        /// The opening closes it at every end but success.</param>
        /// <param name="code">The code that the player typed, already read (<see cref="JoinCode.TryParse"/>).</param>
        /// <exception cref="ArgumentNullException">The context or the seat is null.</exception>
        /// <exception cref="ArgumentException">The code is empty.</exception>
        public JoinMatchFlow(OnlineContext context, OnlineSeat seat, JoinCode code)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _seat = seat ?? throw new ArgumentNullException(nameof(seat));
            if (code.IsEmpty)
            {
                throw new ArgumentException("A join needs the code that the player typed.", nameof(code));
            }

            Code = code;
        }

        private JoinMatchFlow(OnlineContext context, OnlineSeat seat, LobbyHandle invitedLobby, Deadline ends)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _seat = seat ?? throw new ArgumentNullException(nameof(seat));
            if (invitedLobby.IsNone)
            {
                throw new ArgumentException(
                    "The join of an invitation brings the lobby that it joined.",
                    nameof(invitedLobby));
            }

            _lobby = invitedLobby;
            _ends = ends;
            _invited = true;
        }

        private enum Step : byte
        {
            Idle = 0,

            /// <summary>
            /// One search of the code and this game, and the join of the first lobby found.
            /// A lobby full at the search is not joined.
            /// </summary>
            JoiningLobby = 1,

            /// <summary>
            /// The lobby's Party network, with the code as its invitation.
            /// The adapter waits for the descriptor inside, for at most its own wait.
            /// </summary>
            JoiningNetwork = 2,

            /// <summary>
            /// The host's network checks the player's identity and admits it, or refuses it with a reason.
            /// </summary>
            AwaitingAdmission = 3,

            /// <summary>
            /// The host admitted the player. It counts at the next tick,
            /// once the host is proven and inside the budget, unless a cancel came first.
            /// </summary>
            ConsumingAdmission = 4,

            Ended = 5,

            /// <summary>
            /// The join of an invitation: at the next tick, the opening checks the lobby
            /// that the invitation's join entered, and reads the match's code from it.
            /// </summary>
            CheckingInvitedLobby = 6,
        }

        /// <summary>The opening ended. Raised exactly once, with its result.</summary>
        public event Action<OpeningResult>? Ended;

        /// <summary>
        /// The code that the player typed, or for an invitation the
        /// code that the lobby advertises. Never write it to a log.
        /// </summary>
        public JoinCode Code { get; private set; }

        /// <summary>True from <see cref="Begin"/> until <see cref="Ended"/>.</summary>
        public bool IsRunning => _step != Step.Idle && _step != Step.Ended;

        /// <summary>
        /// True while the opening runs and holds the match network that it joined,
        /// from the answer of the network until its end.
        /// </summary>
        public bool HasNetwork => IsRunning && _network is not null;

        /// <summary>
        /// The join of an invitation into a hosted match: the invitation's join passed the entry with
        /// <paramref name="seat"/>, began the chat, and entered <paramref name="invitedLobby"/> by its connection
        /// string. The opening starts at the check of that lobby, and it ends by <paramref name="ends"/>,
        /// the deadline of the invitation's join, so the whole join keeps one budget.
        /// </summary>
        /// <exception cref="ArgumentNullException">The context or the seat is null.</exception>
        /// <exception cref="ArgumentException">The lobby is <see cref="LobbyHandle.None"/>.</exception>
        public static JoinMatchFlow ForInvitation(
            OnlineContext context,
            OnlineSeat seat,
            LobbyHandle invitedLobby,
            Deadline ends)
            => new JoinMatchFlow(context, seat, invitedLobby, ends);

        /// <summary>
        /// Starts the join: one search of the code and the join of its lobby, within the budget.
        /// For the join of an invitation, the check of the invited lobby runs at the next tick,
        /// so the call starts no work and raises no event. Does nothing after the first call.
        /// </summary>
        public void Begin()
        {
            if (_step != Step.Idle)
            {
                return;
            }

            Subscribe();
            if (_invited)
            {
                _step = Step.CheckingInvitedLobby;
                return;
            }

            _ends = Deadline.After(_context.Clock, Budget);
            _lobbyRequest = _context.Services.Lobbies.JoinWithCode(Code.Text, LobbySearch.SearchFilter(), _ends);
            _madeLobbyRequests.Add(_lobbyRequest);
            _step = Step.JoiningLobby;
        }

        /// <summary>
        /// The player canceled. The opening ends with no message.
        /// After the budget, it ends as the next tick would end it.
        /// </summary>
        public void Cancel()
        {
            if (IsRunning && !EndIfOverdue())
            {
                End(OpeningResult.Of(OpeningKind.Join, OpeningEnd.Canceled));
            }
        }

        /// <summary>
        /// A newer join takes this one's place. The opening ends with no message,
        /// and it starts no work of a service. The newer join waits outside this opening
        /// until the shared cleanup is clear, then passes the entry with its own seat.
        /// </summary>
        public void Replace()
        {
            if (IsRunning)
            {
                End(OpeningResult.Of(OpeningKind.Join, OpeningEnd.Replaced));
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
                End(OpeningResult.Of(OpeningKind.Join, OpeningEnd.Retired));
            }
        }

        /// <summary>
        /// Checks the budget, checks the lobby of an invitation, and counts an admission of the
        /// last tick once the host is proven. Call it once at each fixed step. Allocates nothing.
        /// </summary>
        public void Tick()
        {
            if (!IsRunning || EndIfOverdue())
            {
                return;
            }

            if (_step == Step.CheckingInvitedLobby)
            {
                CheckLobby();
                return;
            }

            if (_step != Step.ConsumingAdmission)
            {
                return;
            }

            // A host that is not proven yet keeps the admission waiting, inside the budget.
            switch (JudgeHost())
            {
                case HostVerdict.Proven:
                    Establish();
                    break;
                case HostVerdict.OwnerChanged:
                    End(OpeningResult.Of(OpeningKind.Join, OpeningEnd.HostChangedBeforeJoin));
                    break;
                case HostVerdict.Lost:
                    End(OpeningResult.Of(OpeningKind.Join, OpeningEnd.HostLeftBeforeJoin));
                    break;
            }
        }

        private void OnLobbyRequestCompleted(RequestId request, LobbyResult result)
        {
            if (!IsRunning || request != _lobbyRequest)
            {
                return;
            }

            _lobbyRequest = RequestId.None;

            // A lobby that the join brought in is the opening's from here, also when the opening ends now.
            _lobby = result.Lobby;
            if (_ends.HasPassed(_context.Clock) || result.Outcome.Status == PlatformStatus.TimedOut)
            {
                End(OpeningResult.Of(OpeningKind.Join, OpeningEnd.TimedOut));
                return;
            }

            if (result.Outcome.Failed)
            {
                End(result.JoinFailure == LobbyJoinFailure.None
                    ? OpeningResult.ServiceFailed(OpeningKind.Join, result.Outcome.Status)
                    : OpeningResult.JoinFailed(Code, result.JoinFailure));
                return;
            }

            CheckLobby();
        }

        // Before anything else: no Party call, no screen of the lobby and no roster.
        // Then the lobby's owner is the host.
        private void CheckLobby()
        {
            if (!_context.Services.Lobbies.TryRead(_lobby, out var view))
            {
                End(OpeningResult.Of(OpeningKind.Join, OpeningEnd.HostLeftBeforeJoin));
                return;
            }

            var check = LobbySearch.Check(view.Setup);
            if (!check.IsCompatible)
            {
                End(OpeningResult.Incompatible(check));
                return;
            }

            // The join of an invitation has no typed code:
            // the network's invitation is the code that the lobby advertises.
            if (_invited)
            {
                if (!TryReadAdvertisedCode(view.Setup, out var code))
                {
                    End(OpeningResult.JoinFailed(default, LobbyJoinFailure.Unknown));
                    return;
                }

                Code = code;
            }

            if (view.Owner.IsNone)
            {
                End(OpeningResult.Of(OpeningKind.Join, OpeningEnd.HostLeftBeforeJoin));
                return;
            }

            _authority = new HostAuthority(view.Owner);
            _networkRequest = _context.Services.Networks.Join(_lobby, Code.Text, _ends);
            _madeNetworkRequests.Add(_networkRequest);
            _step = Step.JoiningNetwork;
        }

        private void OnNetworkRequestCompleted(RequestId request, NetworkResult result)
        {
            if (!IsRunning || request != _networkRequest)
            {
                return;
            }

            _networkRequest = RequestId.None;

            // Inside the budget, a lobby that showed no network within the wait for its
            // descriptor ends the join as Godot's does: the host left, or never published one.
            if (result.DescriptorMissing && !_ends.HasPassed(_context.Clock))
            {
                End(OpeningResult.Of(OpeningKind.Join, OpeningEnd.NoNetwork));
                return;
            }

            if (_ends.HasPassed(_context.Clock) || result.Outcome.Status == PlatformStatus.TimedOut)
            {
                End(OpeningResult.Of(OpeningKind.Join, OpeningEnd.TimedOut));
                return;
            }

            if (result.Outcome.Failed || result.Transport is null)
            {
                End(OpeningResult.ServiceFailed(OpeningKind.Join, result.Outcome.Status));
                return;
            }

            var setup = _context.Setup;
            var network = new PartyMatchNetwork(
                result.Transport,
                setup.NewLocalPlayer(),
                setup.BuildId,
                setup.GameMode,
                setup.Diagnostics);
            _network = network;
            network.JoinAccepted += OnJoinAccepted;
            network.JoinRefused += OnJoinRefused;
            network.ConnectionLost += OnConnectionLost;
            _step = Step.AwaitingAdmission;
            EndIfHostNotProven();
        }

        private void OnJoinAccepted()
        {
            if (_step == Step.AwaitingAdmission && !EndIfOverdue())
            {
                _step = Step.ConsumingAdmission;
            }
        }

        private void OnJoinRefused(JoinRefusal refusal)
        {
            if (IsRunning && !EndIfOverdue())
            {
                End(OpeningResult.Refused(refusal));
            }
        }

        private void OnConnectionLost(ConnectionEnd end)
        {
            if (!IsRunning || EndIfOverdue())
            {
                return;
            }

            End(end.Reason == ConnectionEndReason.HostLeft
                ? OpeningResult.Of(OpeningKind.Join, OpeningEnd.HostLeftBeforeJoin)
                : OpeningResult.NetworkLost(OpeningKind.Join, end));
        }

        private void OnLobbyChanged(LobbyHandle lobby)
        {
            if (IsRunning && lobby == _lobby && _authority is not null && !EndIfOverdue())
            {
                EndIfHostNotProven();
            }
        }

        private void OnLobbyLost(LobbyHandle lobby)
        {
            if (IsRunning && lobby == _lobby && !_lobby.IsNone && !EndIfOverdue())
            {
                End(OpeningResult.Of(OpeningKind.Join, OpeningEnd.HostLeftBeforeJoin));
            }
        }

        private void OnConnectivityChanged()
        {
            if (IsRunning && _context.Connectivity.IsSurelyOffline && !EndIfOverdue())
            {
                End(OpeningResult.Offline(OpeningKind.Join, _context.Connectivity.Status));
            }
        }

        private void EndIfHostNotProven()
        {
            switch (JudgeHost())
            {
                case HostVerdict.OwnerChanged:
                    End(OpeningResult.Of(OpeningKind.Join, OpeningEnd.HostChangedBeforeJoin));
                    break;
                case HostVerdict.Lost:
                    End(OpeningResult.Of(OpeningKind.Join, OpeningEnd.HostLeftBeforeJoin));
                    break;
            }
        }

        private static bool TryReadAdvertisedCode(LobbySetup setup, out JoinCode code)
        {
            code = default;
            return setup.TryGetSearchProperty(LobbySearch.JoinCodeKey, out var text)
                && JoinCode.TryParse(text, out code);
        }

        private HostVerdict JudgeHost()
        {
            var services = _context.Services;
            var readable = services.Lobbies.TryRead(_lobby, out var view);
            var hostKnown = services.Networks.TryGetPeerKey(_lobby, MatchTransport.HostPeerId, out var host);
            return _authority!.Judge(
                readable,
                readable ? view!.Owner : PlayerKey.None,
                hostKnown,
                host,
                GuestStage.Opening,
                out _);
        }

        // The budget ends the join before any input or admission counts.
        private bool EndIfOverdue()
        {
            if (!_ends.HasPassed(_context.Clock))
            {
                return false;
            }

            End(OpeningResult.Of(OpeningKind.Join, OpeningEnd.TimedOut));
            return true;
        }

        // The success: the lobby, the network, the seat and the pinned
        // host go to the receiver of the result. No request is open.
        private void Establish()
        {
            var network = _network!;
            _step = Step.Ended;
            Unsubscribe();
            DetachNetwork(network);
            Ended?.Invoke(
                OpeningResult.Established(
                    new OpenedSession(OpeningKind.Join, _lobby, network, _seat, Code, _authority)));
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
                DetachNetwork(network);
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

        private void DetachNetwork(PartyMatchNetwork network)
        {
            network.JoinAccepted -= OnJoinAccepted;
            network.JoinRefused -= OnJoinRefused;
            network.ConnectionLost -= OnConnectionLost;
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
            services.Lobbies.LobbyChanged += OnLobbyChanged;
            services.Lobbies.LobbyLost += OnLobbyLost;
            services.Networks.RequestCompleted += OnNetworkRequestCompleted;
            _context.Connectivity.Changed += OnConnectivityChanged;
        }

        private void Unsubscribe()
        {
            var services = _context.Services;
            services.Lobbies.RequestCompleted -= OnLobbyRequestCompleted;
            services.Lobbies.LobbyChanged -= OnLobbyChanged;
            services.Lobbies.LobbyLost -= OnLobbyLost;
            services.Networks.RequestCompleted -= OnNetworkRequestCompleted;
            _context.Connectivity.Changed -= OnConnectivityChanged;
        }
    }
}
