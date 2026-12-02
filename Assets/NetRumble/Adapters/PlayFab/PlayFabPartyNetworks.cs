// NetRumble's Party networks over the PlayFab adapter's Party network: make, publish, join and leave the network of a
// lobby. Ported from Godot NetRumble party_service.gd and net_manager.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform;
using NetRumble.Platform.Networking;
using IMonotonicClock = NetRumble.Platform.IMonotonicClock;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// Reads the end of a Party network's leave: true, with the PlayFab adapter's result, once the leave's operation
    /// has ended; false while it runs. The Party networks read each leave through this seam,
    /// so a development run can plant a leave that the PlayFab adapter could not confirm.
    /// </summary>
    internal delegate bool PartyLeaveEndRead(OperationHandle leave, out KitResult ended);

    /// <summary>
    /// NetRumble's Party networks (<see cref="IPartyNetworks"/>) over
    /// the PlayFab adapter's Party network (<see cref="PartyNetwork"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Requests.</b> Each call that waits returns a <see cref="RequestId"/> at once, and <see cref="Update"/>
    /// starts its work in the PlayFab adapter. Each request gets exactly one answer, from <see cref="Update"/>,
    /// unless the caller gave it back. At its deadline, a request ends with <see cref="PlatformStatus.TimedOut"/>.
    /// </para>
    /// <para>
    /// <b>One network at a time.</b> The PlayFab adapter runs one Party network at a time. A <see cref="PrepareHost"/>
    /// or a
    /// <see cref="Join"/> waits while the last network ends after its leave, and fails while another network is held.
    /// </para>
    /// <para>
    /// <b>The step before a network.</b> A <see cref="PrepareHost"/> or a <see cref="Join"/> first
    /// brings the local player into Party (<see cref="PartyPresence"/>), inside its deadline.
    /// The online entry has checked the multiplayer privilege before that, with the system window.
    /// </para>
    /// <para>
    /// <b>The host.</b> <see cref="PrepareHost"/> needs the lobby's owner. It makes the network with the invitation ID,
    /// and answers Ok when the PlayFab adapter has connected it. <see cref="Publish"/> writes the descriptor in the
    /// lobby property <c>party_descriptor</c> with the caller's change, in one checked update of the lobby service.
    /// When Party moves the network to another server, the adapter writes the new descriptor again,
    /// with the time of the last publish. A failure there shows only as a later failed join.
    /// </para>
    /// <para>
    /// <b>A guest.</b> <see cref="Join"/> waits for the descriptor in the lobby's view,
    /// for at most the descriptor's wait from its first look, inside its deadline, as Godot does.
    /// A lobby that shows none in that time ends the join with <see cref="NetworkResult.DescriptorMissing"/>:
    /// the host left, or never published its network. Then the join pins the lobby's owner as the host,
    /// joins the network, and answers Ok when the host's player is in the network too.
    /// </para>
    /// <para>
    /// <b>The end of a network.</b> The PlayFab adapter ends a network with one reason. During a match,
    /// the transport turns it into a <see cref="ConnectionEnd"/>: <see cref="ConnectionEndReason.ConnectivityLost"/>
    /// when the device stayed offline for the grace of an established session (<see cref="NetworkSettings"/>),
    /// <see cref="ConnectionEndReason.Suspended"/> after a suspend, <see cref="ConnectionEndReason.Lost"/> when Party
    /// lost the network or a reliable message found no room, and <see cref="ConnectionEndReason.Failed"/> for every
    /// other reason. On a guest, the host's departure ends the match with <see cref="ConnectionEndReason.HostLeft"/>.
    /// </para>
    /// <para>
    /// <b>Leaves.</b> A leave answers Ok when the PlayFab adapter has ended the network after its leave.
    /// A leave that the PlayFab adapter could not confirm stays owed until a confirmed restart of the multiplayer
    /// services (<see cref="EndAllAfterRestart"/>). A second leave takes the answer of the first.
    /// The start of a leave gives back every open request of the same lobby, and the transport goes quiet.
    /// </para>
    /// <para>
    /// <b>Life.</b> The start-up makes one with the PlayFab adapter's Party network, the inbox that it gave that
    /// network, the Party presence, the lobby service and the descriptor's wait, and calls <see cref="Update"/> once a
    /// frame, after the PlayFab adapter's pump and after the update of the lobby service. When the PlayFab adapter has
    /// shut down, every network counts as ended. Use it on the main thread only. It writes no log line, and no result
    /// names a player.
    /// </para>
    /// </remarks>
    public sealed partial class PlayFabPartyNetworks : IPartyNetworks
    {
        private const string ConnectivityLostDetail = "The PlayFab adapter: the device stayed offline for the grace "
            + "period.";
        private const string SuspendedDetail = "The PlayFab adapter: the platform suspended the game.";
        private const string ConnectionLostDetail = "The PlayFab adapter: Party lost the network.";
        private const string MessageRefusedDetail = "The PlayFab adapter: a reliable message found no room in the "
            + "inbox.";
        private const string PlayerRemovedDetail = "The PlayFab adapter: Party took the local player out of the "
            + "network.";
        private const string OtherEndDetail = "The PlayFab adapter ended the network.";
        private const string NoDescriptorDetail =
            "The lobby showed no Party descriptor within the wait: the host left, or never published its network.";

        private readonly PartyNetwork _kit;
        private readonly PartyInbox _inbox;
        private readonly PartyPresence _presence;
        private readonly ILobbies _lobbies;
        private readonly IMonotonicClock _clock;
        private readonly TimeSpan _descriptorWait;
        private readonly PartyLeaveEndRead _readLeaveEnd;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private readonly List<Request> _requests = new List<Request>();
        private readonly List<Network> _networks = new List<Network>();
        private readonly List<Network> _ended = new List<Network>();
        private readonly List<(RequestId Request, NetworkResult Result)> _answers =
            new List<(RequestId, NetworkResult)>();
        private readonly Predicate<Request> _isDone;
        private readonly Predicate<Network> _isNetworkSettled = network => network.IsSettled;
        private Network? _current;

        // The network that the PlayFab adapter ended in its pump. The next update ends it.
        private Network? _endedInPump;
        private long _lastRequest;
        private bool _updating;

        /// <param name="kit">The PlayFab adapter's Party network.</param>
        /// <param name="inbox">The inbox that the start-up gave the PlayFab adapter's Party network as its
        /// receiver.</param>
        /// <param name="presence">The local player in Party.</param>
        /// <param name="lobbies">The lobby service, whose lobbies the networks belong to.</param>
        /// <param name="clock">The clock of every deadline.</param>
        /// <param name="descriptorWait">
        /// How long a guest's <see cref="Join"/> waits for the descriptor in the lobby,
        /// from its first look, inside the request's deadline. The start-up gives the
        /// descriptor's wait of the online time budgets, so the wait has one source.
        /// </param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The descriptor's wait is not positive.</exception>
        /// <exception cref="InvalidOperationException">The PlayFab adapter refused the adapter's listener.</exception>
        public PlayFabPartyNetworks(
            PartyNetwork kit,
            PartyInbox inbox,
            PartyPresence presence,
            ILobbies lobbies,
            IMonotonicClock clock,
            TimeSpan descriptorWait)
            : this(kit, inbox, presence, lobbies, clock, descriptorWait, ReadKitLeaveEnd)
        {
        }

        /// <param name="kit">The PlayFab adapter's Party network.</param>
        /// <param name="inbox">The inbox that the start-up gave the PlayFab adapter's Party network as its
        /// receiver.</param>
        /// <param name="presence">The local player in Party.</param>
        /// <param name="lobbies">The lobby service, whose lobbies the networks belong to.</param>
        /// <param name="clock">The clock of every deadline.</param>
        /// <param name="descriptorWait">How long a guest's
        /// <see cref="Join"/> waits for the descriptor in the lobby.</param>
        /// <param name="readLeaveEnd">The read of the end of each leave:
        /// <see cref="ReadKitLeaveEnd"/>, or a planted one.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The descriptor's wait is not positive.</exception>
        /// <exception cref="InvalidOperationException">The PlayFab adapter refused the adapter's listener.</exception>
        internal PlayFabPartyNetworks(
            PartyNetwork kit,
            PartyInbox inbox,
            PartyPresence presence,
            ILobbies lobbies,
            IMonotonicClock clock,
            TimeSpan descriptorWait,
            PartyLeaveEndRead readLeaveEnd)
        {
            _kit = kit ?? throw new ArgumentNullException(nameof(kit));
            _inbox = inbox ?? throw new ArgumentNullException(nameof(inbox));
            _presence = presence ?? throw new ArgumentNullException(nameof(presence));
            _lobbies = lobbies ?? throw new ArgumentNullException(nameof(lobbies));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _descriptorWait = descriptorWait > TimeSpan.Zero
                ? descriptorWait
                : throw new ArgumentOutOfRangeException(
                    nameof(descriptorWait),
                    descriptorWait,
                    "The wait is positive.");
            _readLeaveEnd = readLeaveEnd ?? throw new ArgumentNullException(nameof(readLeaveEnd));
            _isDone = IsDone;

            var added = _kit.Listeners.Add(new Listener(this));

            if (added.Failed)
            {
                throw new InvalidOperationException(KitCallText.Describe("PartyNetwork.Listeners.Add", added));
            }

            _lobbies.RequestCompleted += OnLobbyAnswer;
        }

        private enum Kind : byte
        {
            PrepareHost = 1,
            Join,
            Publish,
            Leave,
        }

        /// <inheritdoc />
        public event Action<RequestId, NetworkResult>? RequestCompleted;

        /// <summary>
        /// True when the adapter holds no network and runs no request:
        /// every network has ended and settled. The online exit reads it, and removes the
        /// local player from Party when it is true, so the other players see a normal leave.
        /// </summary>
        public bool IsIdle
        {
            get
            {
                _thread.Verify();
                return _networks.Count == 0 && _requests.Count == 0;
            }
        }

        /// <summary>
        /// True when the adapter holds networks, and only a confirmed restart of the multiplayer services
        /// can still settle them: the leave of each one is a leave that the PlayFab adapter could not confirm,
        /// the PlayFab adapter runs no leave of it, and each request that is left waits only
        /// for such a network. The online exit reads it after a failed restart.
        /// </summary>
        public bool HoldsOnlyOwedLeaves
        {
            get
            {
                _thread.Verify();

                if (_networks.Count == 0)
                {
                    return false;
                }

                foreach (var network in _networks)
                {
                    if (!network.LeaveOwed || network.HasLeaveOperation || network.IsLeaveRefusedForAMoment)
                    {
                        return false;
                    }
                }

                foreach (var request in _requests)
                {
                    if (!WaitsOnlyForOwedLeave(request))
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        /// <inheritdoc />
        public bool OwesCleanup
        {
            get
            {
                _thread.Verify();

                foreach (var request in _requests)
                {
                    if ((request.Abandoned || request.TimedOut) && !IsSettled(request))
                    {
                        return true;
                    }
                }

                foreach (var network in _networks)
                {
                    if (network.LeaveOwed || (network.LeaveFailed && !network.HasEnded))
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>
        /// The settings of the PlayFab adapter's Party network for NetRumble:
        /// the players of the largest match, the largest message of the match,
        /// and the grace of an established session. Give them to <see cref="PartyNetwork.Create"/>.
        /// </summary>
        /// <param name="maxPlayers">The players of the largest match, the local player included.</param>
        /// <param name="offlineGracePeriod">
        /// How long the device may stay surely offline before the PlayFab adapter ends an established network.
        /// The start-up gives the grace of the online time budgets, so the grace has one source.
        /// </param>
        /// <exception cref="ArgumentOutOfRangeException">A value is out of the PlayFab adapter's range.</exception>
        public static PartyNetworkSettings NetworkSettings(int maxPlayers, TimeSpan offlineGracePeriod)
            => new PartyNetworkSettings()
                .WithMaxPlayers(maxPlayers)
                .WithMaxMessageBytes(MatchTransport.MaxMessageBytes)
                .WithOfflineGracePeriod(offlineGracePeriod);

        /// <inheritdoc />
        /// <exception cref="ArgumentException"><paramref name="invitationId"/> is not a token.</exception>
        public RequestId PrepareHost(LobbyHandle lobby, string invitationId, Deadline deadline)
        {
            _thread.Verify();
            CheckInvitation(invitationId);
            var request = NewRequest(Kind.PrepareHost, deadline, lobby);
            request.InvitationId = invitationId;
            return request.Id;
        }

        /// <inheritdoc />
        /// <exception cref="ArgumentNullException"><paramref name="change"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="change"/> names the descriptor's property.</exception>
        public RequestId Publish(LobbyHandle lobby, LobbyChange change, Deadline deadline)
        {
            _thread.Verify();

            if (change is null)
            {
                throw new ArgumentNullException(nameof(change));
            }

            foreach (var entry in change.Properties)
            {
                if (string.Equals(entry.Key, LobbyKeys.PartyDescriptor, StringComparison.Ordinal))
                {
                    throw new ArgumentException(
                        "The change does not name the property of the Party descriptor.",
                        nameof(change));
                }
            }

            var request = NewRequest(Kind.Publish, deadline, lobby);
            request.Change = change;
            request.Budget = deadline.Remaining(_clock);
            return request.Id;
        }

        /// <inheritdoc />
        /// <exception cref="ArgumentException"><paramref name="invitationId"/> is not a token.</exception>
        public RequestId Join(LobbyHandle lobby, string invitationId, Deadline deadline)
        {
            _thread.Verify();
            CheckInvitation(invitationId);
            var request = NewRequest(Kind.Join, deadline, lobby);
            request.InvitationId = invitationId;
            return request.Id;
        }

        /// <inheritdoc />
        public RequestId Leave(LobbyHandle lobby, Deadline deadline)
        {
            _thread.Verify();
            var request = NewRequest(Kind.Leave, deadline, lobby);
            var network = FindNetwork(lobby);
            request.Network = network;

            // From the start of its leave, the network's transport goes quiet,
            // and the open requests of the lobby count as given back.
            GiveBackOpenRequests(lobby, request);

            if (network is { HasEnded: false, Leave: null })
            {
                network.Leave = request;
                BeginLeaving(network);
            }

            return request.Id;
        }

        /// <inheritdoc />
        public bool TryGetPeerKey(LobbyHandle lobby, int peerId, out PlayerKey player)
        {
            _thread.Verify();

            for (var index = 0; index < _networks.Count; index++)
            {
                var network = _networks[index];

                if (network.Lobby == lobby && network.IsHeld && !network.IsLeaving && !network.HasEnded)
                {
                    return network.Transport.TryGetKey(peerId, out player);
                }
            }

            player = PlayerKey.None;
            return false;
        }

        /// <inheritdoc />
        public bool IsSettled(LobbyHandle lobby)
        {
            _thread.Verify();
            return FindNetwork(lobby) is null;
        }

        /// <inheritdoc />
        public void Abandon(RequestId request)
        {
            _thread.Verify();

            if (FindRequest(request) is { Answered: false, Abandoned: false } open)
            {
                GiveBack(open);
            }
        }

        /// <inheritdoc />
        public bool IsSettled(RequestId request)
        {
            _thread.Verify();
            return FindRequest(request) is not { } found || IsSettled(found);
        }

        /// <summary>
        /// Moves every request forward in the PlayFab adapter, and gives the answers and the events of the frame.
        /// Call it once a frame, after the PlayFab adapter's pump and after the update of the lobby service.
        /// </summary>
        /// <exception cref="InvalidOperationException">A handler of
        /// an answer or of a transport event called it.</exception>
        public void Update()
        {
            _thread.Verify();

            if (_updating)
            {
                throw new InvalidOperationException("A handler of the Party networks called their update.");
            }

            _updating = true;

            try
            {
                _presence.Update();
                EndAllAfterShutdown();
                EndNetworksThatEnded();
                TendLeaves();

                // A request that this loop answers stays in the list until
                // it is settled, so the index loop sees each one once.
                for (var index = 0; index < _requests.Count; index++)
                {
                    Advance(_requests[index]);
                }

                RepublishDescriptor();
                RaiseEvents();
                _requests.RemoveAll(_isDone);
                _networks.RemoveAll(_isNetworkSettled);
            }
            finally
            {
                _updating = false;
            }
        }

        /// <summary>
        /// A restart of the multiplayer services was confirmed: Party cleaned up, so every network from before
        /// the restart is gone. Each network that the adapter still holds ends, as the PlayFab adapter ends it,
        /// with <see cref="NetworkEndReason.LocalPlayerRemoved"/>, and no leave of it stays owed. The next update
        /// answers its leave and tells its transport, and a leave's answer that comes later changes nothing.
        /// </summary>
        /// <remarks>
        /// Call it only for a confirmed restart. The shared cleanup restarts only while no online
        /// session holds a seat, and the PlayFab adapter starts no Party work while its restart runs,
        /// so each network that the adapter holds then is from before the restart.
        /// </remarks>
        internal void EndAllAfterRestart()
        {
            _thread.Verify();

            foreach (var network in _networks)
            {
                network.EndedByRestart = true;
                network.LeaveOwed = false;
                network.LeaveFailed = false;

                if (!network.HasEnded)
                {
                    network.HasEnded = true;
                    network.EndReason = NetworkEndReason.LocalPlayerRemoved;
                    _ended.Add(network);
                }
            }

            _current = null;
        }

        private static void CheckInvitation(string invitationId)
        {
            if (!LobbyProperty.IsToken(invitationId))
            {
                throw new ArgumentException("A Party invitation is a token.", nameof(invitationId));
            }
        }

        // How a network that ended under a working match reads for the player.
        private static ConnectionEnd EndOf(NetworkEndReason reason, KitResult partyFailure) => reason switch
        {
            NetworkEndReason.ConnectivityLost => new ConnectionEnd(
                ConnectionEndReason.ConnectivityLost,
                ConnectivityLostDetail),
            NetworkEndReason.Suspended => new ConnectionEnd(ConnectionEndReason.Suspended, SuspendedDetail),
            NetworkEndReason.ConnectionLost => new ConnectionEnd(
                ConnectionEndReason.Lost,
                ConnectionLostDetail,
                partyFailure.Failed,
                partyFailure.PartyErrorCode,
                partyFailure.RetryMayHelp),
            NetworkEndReason.ReliableMessageRefused => new ConnectionEnd(
                ConnectionEndReason.Lost,
                MessageRefusedDetail),
            NetworkEndReason.LocalPlayerRemoved => new ConnectionEnd(ConnectionEndReason.Failed, PlayerRemovedDetail),
            _ => new ConnectionEnd(ConnectionEndReason.Failed, OtherEndDetail),
        };

        // The change of a publish, with the descriptor in the property party_descriptor.
        private static LobbyChange WithDescriptor(LobbyChange change, string descriptor)
        {
            var properties = new LobbyEntry[change.Properties.Length + 1];
            change.Properties.CopyTo(properties);
            properties[properties.Length - 1] = new LobbyEntry(LobbyKeys.PartyDescriptor, descriptor);
            return new LobbyChange(
                change.Access,
                change.SearchProperties.ToArray(),
                properties,
                change.MemberProperties.ToArray());
        }

        // A request is done when it was answered or given back, and nothing of it is left.
        private bool IsDone(Request request) => (request.Answered || request.Abandoned) && IsSettled(request);

        // A request that got an answer other than TimedOut has left nothing.
        // A request that was given back, or that timed out, is settled once its operation in the PlayFab
        // adapter has ended and the network that it made or leaves has ended with a confirmed end.
        private bool IsSettled(Request request)
        {
            if (request.Answered && !request.TimedOut)
            {
                return true;
            }

            if (!request.Abandoned && !request.TimedOut)
            {
                return false;
            }

            if (request.HasOperation)
            {
                return false;
            }

            return request.Kind == Kind.Publish
                ? !request.Started || _lobbies.IsSettled(request.Inner)
                : request.Network is not { } network || network.IsEndConfirmed;
        }

        // The request has its answer, or was given back, the PlayFab adapter runs nothing of it,
        // and only the owed leave of its network keeps it.
        private static bool WaitsOnlyForOwedLeave(Request request)
            => (request.Answered || request.Abandoned)
                && !request.HasOperation
                && request.Kind != Kind.Publish
                && request.Network is { LeaveOwed: true };

        private Request NewRequest(Kind kind, Deadline deadline, LobbyHandle lobby)
        {
            _lastRequest++;
            var request = new Request(new RequestId(_lastRequest), kind, deadline, lobby);
            _requests.Add(request);
            return request;
        }

        private Request? FindRequest(RequestId request)
        {
            foreach (var found in _requests)
            {
                if (found.Id == request)
                {
                    return found;
                }
            }

            return null;
        }

        // The last network of the lobby that the adapter holds or owes, or null.
        private Network? FindNetwork(LobbyHandle lobby)
        {
            for (var index = _networks.Count - 1; index >= 0; index--)
            {
                if (_networks[index].Lobby == lobby)
                {
                    return _networks[index];
                }
            }

            return null;
        }

        private void GiveBackOpenRequests(LobbyHandle lobby, Request leave)
        {
            foreach (var request in _requests)
            {
                if (request != leave
                    && request.Lobby == lobby
                    && request.Kind != Kind.Leave
                    && !request.Answered
                    && !request.Abandoned)
                {
                    GiveBack(request);
                }
            }
        }

        // The debt counts from this call on. The work in the PlayFab adapter waits
        // for the next update; the lobby service owns a publish's update.
        private void GiveBack(Request request)
        {
            request.Abandoned = true;

            if (request.Kind == Kind.Publish && request.Started && !request.HasInnerOutcome)
            {
                _lobbies.Abandon(request.Inner);
            }
        }

        private void Answer(Request request, PlatformResult outcome, IMatchTransport? transport = null)
            => Answer(request, new NetworkResult(outcome, request.Lobby, transport));

        private void Answer(Request request, NetworkResult result)
        {
            // A request that the caller gave back gets no answer, and its settlement follows its work in the PlayFab
            // adapter.
            if (request.Answered || request.Abandoned)
            {
                return;
            }

            request.Answered = true;
            request.Outcome = result.Outcome;
            request.TimedOut = result.Outcome.Status == PlatformStatus.TimedOut;
            _answers.Add((request.Id, result));
        }

        private bool DeadlinePassed(Request request) => !request.Answered && request.Deadline.HasPassed(_clock);

        private void Advance(Request request)
        {
            switch (request.Kind)
            {
                case Kind.PrepareHost:
                case Kind.Join:
                    AdvanceOpening(request);
                    break;
                case Kind.Publish:
                    AdvancePublish(request);
                    break;
                default:
                    AdvanceLeave(request);
                    break;
            }
        }
    }
}
