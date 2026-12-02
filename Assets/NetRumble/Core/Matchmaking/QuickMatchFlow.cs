// The state machine of one Quick Match: the one place that changes a group's phase and step.
// Ported from Godot NetRumble matchmaking_flow.gd and net_manager.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core.Net;
using NetRumble.Platform;
using NetRumble.Platform.Matchmaking;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    /// <summary>
    /// The state machine of one Quick Match: the one place that changes the phase and the step of a
    /// group, from its opening to its end.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>One end.</b> The flow ends exactly once, with one <see cref="QuickMatchResult"/>, and it
    /// raises <see cref="Ended"/> once. At its end it gives back its open request, and it gives
    /// everything that it holds or made to the shared cleanup: every request that it made, every
    /// ticket, its group lobby and the lobby's network. A request that timed out can still make its
    /// lobby or its network, so the cleanup keeps each request that is not settled, also one that has
    /// its answer. Then the flow closes its seat. Nothing in the end starts the work of a service, so
    /// a sign-out or a suspend can end a flow from its own callback.
    /// </para>
    /// <para>
    /// <b>Deadlines.</b> Each step with work in flight has a deadline: the opening of the group has
    /// one budget for all its requests, and a guest's wait for the owner's state has its own. A
    /// group that gathers waits for people, so it has none, and so do a match that runs and a round
    /// that gathers its players with nothing in flight. A step waits for the answer of one
    /// request, and it takes no other answer. An answer that comes after the step's deadline ends the
    /// step as late, even when the answer worked. Input that comes after a deadline and before the
    /// next tick starts no work: the flow checks the deadline first. A step that the flow leaves while
    /// its request is still out gives that request back to its service.
    /// </para>
    /// <para>
    /// <b>Owner.</b> The owner opens the group: it makes the group lobby, makes the lobby's Party
    /// network, and publishes the network. Then the group gathers. Each change of who is in the group
    /// starts a new attempt: every player is unready again, and the owner tells the members. The
    /// owner's network counts a member's Ready only after the member acknowledged the current
    /// attempt, and it gives a member whose Ready does not count its readiness back. When the exact
    /// admitted group is ready and consented, its size picks the route, once. The owner answers each
    /// member's request for its state, also a request that came before the group gathered, once the
    /// member is proven.
    /// </para>
    /// <para>
    /// <b>Search.</b> A group of 1 to 3 freezes with a new attempt number: the owner closes the group
    /// to newcomers, tells the members, posts the freeze in the group lobby, locks the lobby and waits
    /// for each member's acknowledgement, on the freeze's budget. Then it makes one ticket for the
    /// frozen group and publishes the ticket's ID. Each guest joins that ticket with the time that is
    /// left of the search, which the owner tells it. The search has one budget from the ticket's
    /// creation, for every member. While the group is frozen, the owner's network keeps each member's
    /// Ready and look as they are, and an unready stops the search. Each attempt gives exactly one
    /// result (<see cref="AttemptEnded"/>), once the flow's state shows it.
    /// </para>
    /// <para>
    /// <b>Stop.</b> A cancel, a member that leaves or changes, a failure or the end of the search's
    /// time stops the attempt, once, with its reason. Before the ticket exists, the owner restores the
    /// group at once. With a ticket, the owner first asks the service to cancel it. The stop is
    /// binding: a match that comes after it, also one that came before the owner saw the stop, closes
    /// the group, and nobody joins it. The group stays closed until the service's clean-up of the
    /// ticket is done, on the budget of a clean-up. Then the owner restores the same lobby: the reason,
    /// everyone unready, the unlock. The restore writes nothing while an earlier request of the flow
    /// can still change the lobby, such as a lock that the stop gave back, so a late lock never lands
    /// on the restored gathering. A restore that is not confirmed, once none of its work runs any
    /// more, waits for the owner's retry or leave, with no deadline, as in Godot; while its work may
    /// still run, it ends at once. Each guest
    /// follows the owner's stop, each step of it on that step's budget. A new owner of the group lobby
    /// ends the group in each of these phases.
    /// </para>
    /// <para>
    /// <b>Private start.</b> A full group of four cannot search, so it starts a private match in its
    /// own lobby, with no ticket (<see cref="PrivateStart"/>). The owner freezes the group as for a
    /// search, on the private start's one budget, which also covers the switch and every member's
    /// reading of it. It switches the locked lobby to private in one checked update and reads it
    /// back. Each member reads the switch and acknowledges it, and then the owner commits the start.
    /// Before the switch, a cancel or a stop restores the group as after a stopped search. From the
    /// switch on, the owner cannot cancel: a stop waits for the switch's answer, and then the owner
    /// undoes the switch. Only a confirmed undo gives the group its gathering again; any other answer
    /// ends the Quick Match. Each guest follows the start on its own budget, and asks the owner once
    /// when the budget passes.
    /// </para>
    /// <para>
    /// <b>Move into the match.</b> A found match is joined at the next tick, through the matched
    /// ticket, on the join's budget (<see cref="ArrangedHandoff"/>). Until the join answers, the
    /// owner's cancel, a leave or a retire gives the join back, and the service leaves the lobby that
    /// a late answer makes. Then the move has one budget, from the confirmed join: this player posts
    /// its marks, and it waits only for its own group and the owner of the match's lobby. It leaves
    /// the old group's network, and only a confirmed leave counts. The owner of the match's lobby
    /// makes the match's network and publishes it; each other player joins it and waits for its
    /// admission. Then each player marks that it is done with its old group. It keeps its old group
    /// lobby, unread, until the Quick Match ends and the shared cleanup leaves it, because a leave of
    /// a lobby during the move can stall every lobby notification of the player on a console.
    /// </para>
    /// <para>
    /// <b>First start.</b> The play session's first match starts with the players that its host
    /// chose (<see cref="FirstStart"/>). The host of a matched lobby admits the players who arrive,
    /// and it chooses the two to four who are present and done with their old groups, with no wait
    /// for a fourth; the host of a private match starts with its four. The host locks the lobby,
    /// reads everything again, publishes the choice and commits, on one budget taken at the choice,
    /// and it raises <see cref="MatchCommitted"/> with the gate of the chosen players
    /// (<see cref="FirstMatchCohort"/>). Each other player follows once it reads the choice that
    /// names it and its whole group. A chosen player lost before the match runs ends the Quick
    /// Match; a player who arrives after the choice is turned away.
    /// </para>
    /// <para>
    /// <b>Rounds.</b> After the first match, the session is an ordinary hosted session
    /// (<see cref="RematchRounds"/>). Back in the lobby, the host opens the next round, and each
    /// other player waits for the host's return. The round takes only invited players, and it
    /// starts once two to four current players are ready: the host closes it and commits it. A
    /// new owner of the play lobby, or the loss of its host, ends the Quick Match in every phase
    /// of the session.
    /// </para>
    /// <para>
    /// <b>Guest.</b> A guest comes into a group that it already joined, with that group's network. It
    /// follows the owner's state (<see cref="OwnerStateFollower"/>), and it asks for that state when
    /// it does not know it. It takes the owner's messages only while the host of its network is
    /// proven the owner of the group lobby, and it ends the group when the lobby shows another
    /// owner. When its wait for the owner's state has passed, nothing that comes later syncs it. In
    /// the same way, when a frozen guest's wait for the owner's search has passed, nothing that comes
    /// later gives it the time of the search.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread. The services raise their events
    /// there, from their own update.
    /// </para>
    /// <para>
    /// Each phase has its own file, QuickMatchFlow.Phase.cs.
    /// </para>
    /// </remarks>
    internal sealed partial class QuickMatchFlow : IPlayerChoiceRules
    {
        // The attempt of a member that acknowledged none, as GroupSeat reads it. Attempt 0 is a real attempt.
        private const int NoAcknowledgement = -1;

        private readonly FlowContext _context;
        private readonly OnlineSeat _seat;
        private readonly OwnerStateFollower? _follower;

        // The clock's reading when the flow began. The diagnostics of the move count their times from it.
        private readonly long _beganAtMilliseconds;

        // The rules for each newcomer to a network that this flow hosts. They ask the play session, once there is one.
        private readonly NewcomerRules _newcomers;

        // Owner: the last attempt that each member acknowledged, the last state request that the owner
        // answered for each member, and the newest request of each member that the owner could not answer yet.
        private readonly Dictionary<int, int> _gatheringAcks = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _answeredRequests = new Dictionary<int, int>();
        private readonly Dictionary<int, int> _heldRequests = new Dictionary<int, int>();

        // Owner: the attempt that each member named in its held request.
        // A private match answers only a request about its commit.
        private readonly Dictionary<int, int> _heldAttempts = new Dictionary<int, int>();

        // Every request and every ticket that the flow made, also one that has
        // its answer or its result. The end gives each one to the shared cleanup.
        private readonly List<RequestId> _madeLobbyRequests = new List<RequestId>();
        private readonly List<RequestId> _madeNetworkRequests = new List<RequestId>();
        private readonly List<TicketHandle> _madeTickets = new List<TicketHandle>();

        private FlowStep _step;

        // The budget of the step that has work in flight: the opening, the owner's wait for a ticket's clean-up,
        // the restore, or a guest's wait for the owner's stop. A step that waits for people has none.
        private Deadline _stepEnds;

        // The owner's: after this, a cancel without the service's answer counts as unanswered.
        private Deadline _graceEnds;

        // The owner's: the end of a full group's wait for an earlier ticket's clean-up.
        // It is taken at the gathering's first wait, and it stays while an earlier ticket owes clean-up,
        // so a group that readies again gets no new budget. The next search drops it.
        private Deadline? _ticketCleanupEnds;

        // The owner's: why its last attempt stopped, and that attempt, which the group shows through its next attempts.
        private GroupFlowReason _reason;
        private int _reasonAttempt;

        // The request whose answer the step waits for.
        private RequestId _lobbyRequest;
        private RequestId _networkRequest;
        private LobbyHandle _groupLobby;
        private PartyMatchNetwork? _network;
        private GroupComposition? _composition;
        private int _attempt;
        private int _presentedReasonAttempt;
        private QuickMatchView _view;

        // The attempt that runs, or null: a search, or the frozen group of a private start.
        // It has its result once it is null again.
        private SearchAttempt? _search;

        // What only the running private start has, or null. It goes with its attempt.
        private PrivateStart? _private;

        // The move into the match that the search found, from the found match on, or null.
        private ArrangedHandoff? _handoff;

        // True once the move marked that this player is done with its old group:
        // from then, the flow keeps the old group lobby unread until its end,
        // which gives that lobby to the shared cleanup, and the lobby's loss no longer ends the Quick Match.
        private bool _keepsOldGroupLobby;

        // Where the lobby of the play session came from, and how many players its first match starts with.
        private PlayOrigin _playOrigin;
        private int _selectedCount;

        // The play session, from the moment that this player holds the match's network; else null.
        private PlaySession? _session;

        // The play session's first match, until it runs; else null.
        private FirstStart? _firstStart;

        // The play session's rounds, from its first match on,
        // or from the entry of a player invited into a later round; else null.
        private RematchRounds? _rounds;

        // A guest's request for the owner's state that it opened for the ticket's budget, or 0.
        private int _ticketRequest;

        // The owner's wait for a ticket's clean-up after a stop has the budget of an ordinary clean-up.
        private static TimeSpan CleanupBudget => TimeSpan.FromSeconds(OnlineTimeBudgets.MatchCleanupSeconds);

        /// <param name="id">The number of the flow, for the log.</param>
        /// <param name="role">The player's role in the group.</param>
        /// <param name="entry">How the Quick Match began: as the group's owner, or as a guest of a group.</param>
        /// <param name="context">The services, the clock and the setup.</param>
        /// <param name="seat">The open seat of the flow's online session. The flow closes it at its end.</param>
        public QuickMatchFlow(int id, QuickMatchRole role, QuickMatchEntry entry, FlowContext context, OnlineSeat seat)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _seat = seat ?? throw new ArgumentNullException(nameof(seat));
            _beganAtMilliseconds = context.Clock.NowMilliseconds;
            Id = id;
            Role = role;
            Entry = entry;
            _follower = role == QuickMatchRole.Guest ? new OwnerStateFollower(context.Clock) : null;
            _newcomers = new NewcomerRules(this);
            _view = new QuickMatchView { Phase = GroupFlowPhase.Idle, Role = role, Entry = entry, Capacity =
                context.Tuning.Capacity };
        }

        /// <summary>Something that a screen shows changed. Read <see cref="View"/> again.</summary>
        public event Action? Changed;

        /// <summary>The flow ended. Raised once, with the record of the end.</summary>
        public event Action<QuickMatchEndRecord>? Ended;

        /// <summary>
        /// An attempt ended. Raised exactly once for each attempt, with its result,
        /// before <see cref="Ended"/> when the flow ends during the attempt.
        /// </summary>
        public event Action<AttemptResult>? AttemptEnded;

        /// <summary>
        /// The flow committed to a match of its play session:
        /// the first match, or a later round. The start path starts it now.
        /// </summary>
        public event Action<MatchStart>? MatchCommitted;

        /// <summary>
        /// The players of the network that the flow reads changed. <see cref="CollectPlayerKeys"/> gives them again.
        /// </summary>
        public event Action? RosterChanged;

        /// <summary>The number of the flow, for the log.</summary>
        public int Id { get; }

        /// <summary>The player's role in the group.</summary>
        public QuickMatchRole Role { get; }

        /// <summary>How the Quick Match began.</summary>
        public QuickMatchEntry Entry { get; }

        /// <summary>The phase of the flow.</summary>
        public GroupFlowPhase Phase { get; private set; }

        /// <summary>True once the flow ended.</summary>
        public bool HasEnded => _step == FlowStep.Ended;

        /// <summary>What the screens show now.</summary>
        public QuickMatchView View => _view;

        /// <summary>
        /// The match network that the flow reads now: the play session's, or the group's. Null before
        /// the group's network opened, and once the flow ended. Its roster is the lobby's.
        /// </summary>
        public IMatchNetwork? Network => HasEnded ? null : _network;

        /// <summary>The owner opens the group: it asks for the group lobby, within the budget of the entry.</summary>
        public void BeginAsOwner()
        {
            SubscribeServices();
            _stepEnds = Deadline.After(_context.Clock, _context.Tuning.Entry);
            _lobbyRequest = _context.Services.Lobbies.Create(
                LobbyControls.GroupLobby(_context.Setup.GameMode.ModeType, _context.Setup.BuildId, _context.Tuning),
                LobbyControls.GroupMemberProperties(),
                _stepEnds);
            _madeLobbyRequests.Add(_lobbyRequest);
            MoveTo(GroupFlowPhase.CreatingStaging, FlowStep.CreatingLobby);
        }

        /// <summary>
        /// A guest comes into a group that it joined, with the group's network. It reads the group
        /// lobby, and it asks the owner for its state when the lobby does not say it.
        /// </summary>
        public void BeginAsGuest(LobbyHandle groupLobby, PartyMatchNetwork network)
        {
            if (network is null)
            {
                throw new ArgumentNullException(nameof(network));
            }

            SubscribeServices();
            _groupLobby = groupLobby;
            AttachNetwork(network);
            Phase = GroupFlowPhase.Gathering;
            _step = FlowStep.Syncing;
            ReconcileGroupLobby();
            if (!HasEnded && !_follower!.IsSynced)
            {
                RequestOwnerState();
            }
        }

        /// <summary>
        /// A player invited into a later round comes into it, with the round's lobby and network, whose
        /// host admitted it. The host is in the lobby already, and the player waits for the round's
        /// start. A lobby that shows another owner than the one that the invitation named ends the
        /// Quick Match at once.
        /// </summary>
        public void BeginAsRematchGuest(LobbyHandle lobby, PartyMatchNetwork network, InviteDestination destination)
        {
            SubscribeServices();
            _session = PlaySession.Replacement(lobby, network, destination);
            _playOrigin = _session.Origin;
            _rounds = new RematchRounds(_session, _context, destination.Round, hostReturned: true);
            AttachNetwork(network);
            MoveTo(GroupFlowPhase.RematchGathering, FlowStep.RoundOpen);
            if (!HasEnded && _context.Services.Lobbies.TryRead(lobby, out var view) && _session.IsOwnerChanged(view))
            {
                End(QuickMatchResult.Of(QuickMatchEnd.MatchOwnerChanged));
            }
        }

        /// <summary>
        /// The player pressed Ready, or took it back. Changes nothing while the player may not change it.
        /// </summary>
        public void SetReady(bool ready)
        {
            if (!HasEnded && _network is not null && _view.AllowsCustomization)
            {
                _network.PublishLocalReady(ready);
            }
        }

        /// <summary>
        /// The player chose the look of the ship. Changes nothing while the player may not change it.
        /// </summary>
        public void SetAppearance(int colorId, int styleId)
        {
            if (!HasEnded && _network is not null && _view.AllowsCustomization)
            {
                _network.PublishLocalAppearance(colorId, styleId);
            }
        }

        /// <summary>A screen showed the reason of <paramref name="attempt"/>, so no screen shows it again.</summary>
        public void MarkReasonPresented(int attempt)
        {
            if (!HasEnded && attempt > _presentedReasonAttempt)
            {
                _presentedReasonAttempt = attempt;
                PublishView();
            }
        }

        /// <summary>
        /// The player leaves. The flow ends with no message. A guest that leaves during a search tells
        /// the owner first, so that the owner stops the search with the reason that a player left, and
        /// does not read the departure as a change of the group.
        /// </summary>
        public void Leave()
        {
            LeaveAs(QuickMatchEnd.Left);
        }

        /// <summary>
        /// A newer online session takes this flow's place, for an invitation. The flow ends with no
        /// message, as with <see cref="Leave"/>, with its own end, <see cref="QuickMatchEnd.Replaced"/>.
        /// </summary>
        public void Replace()
        {
            LeaveAs(QuickMatchEnd.Replaced);
        }

        /// <summary>
        /// The owner cancels. A search stops, and the group gathers again once the service answers the
        /// cancel. A private start that has not asked for its switch stops, and the group gathers again.
        /// A found match ends the group while its join has not started or has not answered yet: the
        /// join is given back, and nobody of this player joins that match. Changes nothing while the
        /// player may not cancel (<see cref="QuickMatchView.IsCancellable"/>): a private start cannot
        /// cancel from its switch on, and a move into a match cannot cancel once its join answered.
        /// </summary>
        public void Cancel()
        {
            if (HasEnded || !_view.IsCancellable)
            {
                return;
            }

            if (Phase == GroupFlowPhase.Matched || Phase == GroupFlowPhase.JoiningArranged)
            {
                if (!EndIfHandoffOverdue())
                {
                    End(QuickMatchResult.Of(QuickMatchEnd.MatchAbandoned));
                }

                return;
            }

            if (Phase == GroupFlowPhase.PrivatePreparing)
            {
                if (!StopPrivateIfOverdue())
                {
                    StopPrivate(GroupFlowReason.PrivateStartCancelled);
                }

                return;
            }

            StopAttempt(GroupFlowReason.SearchCancelled);
        }

        /// <summary>
        /// The owner tries the restore of the group again, after a restore that was not confirmed. The
        /// retry has a new restore budget. Changes nothing at any other step.
        /// </summary>
        public void RetryRestore()
        {
            if (HasEnded || _step != FlowStep.RestoreFailed || _search is not { } search)
            {
                return;
            }

            BeginRestore(search);
        }

        /// <summary>
        /// The player is back in the lobby after a match of the play session. The host clears the
        /// match's rows, every player unready, and opens the next round: it publishes the round's
        /// phase and unlocks the lobby, on the restore's budget, and only then does its network take
        /// players. Another player waits for the host's return, on the host's budget for it, and may
        /// leave meanwhile. A lobby whose owner moved while the match ran ends the Quick Match now, as
        /// a closed match. Changes nothing outside a match.
        /// </summary>
        public void ReturnToLobby()
        {
            if (HasEnded
                || Phase != GroupFlowPhase.Gameplay
                || _rounds is not { } rounds
                || _session is not { } session)
            {
                return;
            }

            if (_context.Services.Lobbies.TryRead(session.Lobby, out var lobby) && session.IsOwnerChanged(lobby))
            {
                End(QuickMatchResult.Of(QuickMatchEnd.MatchOwnerChanged));
                return;
            }

            if (session.IsHost)
            {
                // The host clears the match's rows first, every player unready, as Godot's host does
                // on its way back to the lobby: the round starts only once each player readied again.
                session.Network.ResetForNextMatch();
                if (HasEnded)
                {
                    return;
                }

                rounds.BeginNextRound();
                BeginReopen(session, rounds);
                return;
            }

            rounds.AwaitHost();
            _stepEnds = Deadline.After(_context.Clock, _context.Tuning.HostReturn);
            MoveTo(GroupFlowPhase.RematchGathering, FlowStep.AwaitingHostReturn);
            if (!HasEnded)
            {
                ReadHostReturn(session, rounds);
            }
        }

        /// <summary>
        /// A sign-out, a change of account or a suspend. The flow ends with no message, because that
        /// event shows its own. Starts no work of a service.
        /// </summary>
        public void Retire() => End(QuickMatchResult.Of(QuickMatchEnd.Retired));

        /// <summary>
        /// Gives the keys of the players of the network that the flow reads now: the play session's, or
        /// the group's. The chat shows the texts of these players only. Allocates nothing.
        /// </summary>
        public void CollectPlayerKeys(List<PlayerKey> keys)
        {
            keys.Clear();
            if (Network is not { } network)
            {
                return;
            }

            foreach (var player in network.Players)
            {
                if (TryGetPlayerKey(player.PeerId, out var key))
                {
                    keys.Add(key);
                }
            }
        }

        /// <summary>
        /// Gets the key of the player of <paramref name="peerId"/> in the network that the flow reads
        /// now, from the player's authenticated Party endpoint. False while the network does not know
        /// it yet, and once the flow ended. Allocates nothing.
        /// </summary>
        public bool TryGetPlayerKey(int peerId, out PlayerKey key)
        {
            if (Network is null)
            {
                key = PlayerKey.None;
                return false;
            }

            return _context.Services.Networks.TryGetPeerKey(_session?.Lobby ?? _groupLobby, peerId, out key);
        }

        /// <summary>
        /// Gives the lobbies that the flow holds now, the same ones that a lost lobby is checked against:
        /// the group's, the found match's while the flow moves into it,
        /// and the play session's. Nothing after the end. Allocates nothing.
        /// </summary>
        public void CollectHeldLobbies(List<LobbyHandle> lobbies)
        {
            lobbies.Clear();
            if (HasEnded)
            {
                return;
            }

            AddHeldLobby(lobbies, _groupLobby);
            AddHeldLobby(lobbies, _handoff?.Lobby ?? LobbyHandle.None);
            AddHeldLobby(lobbies, _session?.Lobby ?? LobbyHandle.None);
        }

        /// <summary>Checks the deadlines of the step. Call it once at each fixed step. Allocates nothing.</summary>
        public void Tick()
        {
            if (HasEnded)
            {
                return;
            }

            if (Phase == GroupFlowPhase.CreatingStaging && _stepEnds.HasPassed(_context.Clock))
            {
                End(QuickMatchResult.Of(QuickMatchEnd.EntryTimedOut));
                return;
            }

            if (_step == FlowStep.Matched)
            {
                BeginArrangedJoin();
                return;
            }

            if (_session is not null && IsPlayStep(_step))
            {
                TickPlay();
                return;
            }

            if (_handoff is not null)
            {
                TickHandoff();
                return;
            }

            if (_search is { } search)
            {
                TickSearch(search);
                if (HasEnded)
                {
                    return;
                }
            }

            if (_step == FlowStep.AwaitingTicketCleanup)
            {
                TickTicketCleanupWait();
                if (HasEnded)
                {
                    return;
                }
            }

            if (_follower is null || EndIfOwnerSilent())
            {
                return;
            }

            if (_step == FlowStep.Following && _private is { } start)
            {
                TickPrivateFollowing(start);
            }

            if (_follower.IsRequestOverdue)
            {
                var askedForTicket = _ticketRequest != 0 && _follower.PendingRequest == _ticketRequest;
                _follower.CloseRequest();
                _ticketRequest = 0;
                if (askedForTicket && IsWaitingToJoinTicket())
                {
                    AskOwnerToStop();
                }
                else
                {
                    ReconcileGuestTicket();
                }
            }
        }

        // A guest that the owner's search waits for: it has no ticket yet, while the owner's ticket searches.
        // A guest that joined the ticket on the owner's broadcast while its own request was
        // out waits for nothing, and so does a guest whose own part of the attempt is over.
        private bool IsWaitingToJoinTicket()
            => _search is { HasTicket: false, IsStopping: false }
                && (Phase == GroupFlowPhase.JoiningTicket || Phase == GroupFlowPhase.Searching);

        // --- The end -----------------------------------------------------------

        // The player's leave, with its silent end: Left, or Replaced when a newer online session takes the
        // flow's place. A guest that leaves during a search tells the owner first, so that the owner stops the
        // search with the reason that a player left, and does not read the departure as a change of the group.
        private void LeaveAs(QuickMatchEnd end)
        {
            if (!HasEnded
                && Role == QuickMatchRole.Guest
                && QuickMatchPhases.IsSearching(Phase)
                && _network is not null)
            {
                _network.GroupFlow.SendLeave(_attempt);
            }

            End(QuickMatchResult.Of(end));
        }

        // The one end of the flow. An attempt that still runs gets its one result here,
        // with the reason of its stop once that is known.
        private void End(QuickMatchResult result)
            => End(result, _search?.EndedResult());

        // The flow gives back its open request. Every request and every ticket that the flow made, the group lobby
        // and its network go to the shared cleanup, and the seat closes. A request that has its answer goes too: one
        // that timed out can still make its lobby or its network, and the cleanup keeps it for this player until the
        // service settles it. The cleanup releases each ticket, so nobody joins a match of it. The attempt's result and
        // the flow's end come last, so that nothing that hears of them finds the flow in a search without its attempt.
        private void End(QuickMatchResult result, AttemptResult? attemptResult)
        {
            if (HasEnded)
            {
                return;
            }

            var record = new QuickMatchEndRecord(Id, Role, Entry, Phase, _attempt, _rounds?.Round ?? 0, result);
            AbandonOpenRequest();
            _search = null;
            _step = FlowStep.Ended;
            Phase = GroupFlowPhase.Leaving;

            // A first match that has not run yet may not start any more:
            // its director finds it never whole, and cancels it.
            _firstStart?.Cohort?.Close();
            UnsubscribeServices();
            DetachNetwork();

            var handOver = new SessionHandOver();
            foreach (var request in _madeLobbyRequests)
            {
                handOver.AddLobbyRequest(request);
            }

            foreach (var request in _madeNetworkRequests)
            {
                handOver.AddNetworkRequest(request);
            }

            foreach (var ticket in _madeTickets)
            {
                handOver.AddTicket(ticket);
            }

            handOver.AddLobby(_groupLobby);
            handOver.AddLobby(_handoff?.Lobby ?? LobbyHandle.None);
            handOver.AddLobby(_session?.Lobby ?? LobbyHandle.None);
            _heldRequests.Clear();
            _heldAttempts.Clear();
            _seat.Close(handOver);

            if (attemptResult is { } attempt)
            {
                AttemptEnded?.Invoke(attempt);
            }

            Ended?.Invoke(record);
        }

        private void MoveTo(GroupFlowPhase phase, FlowStep step)
        {
            Phase = phase;
            _step = step;
            ReportStep();
            PublishView();
        }

        // --- The diagnostics of the move -----------------------------------------

        // The phases whose steps, lobby reads and verdicts go to the diagnostics: from the found match until the first
        // match runs, and the start of each match. Never a step of the gathering, the search or a round's lobby.
        private static bool IsMovePhase(GroupFlowPhase phase)
            => phase == GroupFlowPhase.Matched
                || phase == GroupFlowPhase.JoiningArranged
                || phase == GroupFlowPhase.ArmingHandoff
                || phase == GroupFlowPhase.SwitchingTransport
                || phase == GroupFlowPhase.AdmittingCohort
                || phase == GroupFlowPhase.CommittingStart
                || phase == GroupFlowPhase.Gameplay;

        // The time since this flow began.
        private long FlowMilliseconds() => _context.Clock.NowMilliseconds - _beganAtMilliseconds;

        // The lobby of the match that the move joined, or of the play session.
        private bool IsMatchLobby(LobbyHandle lobby)
            => lobby == (_session?.Lobby ?? LobbyHandle.None) || lobby == (_handoff?.Lobby ?? LobbyHandle.None);

        private void ReportStep()
        {
            if (IsMovePhase(Phase))
            {
                _context.Setup.MoveDiagnostics.MoveStepped(new MoveStepRecord(Id, Phase, _step, FlowMilliseconds()));
            }
        }

        // What the match's lobby shows now: counts and words only, against the owner that the move or the session kept.
        private void ReportMatchLobby()
        {
            var lobby = _session?.Lobby ?? _handoff?.Lobby ?? LobbyHandle.None;
            if (lobby.IsNone || !IsMovePhase(Phase) || !_context.Services.Lobbies.TryRead(lobby, out var view))
            {
                return;
            }

            var matchId = _session?.MatchId ?? _handoff?.MatchId ?? string.Empty;
            var keptOwner = _session?.Owner ?? _handoff?.Owner ?? PlayerKey.None;
            var peers = _session?.Network.Players.Count ?? 0;
            var facts = MatchLobbyFacts.Read(view, matchId, keptOwner, peers);
            _context.Setup.MoveDiagnostics.MatchLobbyRead(new MatchLobbyRecord(Id, _step, facts, FlowMilliseconds()));
        }

        private void ReportVerdict(MoveJudge judge, string verdict, MoveWait wait)
        {
            if (IsMovePhase(Phase))
            {
                _context.Setup.MoveDiagnostics.MoveJudged(
                    new MoveVerdictRecord(Id, _step, judge, verdict, wait, FlowMilliseconds()));
            }
        }

        private void PublishView()
        {
            var restoreFailed = _step == FlowStep.RestoreFailed;
            var view = new QuickMatchView
            {
                Phase = Phase,
                Role = Role,
                Entry = Entry,
                Capacity = _context.Tuning.Capacity,
                IsSynced = _follower?.IsSynced ?? true,
                IsCancellable = Role == QuickMatchRole.Owner
                    && (IsOwnersSearchPhase(Phase)
                        || Phase == GroupFlowPhase.Matched
                        || Phase == GroupFlowPhase.JoiningArranged
                        || (Phase == GroupFlowPhase.PrivatePreparing && _private is { IsSwitchAsked: false })),
                IsArrangedHost = _handoff is { IsArrangedOwner: true },
                Origin = _playOrigin,
                SelectedCount = _selectedCount,
                Round = _rounds?.Round ?? 0,
                HostReturned = _rounds?.HostReturned ?? false,
                Reason = _follower?.Reason ?? _reason,
                ReasonAttempt = _follower?.ReasonAttempt ?? _reasonAttempt,
                PresentedReasonAttempt = _presentedReasonAttempt,
                RestoreFailed = restoreFailed,
                CancelUnanswered = _step == FlowStep.CancelUnanswered || _step == FlowStep.HeldForCleanup,
                IsClosedToNewPlayers = _session is { IsHost: true, Network: { IsAcceptingJoins: false } },
                Activity = TakesNewPlayers()
                    ? QuickMatchActivity.For(Phase, restoreFailed, _groupLobby, OpenRoundLobby())
                    : QuickMatchActivity.NotJoinable,
            };

            if (view == _view)
            {
                return;
            }

            _view = view;
            Changed?.Invoke();
        }

        // The network that the flow reads takes new players: the host's own admission, or on a guest the host's
        // admission that its network mirrors. The activity offers a lobby only then, as Godot's social snapshot does.
        private bool TakesNewPlayers() => _network is { IsAcceptingJoins: true };

        // The play lobby while its round takes invited players: the host's open round,
        // or a round whose host this player saw return. Else none, also while a round opens or closes.
        private LobbyHandle OpenRoundLobby()
            => _step == FlowStep.RoundOpen && _session is { } session ? session.Lobby : LobbyHandle.None;

        private void SubscribeServices()
        {
            var services = _context.Services;
            services.Lobbies.RequestCompleted += OnLobbyRequestCompleted;
            services.Lobbies.LobbyChanged += OnLobbyChanged;
            services.Lobbies.LobbyLost += OnLobbyLost;
            services.Networks.RequestCompleted += OnNetworkRequestCompleted;
            services.Tickets.TicketChanged += OnTicketChanged;
        }

        private void UnsubscribeServices()
        {
            var services = _context.Services;
            services.Lobbies.RequestCompleted -= OnLobbyRequestCompleted;
            services.Lobbies.LobbyChanged -= OnLobbyChanged;
            services.Lobbies.LobbyLost -= OnLobbyLost;
            services.Networks.RequestCompleted -= OnNetworkRequestCompleted;
            services.Tickets.TicketChanged -= OnTicketChanged;
        }

        private void AttachNetwork(PartyMatchNetwork network)
        {
            _network = network;
            network.RosterChanged += OnRosterChanged;
            network.PlayerLeft += OnPlayerLeft;
            network.ConnectionLost += OnConnectionLost;
            network.JoinAccepted += OnJoinAccepted;
            network.JoinRefused += OnJoinRefused;
            network.JoinAdmissionChanged += OnJoinAdmissionChanged;
            network.GroupFlow.AckReceived += OnAckReceived;
            network.GroupFlow.LeaveReceived += OnLeaveReceived;
            network.GroupFlow.StateRequested += OnStateRequested;
            network.GroupFlow.PhaseReceived += OnPhaseReceived;
            network.MatchStateChanged += OnMatchStateReceived;
        }

        // The match network stops reading the transport. The shared cleanup leaves the network itself.
        private void DetachNetwork()
        {
            var network = _network;
            if (network is null)
            {
                return;
            }

            network.RosterChanged -= OnRosterChanged;
            network.PlayerLeft -= OnPlayerLeft;
            network.ConnectionLost -= OnConnectionLost;
            network.JoinAccepted -= OnJoinAccepted;
            network.JoinRefused -= OnJoinRefused;
            network.JoinAdmissionChanged -= OnJoinAdmissionChanged;
            network.GroupFlow.AckReceived -= OnAckReceived;
            network.GroupFlow.LeaveReceived -= OnLeaveReceived;
            network.GroupFlow.StateRequested -= OnStateRequested;
            network.GroupFlow.PhaseReceived -= OnPhaseReceived;
            network.MatchStateChanged -= OnMatchStateReceived;
            network.Dispose();
            _network = null;
        }

        // The rules for each newcomer to a network that this flow hosts. A play session's host takes the players
        // of its first match, or the invited players of an open round, by its own rules; every other network
        // takes each newcomer that passes the handshake, as the group's own network did while it gathered.
        private Admission JudgeNewcomer(int peerId)
        {
            if (HasEnded || _session is not { IsHost: true })
            {
                return Admission.Admit;
            }

            if (_firstStart is { } start)
            {
                var admission = start.JudgeArrival(peerId, out var wait);
                ReportVerdict(
                    MoveJudge.Arrival,
                    admission.Verdict == AdmissionVerdict.Refuse
                        ? admission.Reason.ToString()
                        : admission.Verdict.ToString(),
                    wait);
                return admission;
            }

            return _rounds is { } rounds && _step == FlowStep.RoundOpen
                ? rounds.JudgeNewcomer(peerId)
                : Admission.Refuse(JoinRefusalReason.MatchInProgress);
        }

        private sealed class NewcomerRules : IAdmissionRules
        {
            private readonly QuickMatchFlow _flow;

            public NewcomerRules(QuickMatchFlow flow) => _flow = flow;

            public Admission Judge(int peerId) => _flow.JudgeNewcomer(peerId);
        }

        private enum OwnerProof : byte
        {
            Pending,
            Proven,
            Moved,
        }
    }
}
