// The join of an invitation: the entry, the chat, the invited lobby, and the hand-over to Host Match or Quick Match.
// Ported from Godot NetRumble invite_router.gd,
// net_manager.gd and party_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core.Matchmaking;
using NetRumble.Core.Net;
using NetRumble.Platform;
using NetRumble.Platform.Networking;
using NetRumble.Platform.Social;

namespace NetRumble.Core.Online
{
    /// <summary>Where the join of an invitation is. The progress screen shows a text for each step.</summary>
    public enum InviteJoinStep : byte
    {
        /// <summary>No join runs.</summary>
        Idle = 0,

        /// <summary>
        /// The shared online entry checks the connection,
        /// the privileges and the earlier online work, and opens the seat.
        /// </summary>
        Entering = 1,

        /// <summary>The join of the invited lobby by its connection string.</summary>
        JoiningLobby = 2,

        /// <summary>
        /// For a Quick Match destination: the player's own marks in the lobby, in one checked update.
        /// </summary>
        PostingMemberProperties = 3,

        /// <summary>The join of the lobby's network.</summary>
        JoiningNetwork = 4,

        /// <summary>The host's network checks the player and admits it, or refuses it with a reason.</summary>
        AwaitingAdmission = 5,

        /// <summary>
        /// The host admitted the player. It counts at the next tick, within the budget, unless a cancel came first.
        /// </summary>
        ConsumingAdmission = 6,
    }

    /// <summary>Who took the player of an invitation.</summary>
    public enum InviteJoinReceiver : byte
    {
        /// <summary>Nobody: the join ended in another way.</summary>
        None = 0,

        /// <summary>Host Match, which joins the hosted match's network and runs its session.</summary>
        HostAndJoin = 1,

        /// <summary>Quick Match, as a guest of a friend's group.</summary>
        QuickMatchGroup = 2,

        /// <summary>Quick Match, as a player of a later round of a play session.</summary>
        QuickMatchRematch = 3,
    }

    /// <summary>How the join of an invitation ended.</summary>
    /// <remarks>Zero is not an end, so an unset value never reads as one.</remarks>
    public enum InviteJoinEnd : byte
    {
        /// <summary>
        /// Host Match or Quick Match took the player. <see cref="InviteJoinResult.Receiver"/> says which.
        /// </summary>
        HandedOver = 1,

        /// <summary>The online entry did not pass. <see cref="InviteJoinResult.Entry"/> says why.</summary>
        EntryRefused = 2,

        /// <summary>
        /// The join of the invited lobby failed. <see cref="InviteJoinResult.JoinFailure"/>
        /// and <see cref="InviteJoinResult.Status"/> say why.
        /// </summary>
        LobbyJoinFailed = 3,

        /// <summary>
        /// The rule for invitations refused the lobby. <see cref="InviteJoinResult.Destination"/> says why.
        /// </summary>
        Refused = 4,

        /// <summary>
        /// Quick Match cannot take the player. <see cref="InviteJoinResult.QuickMatchRefusal"/> says why.
        /// </summary>
        QuickMatchRefused = 5,

        /// <summary>Host Match runs another attempt, so it cannot take the player.</summary>
        ReceiverBusy = 6,

        /// <summary>
        /// The host turned the player away at its door. <see cref="InviteJoinResult.Refusal"/> says why.
        /// </summary>
        AdmissionRefused = 7,

        /// <summary>The host left, or its lobby is gone, before the host admitted the player.</summary>
        HostLeft = 8,

        /// <summary>
        /// The network ended for another reason before the admission.
        /// <see cref="InviteJoinResult.Connection"/> says why.
        /// </summary>
        NetworkLost = 9,

        /// <summary>The device became surely offline. <see cref="InviteJoinResult.Connectivity"/> says how.</summary>
        Offline = 10,

        /// <summary>A call of a service failed. <see cref="InviteJoinResult.Status"/> says how.</summary>
        ServiceFailed = 11,

        /// <summary>The join did not end within its budget.</summary>
        TimedOut = 12,

        /// <summary>The player canceled.</summary>
        Canceled = 13,

        /// <summary>
        /// A suspend, a sign-out, a quit or a change of account ended the join. That event shows its own message.
        /// </summary>
        Retired = 14,
    }

    /// <summary>The one result of the join of an invitation.</summary>
    /// <remarks>
    /// The result carries no words: a screen words it from the string table. <see cref="ToString"/> gives the log line,
    /// which names no player and shows no connection string.
    /// </remarks>
    public readonly struct InviteJoinResult
    {
        private InviteJoinResult(
            InviteJoinEnd end,
            TimeSpan elapsed,
            InviteJoinReceiver receiver = default,
            OnlineEntryResult entry = default,
            InviteDestination destination = default,
            QuickMatchRefusal quickMatchRefusal = default,
            LobbyJoinFailure joinFailure = default,
            PlatformStatus status = PlatformStatus.Ok,
            JoinRefusal refusal = default,
            ConnectionEnd connection = default,
            ConnectivityStatus connectivity = default)
        {
            End = end;
            Elapsed = elapsed;
            Receiver = receiver;
            Entry = entry;
            Destination = destination;
            QuickMatchRefusal = quickMatchRefusal;
            JoinFailure = joinFailure;
            Status = status;
            Refusal = refusal;
            Connection = connection;
            Connectivity = connectivity;
        }

        /// <summary>How the join ended.</summary>
        public InviteJoinEnd End { get; }

        /// <summary>The time from the start of the join to its end.</summary>
        public TimeSpan Elapsed { get; }

        /// <summary>For <see cref="InviteJoinEnd.HandedOver"/>: who took the player.</summary>
        public InviteJoinReceiver Receiver { get; }

        /// <summary>
        /// For <see cref="InviteJoinEnd.EntryRefused"/>:
        /// the result of the online entry, which says which words to show.
        /// </summary>
        public OnlineEntryResult Entry { get; }

        /// <summary>For <see cref="InviteJoinEnd.Refused"/>: the refusal of the rule for invitations.</summary>
        public InviteDestination Destination { get; }

        /// <summary>
        /// For <see cref="InviteJoinEnd.QuickMatchRefused"/>: why Quick Match cannot take the player.
        /// </summary>
        public QuickMatchRefusal QuickMatchRefusal { get; }

        /// <summary>For <see cref="InviteJoinEnd.LobbyJoinFailed"/>: why the join of the lobby failed.</summary>
        public LobbyJoinFailure JoinFailure { get; }

        /// <summary>
        /// For <see cref="InviteJoinEnd.LobbyJoinFailed"/> and
        /// <see cref="InviteJoinEnd.ServiceFailed"/>: the status of the call.
        /// </summary>
        public PlatformStatus Status { get; }

        /// <summary>For <see cref="InviteJoinEnd.AdmissionRefused"/>: the host's refusal.</summary>
        public JoinRefusal Refusal { get; }

        /// <summary>For <see cref="InviteJoinEnd.NetworkLost"/>: how the network ended.</summary>
        public ConnectionEnd Connection { get; }

        /// <summary>
        /// For <see cref="InviteJoinEnd.Offline"/>: the device's connection, which says which words to show.
        /// </summary>
        public ConnectivityStatus Connectivity { get; }

        /// <summary>True when Host Match or Quick Match took the player.</summary>
        public bool HandedOver => End == InviteJoinEnd.HandedOver;

        internal static InviteJoinResult Of(InviteJoinEnd end, TimeSpan elapsed) => new InviteJoinResult(end, elapsed);

        internal static InviteJoinResult HandedOverTo(InviteJoinReceiver receiver, TimeSpan elapsed)
            => new InviteJoinResult(InviteJoinEnd.HandedOver, elapsed, receiver: receiver);

        internal static InviteJoinResult EntryRefused(OnlineEntryResult entry, TimeSpan elapsed)
            => new InviteJoinResult(InviteJoinEnd.EntryRefused, elapsed, entry: entry);

        internal static InviteJoinResult LobbyJoinFailed(
            LobbyJoinFailure joinFailure,
            PlatformStatus status,
            TimeSpan elapsed)
            => new InviteJoinResult(InviteJoinEnd.LobbyJoinFailed, elapsed, joinFailure: joinFailure, status: status);

        internal static InviteJoinResult Refused(InviteDestination destination, TimeSpan elapsed)
            => new InviteJoinResult(InviteJoinEnd.Refused, elapsed, destination: destination);

        internal static InviteJoinResult QuickMatchRefused(QuickMatchRefusal refusal, TimeSpan elapsed)
            => new InviteJoinResult(InviteJoinEnd.QuickMatchRefused, elapsed, quickMatchRefusal: refusal);

        internal static InviteJoinResult AdmissionRefused(JoinRefusal refusal, TimeSpan elapsed)
            => new InviteJoinResult(InviteJoinEnd.AdmissionRefused, elapsed, refusal: refusal);

        internal static InviteJoinResult NetworkLost(ConnectionEnd connection, TimeSpan elapsed)
            => new InviteJoinResult(InviteJoinEnd.NetworkLost, elapsed, connection: connection);

        internal static InviteJoinResult Offline(ConnectivityStatus connectivity, TimeSpan elapsed)
            => new InviteJoinResult(InviteJoinEnd.Offline, elapsed, connectivity: connectivity);

        internal static InviteJoinResult ServiceFailed(PlatformStatus status, TimeSpan elapsed)
            => new InviteJoinResult(InviteJoinEnd.ServiceFailed, elapsed, status: status);

        /// <summary>
        /// The result as one log line: the end, its value, and the time. No player and no connection string.
        /// </summary>
        public override string ToString()
        {
            var detail = End switch
            {
                InviteJoinEnd.HandedOver => "to " + Receiver,
                InviteJoinEnd.EntryRefused => Entry.ToString(),
                InviteJoinEnd.LobbyJoinFailed => JoinFailure + ", " + Status,
                InviteJoinEnd.Refused => Destination.ToString(),
                InviteJoinEnd.QuickMatchRefused => QuickMatchRefusal.ToString(),
                InviteJoinEnd.AdmissionRefused => Refusal.ToString(),
                InviteJoinEnd.NetworkLost => Connection.ToString(),
                InviteJoinEnd.Offline => Connectivity.ToString(),
                InviteJoinEnd.ServiceFailed => Status.ToString(),
                _ => string.Empty,
            };

            var milliseconds = (long)Elapsed.TotalMilliseconds;
            return detail.Length == 0
                ? End + " (" + milliseconds + " ms)"
                : End + " (" + detail + "; " + milliseconds + " ms)";
        }
    }

    /// <summary>
    /// The two flows that take the player of an invitation,
    /// and the setup of Quick Match, whose networks the join makes.
    /// </summary>
    public sealed class InvitationReceivers
    {
        /// <param name="hostAndJoin">Host Match and Join Match of the signed-in player.</param>
        /// <param name="quickMatch">Quick Match of the signed-in player.</param>
        /// <param name="quickMatchSetup">The setup of that Quick Match:
        /// its rules for invitations and the rows of its networks.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public InvitationReceivers(HostAndJoin hostAndJoin, QuickMatch quickMatch, QuickMatchSetup quickMatchSetup)
        {
            HostAndJoin = hostAndJoin ?? throw new ArgumentNullException(nameof(hostAndJoin));
            QuickMatch = quickMatch ?? throw new ArgumentNullException(nameof(quickMatch));
            QuickMatchSetup = quickMatchSetup ?? throw new ArgumentNullException(nameof(quickMatchSetup));
        }

        internal HostAndJoin HostAndJoin { get; }

        internal QuickMatch QuickMatch { get; }

        internal QuickMatchSetup QuickMatchSetup { get; }
    }

    /// <summary>
    /// The join of an invitation: one state machine for one attempt,
    /// from the online entry to the hand-over of the player to Host Match or to Quick Match.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The request.</b> The join takes a request that carries the lobby's connection string.
    /// The start-up looks up the activity of a request that names only a friend before the
    /// current play ends, so that a failed look-up never costs the player the current play.
    /// </para>
    /// <para>
    /// <b>The entry and the seat.</b> The join runs the online entry that every online session shares,
    /// and it acts only on the end of an entry that it began. An entry that passes gives the join
    /// its own seat of the shared cleanup. The join starts only after the current play ended
    /// and the cleanup is clear: the invitation's keeper waits for that, outside this class.
    /// </para>
    /// <para>
    /// <b>The chat.</b> The join begins the chat of the session with the entry's
    /// answer of the communications privilege, before the player joins a network.
    /// The flow that takes the player keeps the chat and ends it. Before a hand-over, the join ends it itself.
    /// </para>
    /// <para>
    /// <b>The order.</b> The join enters the invited lobby by its connection string, and the rule for invitations
    /// reads the lobby before any Party call. A hosted match goes to Host Match, which reads the match's
    /// code from the lobby, joins its network and waits for the host's admission within the same budget.
    /// Only a Quick Match destination reads Quick Match's availability, so a hosted match never depends on the queue.
    /// Then the join posts the player's own marks in one checked update, confirms a later round again,
    /// joins the lobby's network, waits for the host's admission, and gives the seat, the lobby and the
    /// network to Quick Match. After a refusal of the rule or of the availability, the join joins no network.
    /// </para>
    /// <para>
    /// <b>One result and one budget.</b> The join ends exactly once (<see cref="Ended"/>). From the lobby
    /// join to the hand-over, it has one budget of <see cref="OnlineTimeBudgets.JoinCodeTimeoutSeconds"/>,
    /// 45 seconds, and nothing renews it. Every end but a hand-over gives back the open request,
    /// and gives the lobby, its network and every request that the join made to the shared cleanup,
    /// through the seat, once. Nothing in an end starts the work of a service.
    /// </para>
    /// <para>
    /// <b>Life.</b> The start-up makes one join for each signed-in player, with the same entry,
    /// chat and flows that Host Match and Quick Match use, and it ticks the join at each fixed step,
    /// after the services' update. A suspend, a sign-out, a quit or a change of account calls <see cref="Retire"/>.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    public sealed class InviteJoin
    {
        private static readonly TimeSpan Budget = TimeSpan.FromSeconds(OnlineTimeBudgets.JoinCodeTimeoutSeconds);

        private readonly OnlineEntry _entry;
        private readonly MatchChat _chat;
        private readonly InvitationReceivers _receivers;
        private readonly OnlineContext _context;
        private readonly List<RequestId> _madeLobbyRequests = new List<RequestId>();
        private readonly List<RequestId> _madeNetworkRequests = new List<RequestId>();
        private InviteJoinStep _step;
        private JoinRequest _request;
        private InviteJoinEnd _stopAsked;
        private long _startedAt;
        private OnlineSeat? _seat;
        private Deadline _ends;
        private RequestId _lobbyRequest;
        private RequestId _networkRequest;
        private LobbyHandle _lobby;
        private InviteDestination _destination;
        private PartyMatchNetwork? _network;

        /// <param name="entry">The online entry that every online session of the signed-in player shares.</param>
        /// <param name="chat">The chat of the signed-in player, which every online session uses.</param>
        /// <param name="receivers">Host Match, Quick Match and the setup of Quick Match.</param>
        /// <param name="context">The services, the clock and the device's connection.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public InviteJoin(OnlineEntry entry, MatchChat chat, InvitationReceivers receivers, OnlineContext context)
        {
            _entry = entry ?? throw new ArgumentNullException(nameof(entry));
            _chat = chat ?? throw new ArgumentNullException(nameof(chat));
            _receivers = receivers ?? throw new ArgumentNullException(nameof(receivers));
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _entry.Ended += OnEntryEnded;
        }

        /// <summary>The join ended. Raised exactly once for each join that <see cref="TryBegin"/> started.</summary>
        public event Action<InviteJoinResult>? Ended;

        /// <summary>The step changed. The progress screen reads <see cref="Step"/> again.</summary>
        public event Action? Changed;

        /// <summary>Where the join is.</summary>
        public InviteJoinStep Step => _step;

        /// <summary>True while a join runs.</summary>
        public bool IsRunning => _step != InviteJoinStep.Idle;

        /// <summary>
        /// True while the join runs and holds the match network that it joined, from the answer of the
        /// network until its end or its hand-over. A suspend that retires the join then leaves a match,
        /// so the player hears why after the resume. The entry and the join of the lobby leave no match.
        /// </summary>
        public bool HoldsMatchNetwork => IsRunning && _network is not null;

        /// <summary>
        /// True while the join's entry waits for the platform's window of a privilege. The game takes no input then.
        /// </summary>
        public bool IsWaitingForWindow => _step == InviteJoinStep.Entering && _entry.IsWaitingForWindow;

        /// <summary>
        /// The invitation's keeper gave a request to join: starts the join with the online entry.
        /// Returns false, and starts nothing, while a join runs or while
        /// another online entry runs. The entry's checks run at its next tick.
        /// </summary>
        /// <exception cref="ArgumentException">
        /// <paramref name="request"/> is the empty request, or it names a friend instead of carrying the
        /// lobby's connection string: the start-up looks up the friend's activity before the current play ends.
        /// </exception>
        public bool TryBegin(JoinRequest request)
        {
            if (request.IsEmpty || request.NamesFriend)
            {
                throw new ArgumentException(
                    "A join needs a request that carries the lobby's connection string.",
                    nameof(request));
            }

            if (IsRunning || _entry.IsRunning || !_entry.TryBegin())
            {
                return false;
            }

            _request = request;
            _stopAsked = default;
            _startedAt = _context.Clock.NowMilliseconds;
            _seat = null;
            _ends = default;
            _lobby = LobbyHandle.None;
            _destination = default;
            _madeLobbyRequests.Clear();
            _madeNetworkRequests.Clear();
            Enter(InviteJoinStep.Entering);
            return true;
        }

        /// <summary>
        /// The player canceled on the progress screen. The join ends with no message.
        /// During the entry, the cancel counts when the entry ends: an entry that passes then closes
        /// its seat and joins nothing. After the budget, the join ends as the next tick would end it.
        /// </summary>
        public void Cancel()
        {
            switch (_step)
            {
                case InviteJoinStep.Idle:
                    return;
                case InviteJoinStep.Entering:
                    AskStop(InviteJoinEnd.Canceled);
                    return;
                default:
                    if (!EndIfOverdue())
                    {
                        EndWith(InviteJoinResult.Of(InviteJoinEnd.Canceled, Elapsed()));
                    }

                    return;
            }
        }

        /// <summary>
        /// A suspend, a sign-out, a quit or a change of account: ends the join with no message, whatever its step,
        /// and gives back the platform's window that the entry waits for. Starts no work of a service.
        /// </summary>
        public void Retire()
        {
            switch (_step)
            {
                case InviteJoinStep.Idle:
                    return;
                case InviteJoinStep.Entering:
                    AskStop(InviteJoinEnd.Retired);
                    _entry.Retire();
                    return;
                default:
                    EndWith(InviteJoinResult.Of(InviteJoinEnd.Retired, Elapsed()));
                    return;
            }
        }

        /// <summary>
        /// Checks the budget, and gives the player to Quick Match once the host admitted it.
        /// Call it once at each fixed step, after the services' update. The entry has its own tick. Allocates nothing.
        /// </summary>
        public void Tick()
        {
            if (_step == InviteJoinStep.Idle || _step == InviteJoinStep.Entering || EndIfOverdue())
            {
                return;
            }

            if (_step == InviteJoinStep.ConsumingAdmission)
            {
                HandToQuickMatch();
            }
        }

        // --- The entry -----------------------------------------------------------

        // The entry is shared, so only the end of this join's own entry counts here.
        private void OnEntryEnded(OnlineEntryResult result)
        {
            if (_step != InviteJoinStep.Entering)
            {
                return;
            }

            if (!result.Passed)
            {
                var stop = _stopAsked != default
                    ? _stopAsked
                    : result.End == OnlineEntryEnd.Retired ? InviteJoinEnd.Retired : default;
                Finish(
                    stop != default
                        ? InviteJoinResult.Of(stop, Elapsed())
                        : InviteJoinResult.EntryRefused(result, Elapsed()));
                return;
            }

            // The seat is this join's from here, also when the join stops now.
            var seat = result.Seat!;
            if (_stopAsked != default)
            {
                seat.Close(new SessionHandOver());
                Finish(InviteJoinResult.Of(_stopAsked, Elapsed()));
                return;
            }

            _seat = seat;
            _chat.BeginSession(result.Communications.Check);
            Subscribe();
            _ends = Deadline.After(_context.Clock, Budget);
            _lobbyRequest = _context.Services.Lobbies.JoinWithConnectionString(_request.ConnectionString, _ends);
            _madeLobbyRequests.Add(_lobbyRequest);
            Enter(InviteJoinStep.JoiningLobby);
        }

        // A cancel or a retire during the entry. The first one counts.
        private void AskStop(InviteJoinEnd end)
        {
            if (_stopAsked == default)
            {
                _stopAsked = end;
            }
        }

        // --- The lobby -----------------------------------------------------------

        private void OnLobbyRequestCompleted(RequestId request, LobbyResult result)
        {
            if (request.IsNone || request != _lobbyRequest)
            {
                return;
            }

            _lobbyRequest = RequestId.None;
            if (_step == InviteJoinStep.JoiningLobby)
            {
                // A lobby that the join brought in is the join's from here, also when the join ends now.
                _lobby = result.Lobby;
            }

            if (_ends.HasPassed(_context.Clock) || result.Outcome.Status == PlatformStatus.TimedOut)
            {
                EndWith(InviteJoinResult.Of(InviteJoinEnd.TimedOut, Elapsed()));
                return;
            }

            if (_step == InviteJoinStep.JoiningLobby)
            {
                if (result.Outcome.Failed)
                {
                    EndWith(InviteJoinResult.LobbyJoinFailed(result.JoinFailure, result.Outcome.Status, Elapsed()));
                    return;
                }

                ClassifyLobby();
                return;
            }

            if (result.Outcome.Failed)
            {
                EndWith(InviteJoinResult.ServiceFailed(result.Outcome.Status, Elapsed()));
                return;
            }

            ConfirmAndJoinNetwork();
        }

        // Before any Party call: the rule for invitations reads the lobby that the player joined.
        private void ClassifyLobby()
        {
            if (!_context.Services.Lobbies.TryRead(_lobby, out var view))
            {
                EndWith(InviteJoinResult.Of(InviteJoinEnd.HostLeft, Elapsed()));
                return;
            }

            var destination = InviteDestinations.Classify(view, _receivers.QuickMatchSetup.Tuning);
            if (destination.Kind == InviteDestinationKind.HostedMatch && destination.Refusal == InviteRefusal.None)
            {
                HandToHostAndJoin();
                return;
            }

            if (!destination.IsAccepted)
            {
                EndWith(InviteJoinResult.Refused(destination, Elapsed()));
                return;
            }

            // Only a Quick Match destination needs Quick Match, so a hosted match never depends on the queue.
            var availability = _receivers.QuickMatch.Availability;
            if (availability != QuickMatchRefusal.None)
            {
                EndWith(InviteJoinResult.QuickMatchRefused(availability, Elapsed()));
                return;
            }

            _destination = destination;
            var marks = new LobbyChange(
                null,
                Array.Empty<LobbyProperty>(),
                Array.Empty<LobbyEntry>(),
                InviteDestinations.MemberProperties(destination));
            _lobbyRequest = _context.Services.Lobbies.Update(_lobby, marks, _ends);
            _madeLobbyRequests.Add(_lobbyRequest);
            Enter(InviteJoinStep.PostingMemberProperties);
        }

        // The checked update of the marks answered:
        // a later round is confirmed again, then the join joins the lobby's network.
        private void ConfirmAndJoinNetwork()
        {
            if (!_context.Services.Lobbies.TryRead(_lobby, out var view))
            {
                EndWith(InviteJoinResult.Of(InviteJoinEnd.HostLeft, Elapsed()));
                return;
            }

            var confirmed = InviteDestinations.Confirm(view, _destination, _receivers.QuickMatchSetup.Tuning);
            if (!confirmed.IsAccepted)
            {
                EndWith(InviteJoinResult.Refused(confirmed, Elapsed()));
                return;
            }

            _destination = confirmed;
            _networkRequest = _context.Services.Networks.Join(_lobby, LobbyControls.NetworkInvitationId, _ends);
            _madeNetworkRequests.Add(_networkRequest);
            Enter(InviteJoinStep.JoiningNetwork);
        }

        private void OnLobbyLost(LobbyHandle lobby)
        {
            if (_step != InviteJoinStep.Idle && !_lobby.IsNone && lobby == _lobby && !EndIfOverdue())
            {
                EndWith(InviteJoinResult.Of(InviteJoinEnd.HostLeft, Elapsed()));
            }
        }

        // --- The network ---------------------------------------------------------

        private void OnNetworkRequestCompleted(RequestId request, NetworkResult result)
        {
            if (_step != InviteJoinStep.JoiningNetwork || request.IsNone || request != _networkRequest)
            {
                return;
            }

            _networkRequest = RequestId.None;
            if (_ends.HasPassed(_context.Clock) || result.Outcome.Status == PlatformStatus.TimedOut)
            {
                EndWith(InviteJoinResult.Of(InviteJoinEnd.TimedOut, Elapsed()));
                return;
            }

            if (result.Outcome.Failed || result.Transport is null)
            {
                EndWith(InviteJoinResult.ServiceFailed(result.Outcome.Status, Elapsed()));
                return;
            }

            // A guest's network judges no admission and no choice of
            // another player, so it needs no rules of Quick Match.
            var setup = _receivers.QuickMatchSetup;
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
            Enter(InviteJoinStep.AwaitingAdmission);
        }

        private void OnJoinAccepted()
        {
            if (_step == InviteJoinStep.AwaitingAdmission && !EndIfOverdue())
            {
                Enter(InviteJoinStep.ConsumingAdmission);
            }
        }

        private void OnJoinRefused(JoinRefusal refusal)
        {
            if (_step != InviteJoinStep.Idle && !EndIfOverdue())
            {
                EndWith(InviteJoinResult.AdmissionRefused(refusal, Elapsed()));
            }
        }

        private void OnConnectionLost(ConnectionEnd end)
        {
            if (_step == InviteJoinStep.Idle || EndIfOverdue())
            {
                return;
            }

            EndWith(end.Reason == ConnectionEndReason.HostLeft
                ? InviteJoinResult.Of(InviteJoinEnd.HostLeft, Elapsed())
                : InviteJoinResult.NetworkLost(end, Elapsed()));
        }

        private void OnConnectivityChanged()
        {
            if (_step != InviteJoinStep.Idle && _context.Connectivity.IsSurelyOffline && !EndIfOverdue())
            {
                EndWith(InviteJoinResult.Offline(_context.Connectivity.Status, Elapsed()));
            }
        }

        // --- The hand-over -------------------------------------------------------

        // A hosted match: Host Match reads the code,
        // joins the network and waits for the admission, within the same deadline.
        private void HandToHostAndJoin()
        {
            if (!_receivers.HostAndJoin.TryEnterInvited(_seat!, _lobby, _ends))
            {
                EndWith(InviteJoinResult.Of(InviteJoinEnd.ReceiverBusy, Elapsed()));
                return;
            }

            HandOver(InviteJoinReceiver.HostAndJoin);
        }

        // The host admitted the player: Quick Match takes the seat, the lobby and the network, or refuses them.
        private void HandToQuickMatch()
        {
            var network = _network!;

            // From the call on, the network's events are Quick Match's, also when it ends the group inside the call.
            DetachNetwork(network);
            var quickMatch = _receivers.QuickMatch;
            QuickMatchRefusal refusal;
            var group = _destination.Kind == InviteDestinationKind.Group;
            var taken = group
                ? quickMatch.TryEnterGroup(_seat!, _lobby, network, out refusal)
                : quickMatch.TryEnterRematch(_seat!, _lobby, network, _destination, out refusal);
            if (!taken)
            {
                EndWith(InviteJoinResult.QuickMatchRefused(refusal, Elapsed()));
                return;
            }

            _network = null;
            HandOver(group ? InviteJoinReceiver.QuickMatchGroup : InviteJoinReceiver.QuickMatchRematch);
        }

        // The receiver owns the seat, the lobby, the network and the chat from now on.
        // Every request of the join has its answer.
        private void HandOver(InviteJoinReceiver receiver)
        {
            Unsubscribe();
            _seat = null;
            Finish(InviteJoinResult.HandedOverTo(receiver, Elapsed()));
        }

        // --- The ends ------------------------------------------------------------

        // The budget ends the join before any input or admission counts.
        private bool EndIfOverdue()
        {
            if (!_ends.HasPassed(_context.Clock))
            {
                return false;
            }

            EndWith(InviteJoinResult.Of(InviteJoinEnd.TimedOut, Elapsed()));
            return true;
        }

        // Every end after the seat but a hand-over: the open request goes back, and the lobby, its network and every
        // request that the join made go to the shared cleanup, through the seat, once. The chat of the session ends.
        private void EndWith(InviteJoinResult result)
        {
            AbandonOpenRequests();
            Unsubscribe();
            if (_network is { } network)
            {
                DetachNetwork(network);
                network.Dispose();
                _network = null;
            }

            if (_seat is { } seat)
            {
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
                _seat = null;
                seat.Close(handOver);
                if (result.End == InviteJoinEnd.Retired)
                {
                    _chat.Retire();
                }
                else
                {
                    _chat.EndSession();
                }
            }

            Finish(result);
        }

        // The join is idle before the events, so a handler may start the next join at once.
        private void Finish(InviteJoinResult result)
        {
            _step = InviteJoinStep.Idle;
            _request = default;
            _stopAsked = default;
            Ended?.Invoke(result);
            Changed?.Invoke();
        }

        private void Enter(InviteJoinStep step)
        {
            _step = step;
            Changed?.Invoke();
        }

        private TimeSpan Elapsed()
            => TimeSpan.FromMilliseconds(Math.Max(0, _context.Clock.NowMilliseconds - _startedAt));

        private void AbandonOpenRequests()
        {
            var services = _context.Services;
            services.Lobbies.Abandon(_lobbyRequest);
            services.Networks.Abandon(_networkRequest);
            _lobbyRequest = RequestId.None;
            _networkRequest = RequestId.None;
        }

        private void DetachNetwork(PartyMatchNetwork network)
        {
            network.JoinAccepted -= OnJoinAccepted;
            network.JoinRefused -= OnJoinRefused;
            network.ConnectionLost -= OnConnectionLost;
        }

        private void Subscribe()
        {
            var services = _context.Services;
            services.Lobbies.RequestCompleted += OnLobbyRequestCompleted;
            services.Lobbies.LobbyLost += OnLobbyLost;
            services.Networks.RequestCompleted += OnNetworkRequestCompleted;
            _context.Connectivity.Changed += OnConnectivityChanged;
        }

        // Unsubscribing twice is harmless, so every end may call it.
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
