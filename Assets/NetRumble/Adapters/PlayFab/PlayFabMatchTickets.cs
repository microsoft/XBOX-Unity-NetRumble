// NetRumble's match tickets over the PlayFab adapter's matchmaking: one ticket for a group, from search to release.
// Ported from Godot NetRumble matchmaking_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.Matchmaking;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.PlayFab.SignIn;
using NetRumble.Platform;
using NetRumble.Platform.Matchmaking;
using NetRumble.Platform.Networking;
using IMonotonicClock = NetRumble.Platform.IMonotonicClock;
using KitLobbyHandle = NetRumble.Adapters.PlayFab.Lobby.LobbyHandle;
using LobbyHandle = NetRumble.Platform.Networking.LobbyHandle;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// How one match ticket ended, for the start-up's outcome line. It holds names, codes and a time, never an ID.
    /// </summary>
    public readonly struct MatchTicketEnd
    {
        internal MatchTicketEnd(
            TicketState state,
            TicketStopReason stopReason,
            TicketCleanup cleanup,
            bool lateMatch,
            string? kitError,
            int code,
            TimeSpan duration)
        {
            State = state;
            StopReason = stopReason;
            Cleanup = cleanup;
            LateMatch = lateMatch;
            KitError = kitError;
            Code = code;
            Duration = duration;
        }

        /// <summary>
        /// The result of the search: <see cref="TicketState.Matched"/> or <see cref="TicketState.Stopped"/>.
        /// </summary>
        public TicketState State { get; }

        /// <summary>Why the search stopped, or <see cref="TicketStopReason.None"/> after a match.</summary>
        public TicketStopReason StopReason { get; }

        /// <summary>
        /// The clean-up in PlayFab: <see cref="TicketCleanup.Done"/>, or <see cref="TicketCleanup.Overdue"/>
        /// when PlayFab had not answered the stop within its time limit. A later answer brings no second end.
        /// </summary>
        public TicketCleanup Cleanup { get; }

        /// <summary>
        /// True when PlayFab matched the ticket after its search had stopped. Nobody joins that match.
        /// </summary>
        public bool LateMatch { get; }

        /// <summary>
        /// The name of the PlayFab adapter's error code: of the end of the search, or of the refusal of the ticket.
        /// Null when the search found its match, and for a ticket that ended before the PlayFab adapter had it.
        /// </summary>
        public string? KitError { get; }

        /// <summary>The HRESULT of that result of the PlayFab adapter, or 0.</summary>
        public int Code { get; }

        /// <summary>How long the ticket took, from its create or join to this end.</summary>
        public TimeSpan Duration { get; }
    }

    /// <summary>
    /// NetRumble's match tickets (<see cref="IMatchTickets"/>) over
    /// the PlayFab adapter's matchmaking (<see cref="PlayerMatchmaking"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>One ticket in the PlayFab adapter at a time.</b> The PlayFab adapter keeps one ticket, and a new ticket
    /// replaces the last one only when the last one's state is final. So the adapter starts the tickets in the order of
    /// their calls, one at a time. A new ticket waits while the last one searches or cleans up, and while the caller
    /// holds a match of the last one, whose lobby the caller may still join. While the PlayFab adapter refuses with a
    /// retry hint, the adapter tries again in each update, inside the search's deadline. After an overdue clean-up, the
    /// PlayFab adapter gives no retry hint, so the new ticket stops with <see cref="TicketStopReason.Failed"/>, and the
    /// old one stays owed. The adapter keeps the last view of each ticket until the ticket is settled, also after the
    /// PlayFab adapter replaced it.
    /// </para>
    /// <para>
    /// <b>The view.</b> The PlayFab adapter's nine states map to the view. <c>Submitting</c> is
    /// <see cref="TicketState.Creating"/> for the ticket's maker and <see cref="TicketState.Joining"/> for a member.
    /// <c>WaitingForPlayers</c> and <c>WaitingForMatch</c> are the same states with the ticket ID; the maker reads
    /// that ID once, when PlayFab gives it, and shows <see cref="TicketState.Creating"/> until then. <c>Matched</c>
    /// is <see cref="TicketState.Matched"/> with the match ID and a new <see cref="ArrangedLobbyReference"/>.
    /// <c>CleaningUp</c>, <c>CleanupOverdue</c> and <c>Ended</c> are <see cref="TicketState.Stopped"/>
    /// with the clean-up <see cref="TicketCleanup.Running"/>, <see cref="TicketCleanup.Overdue"/>
    /// and <see cref="TicketCleanup.Done"/>. <c>MatchedAfterStop</c> is a stop with a late match.
    /// <c>Suspended</c> is a stop with <see cref="TicketStopReason.Suspended"/>, and a view that showed a match
    /// stays so, because a final result never changes; The PlayFab adapter then joins nothing through its reference.
    /// A match whose ID the PlayFab adapter cannot give is a stop with <see cref="TicketStopReason.Failed"/>.
    /// </para>
    /// <para>
    /// <b>Why a search stopped.</b> <see cref="TicketStopReason.Cancelled"/> after a cancel or a release of the caller,
    /// which count from the call: a match that the PlayFab adapter reports after the call is a late match.
    /// <see cref="TicketStopReason.TimedOut"/> only when the PlayFab adapter ended the search at its deadline,
    /// which is the time limit of the ticket: the whole seconds that are left until the caller's search deadline.
    /// <see cref="TicketStopReason.FullTicketRefused"/> for PlayFab's refusal of a ticket that already holds a full
    /// match. <see cref="TicketStopReason.Suspended"/> for a suspend of the game. <see cref="TicketStopReason.Failed"/>
    /// for every other end, also for the end that PlayFab gives at its own time limit.
    /// A restart of the multiplayer services ends a ticket as a stop of the PlayFab adapter's library,
    /// with no reason of its own, so it reads as a failure, never as <see cref="TicketStopReason.ServicesRestarted"/>.
    /// </para>
    /// <para>
    /// <b>The release.</b> It removes the ticket's arranged lobby reference at once,
    /// so a join that starts after it fails, and it starts no native work in the call.
    /// The next update cancels a search that still runs. The ticket stays owed until its view is final,
    /// with the clean-up done, and the update after the one that raised that view settles it.
    /// </para>
    /// <para>
    /// <b>The codes.</b> The IDs stay in the views, which the flow reads, and no event holds one or the queue.
    /// <see cref="TicketEnded"/> gives the start-up the state, the stop, the clean-up,
    /// the late match, the PlayFab adapter's code, the HRESULT and the time of each ticket, once:
    /// when its view is final, or when its clean-up became overdue.
    /// </para>
    /// <para>
    /// <b>Life.</b> The multiplayer side makes one when the PlayFab adapter's matchmaking started,
    /// and calls <see cref="Update"/> once a frame, after the PlayFab adapter's pump and the
    /// lobby adapter's update. Use it on the main thread only. It writes no log line.
    /// </para>
    /// </remarks>
    public sealed class PlayFabMatchTickets : IMatchTickets
    {
        // PlayFab's HRESULT when the queue refuses a ticket that already holds a full match.
        // Godot names it TICKET_TOO_LARGE_HRESULT.
        private const int FullTicketRefusedCode = unchecked((int)0x89235652);

        private readonly PlayerMatchmaking _kit;
        private readonly PlayerSignIn _signIn;
        private readonly IKitLobbyLookup _lobbies;
        private readonly ArrangedTickets _arranged;
        private readonly IMonotonicClock _clock;
        private readonly string _queueName;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private readonly MatchTicketOptions _options = new MatchTicketOptions();
        private readonly char[] _id = new char[PlayerMatchmaking.MaxIdLength];
        private readonly Dictionary<long, Ticket> _tickets = new Dictionary<long, Ticket>();

        // The tickets that the adapter holds, in the order of their calls,
        // which is the order in which they start in the PlayFab adapter.
        private readonly List<Ticket> _order = new List<Ticket>();
        private readonly List<TicketHandle> _changed = new List<TicketHandle>();
        private readonly List<MatchTicketEnd> _ends = new List<MatchTicketEnd>();

        // The ticket that the PlayFab adapter holds now, or null.
        private Ticket? _inKit;
        private long _lastTicket;

        /// <param name="kit">The PlayFab adapter's matchmaking of the signed-in player.</param>
        /// <param name="signIn">The PlayFab adapter's sign-in, whose entity is the local player of each ticket.</param>
        /// <param name="lobbies">The lobby adapter's lobbies in the PlayFab adapter, for the lobby of a group's
        /// ticket.</param>
        /// <param name="arranged">The matched tickets whose lobby the lobby adapter joins.</param>
        /// <param name="clock">The clock of every deadline.</param>
        /// <param name="settings">The queue of every ticket.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        internal PlayFabMatchTickets(
            PlayerMatchmaking kit,
            PlayerSignIn signIn,
            IKitLobbyLookup lobbies,
            ArrangedTickets arranged,
            IMonotonicClock clock,
            PlayFabMatchmakingSettings settings)
        {
            _kit = kit ?? throw new ArgumentNullException(nameof(kit));
            _signIn = signIn ?? throw new ArgumentNullException(nameof(signIn));
            _lobbies = lobbies ?? throw new ArgumentNullException(nameof(lobbies));
            _arranged = arranged ?? throw new ArgumentNullException(nameof(arranged));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _queueName = (settings ?? throw new ArgumentNullException(nameof(settings))).QueueName;
        }

        /// <inheritdoc />
        public event Action<TicketHandle>? TicketChanged;

        /// <summary>
        /// A ticket ended: its view is final, or its clean-up became overdue. It comes once for each ticket.
        /// </summary>
        public event Action<MatchTicketEnd>? TicketEnded;

        /// <inheritdoc />
        /// <remarks>
        /// A released ticket stays in the adapter until it is settled, so each one that is left is owed.
        /// </remarks>
        public bool OwesCleanup
        {
            get
            {
                _thread.Verify();

                foreach (var ticket in _order)
                {
                    if (ticket.Released)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <inheritdoc />
        /// <exception cref="ArgumentNullException"><paramref name="otherMembers"/> is null.</exception>
        public TicketHandle Create(
            LobbyHandle groupLobby,
            IReadOnlyList<PlayerKey> otherMembers,
            Deadline searchDeadline)
        {
            _thread.Verify();

            if (otherMembers is null)
            {
                throw new ArgumentNullException(nameof(otherMembers));
            }

            if (groupLobby.IsNone && otherMembers.Count > 0)
            {
                throw new ArgumentException("The other members come with the group's lobby.", nameof(otherMembers));
            }

            var local = PlayFabKeys.Of(_signIn.EntityId);
            var members = new PlayerKey[otherMembers.Count];

            for (var index = 0; index < members.Length; index++)
            {
                var member = otherMembers[index];

                if (!local.IsNone && member == local)
                {
                    throw new ArgumentException("The ticket has the local player already.", nameof(otherMembers));
                }

                if (Array.IndexOf(members, member, 0, index) >= 0)
                {
                    throw new ArgumentException("Each member is named once.", nameof(otherMembers));
                }

                members[index] = member;
            }

            var ticket = Add(TicketView.Creating(), searchDeadline);
            ticket.GroupLobby = groupLobby;
            ticket.Members = members;
            return ticket.Handle;
        }

        /// <inheritdoc />
        /// <exception cref="ArgumentNullException"><paramref name="ticketId"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="ticketId"/> is empty.</exception>
        public TicketHandle Join(string ticketId, Deadline searchDeadline)
        {
            _thread.Verify();

            if (ticketId is null)
            {
                throw new ArgumentNullException(nameof(ticketId));
            }

            var ticket = Add(TicketView.Joining(ticketId), searchDeadline);
            ticket.JoinedId = ticketId;
            return ticket.Handle;
        }

        /// <inheritdoc />
        public void RequestCancel(TicketHandle ticket)
        {
            _thread.Verify();

            if (_tickets.TryGetValue(ticket.Value, out var held) && !held.View.HasResult)
            {
                held.StopAsked = true;
            }
        }

        /// <inheritdoc />
        public void Release(TicketHandle ticket)
        {
            _thread.Verify();

            if (!_tickets.TryGetValue(ticket.Value, out var held) || held.Released)
            {
                return;
            }

            held.Released = true;

            if (!held.View.HasResult)
            {
                held.StopAsked = true;
            }

            // From here, the ticket's reference joins nothing.
            if (!held.Reference.IsNone)
            {
                _arranged.Remove(held.Reference);
            }
        }

        /// <inheritdoc />
        public bool TryRead(TicketHandle ticket, out TicketView view)
        {
            _thread.Verify();

            if (_tickets.TryGetValue(ticket.Value, out var held))
            {
                view = held.View;
                return true;
            }

            view = default;
            return false;
        }

        /// <inheritdoc />
        public bool IsSettled(TicketHandle ticket)
        {
            _thread.Verify();
            return !_tickets.ContainsKey(ticket.Value);
        }

        /// <summary>
        /// Settles the released tickets whose final view the caller has seen, moves the ticket in the PlayFab adapter
        /// forward, starts the next ticket when the PlayFab adapter has room for it, and raises the events of the
        /// frame. Call it once a frame, after the PlayFab adapter's pump and the lobby adapter's update.
        /// </summary>
        public void Update()
        {
            _thread.Verify();
            SettleReleased();

            if (_inKit is { } current)
            {
                Advance(current);
            }

            StartNext();
            RaiseEvents();
        }

        // A view whose search ended with its clean-up done never changes again:
        // a match, or a stop that PlayFab answered.
        private static bool IsFinal(in TicketView view)
            => view.State == TicketState.Matched
                || (view.State == TicketState.Stopped && view.Cleanup == TicketCleanup.Done);

        private static bool IsSame(in TicketView left, in TicketView right)
            => left.State == right.State
                && left.StopReason == right.StopReason
                && left.Cleanup == right.Cleanup
                && left.LateMatch == right.LateMatch
                && string.Equals(left.TicketId, right.TicketId, StringComparison.Ordinal)
                && string.Equals(left.MatchId, right.MatchId, StringComparison.Ordinal);

        private Ticket Add(TicketView first, Deadline searchDeadline)
        {
            _lastTicket++;
            var ticket = new Ticket(new TicketHandle(_lastTicket), first, searchDeadline, _clock.NowMilliseconds);
            _tickets.Add(_lastTicket, ticket);
            _order.Add(ticket);
            return ticket;
        }

        // A released ticket settles in the update after the one that raised its final view, so the caller saw its end.
        private void SettleReleased()
        {
            for (var index = _order.Count - 1; index >= 0; index--)
            {
                var ticket = _order[index];

                if (!ticket.Released || !ticket.FinalRaised)
                {
                    continue;
                }

                _order.RemoveAt(index);
                _tickets.Remove(ticket.Handle.Value);

                if (_inKit == ticket)
                {
                    _inKit = null;
                }
            }
        }

        // The ticket that the PlayFab adapter holds: the caller's stop,
        // the end of its search, and its view from the PlayFab adapter's state.
        private void Advance(Ticket ticket)
        {
            // The stop counts from the caller's call. The PlayFab adapter stops the search at once,
            // and cancels the ticket in PlayFab in its next pump.
            if (ticket.StopAsked && ticket.HasOperation && !ticket.CancelSent)
            {
                _ = ticket.Operation.Cancel();
                ticket.CancelSent = true;
            }

            if (ticket.HasOperation && ticket.Operation.TryGetResult(out var ended))
            {
                _ = ticket.Operation.Release();
                ticket.HasOperation = false;
                ticket.SearchEnd = ended;
                ticket.SearchEnded = true;
            }

            if (IsFinal(ticket.View))
            {
                return;
            }

            var state = _kit.GetState(ticket.Kit);

            if (state == MatchTicketState.Matched && !ticket.StopAsked)
            {
                ShowMatch(ticket);
                return;
            }

            Show(ticket, ViewOf(ticket, state));
        }

        // The view of a ticket in the PlayFab adapter, but for a match that the caller may join.
        private TicketView ViewOf(Ticket ticket, MatchTicketState state)
        {
            switch (state)
            {
                case MatchTicketState.Submitting:
                case MatchTicketState.WaitingForPlayers:
                case MatchTicketState.WaitingForMatch:
                    // The PlayFab adapter moves a stopped search to its clean-up in its next pump.
                    // The view shows the stop at once.
                    return ticket.StopAsked || ticket.SearchEnded
                        ? TicketView.Stopped(StopReasonOf(ticket, state), TicketCleanup.Running)
                        : SearchView(ticket, state);
                case MatchTicketState.Matched:
                    // A match that came after the caller's stop.
                    return TicketView.StoppedWithLateMatch(TicketStopReason.Cancelled);
                case MatchTicketState.CleaningUp:
                    return TicketView.Stopped(StopReasonOf(ticket, state), TicketCleanup.Running);
                case MatchTicketState.CleanupOverdue:
                    return TicketView.Stopped(StopReasonOf(ticket, state), TicketCleanup.Overdue);
                case MatchTicketState.MatchedAfterStop:
                    return TicketView.StoppedWithLateMatch(StopReasonOf(ticket, state));
                default:
                    // Ended and Suspended, and None for a ticket that the PlayFab adapter no longer has:
                    // PlayFab holds nothing more for it.
                    return TicketView.Stopped(StopReasonOf(ticket, state), TicketCleanup.Done);
            }
        }

        // A search that still runs. The maker of a group's ticket needs its ID,
        // so its view stays Creating until PlayFab gives it.
        private TicketView SearchView(Ticket ticket, MatchTicketState state)
        {
            if (state == MatchTicketState.Submitting)
            {
                return ticket.View;
            }

            if (ticket.JoinedId is null
                && ticket.MadeId is null
                && _kit.CopyTicketId(ticket.Kit, _id, out var length).Succeeded
                && length > 0)
            {
                ticket.MadeId = new string(_id, 0, length);
            }

            var ticketId = ticket.JoinedId ?? ticket.MadeId;

            if (ticketId is null)
            {
                return ticket.View;
            }

            return state == MatchTicketState.WaitingForPlayers
                ? TicketView.WaitingForPlayers(ticketId)
                : TicketView.WaitingForMatch(ticketId);
        }

        // The search found a match that the caller may join:
        // the view names it, and the reference joins its lobby until the release.
        private void ShowMatch(Ticket ticket)
        {
            var copied = _kit.CopyMatchId(ticket.Kit, _id, out var length);

            if (copied.Failed || length == 0)
            {
                ticket.Refusal = copied.Failed ? copied : KitResult.Failure(KitErrorCode.NotFound);
                Show(ticket, TicketView.Stopped(TicketStopReason.Failed, TicketCleanup.Done));
                return;
            }

            ticket.Reference = _arranged.Add(ticket.Kit);
            Show(ticket, TicketView.Matched(new string(_id, 0, length), ticket.Reference));
        }

        // Why the search stopped. The caller's stop comes first, because it counts from the call.
        private static TicketStopReason StopReasonOf(Ticket ticket, MatchTicketState state)
        {
            if (ticket.StopAsked)
            {
                return TicketStopReason.Cancelled;
            }

            if (state == MatchTicketState.Suspended)
            {
                return TicketStopReason.Suspended;
            }

            if (!ticket.SearchEnded)
            {
                return TicketStopReason.Failed;
            }

            var end = ticket.SearchEnd;

            if (end.Code == KitErrorCode.TimedOut)
            {
                return TicketStopReason.TimedOut;
            }

            return end.Code == KitErrorCode.SdkError && end.HResult == FullTicketRefusedCode
                ? TicketStopReason.FullTicketRefused
                : TicketStopReason.Failed;
        }

        // The first ticket that has not started: it ends before the PlayFab adapter when it was stopped or ran out of
        // time, else it starts when the PlayFab adapter has room. One ticket starts in each update.
        private void StartNext()
        {
            foreach (var ticket in _order)
            {
                if (ticket.Started || ticket.View.HasResult)
                {
                    continue;
                }

                if (ticket.StopAsked)
                {
                    Show(ticket, TicketView.Stopped(TicketStopReason.Cancelled, TicketCleanup.Done));
                    continue;
                }

                if (ticket.SearchDeadline.HasPassed(_clock))
                {
                    Show(ticket, TicketView.Stopped(TicketStopReason.TimedOut, TicketCleanup.Done));
                    continue;
                }

                // A new ticket would end the match that the caller may still join.
                if (_inKit is { } current && current.HoldsMatch)
                {
                    return;
                }

                TryStart(ticket);
                return;
            }
        }

        private void TryStart(Ticket ticket)
        {
            var started = FillOptions(ticket);
            MatchTicketHandle kitTicket = default;
            OperationHandle operation = default;

            if (started.Succeeded)
            {
                started = ticket.JoinedId is { } ticketId
                    ? _kit.JoinTicket(ticketId, _options, out kitTicket, out operation)
                    : _kit.CreateTicket(_options, out kitTicket, out operation);
            }

            _options.Reset();

            if (started.Failed)
            {
                // A busy the PlayFab adapter: the next update tries again, inside the search's deadline.
                if (KitResults.IsWorthRetry(started))
                {
                    return;
                }

                ticket.Refusal = started;
                Show(ticket, TicketView.Stopped(TicketStopReason.Failed, TicketCleanup.Done));
                return;
            }

            ticket.Started = true;
            ticket.Kit = kitTicket;
            ticket.Operation = operation;
            ticket.HasOperation = true;
            _inKit = ticket;
        }

        // The queue, the time that is left, and for a group's ticket its lobby and other members. A lobby or a member
        // that the PlayFab adapter cannot use goes in as the empty value, and the PlayFab adapter refuses the ticket
        // with its own code.
        private KitResult FillOptions(Ticket ticket)
        {
            _options.Reset();
            _options.QueueName = _queueName;
            _options.TimeoutSeconds = SecondsLeft(ticket.SearchDeadline);

            if (ticket.GroupLobby.IsNone)
            {
                return KitResult.Success;
            }

            _ = _lobbies.TryGetKitLobby(ticket.GroupLobby, out var kitLobby);
            _options.GroupLobby = kitLobby;

            foreach (var member in ticket.Members)
            {
                _ = PlayFabKeys.TryGetEntity(member, out var entity);
                var added = _options.AddGroupMember(entity);

                if (added.Failed)
                {
                    return added;
                }
            }

            return KitResult.Success;
        }

        // The time limit of a ticket: the whole seconds left until the search's deadline,
        // at least 1 and at most the PlayFab adapter's largest. So the PlayFab adapter's deadline
        // comes no later than the caller's, but in the search's last second.
        private int SecondsLeft(Deadline searchDeadline)
        {
            var seconds = searchDeadline.Remaining(_clock).Ticks / TimeSpan.TicksPerSecond;
            return (int)Math.Min(MatchTicketOptions.MaxTimeoutSeconds, Math.Max(1L, seconds));
        }

        // A new view of a ticket: its event goes out at the end of this update, and its end once.
        private void Show(Ticket ticket, TicketView view)
        {
            if (IsSame(ticket.View, view))
            {
                return;
            }

            ticket.View = view;
            _changed.Add(ticket.Handle);
            var final = IsFinal(view);

            if (final)
            {
                ticket.FinalRaised = true;
            }

            if (!ticket.EndRaised && (final || view.Cleanup == TicketCleanup.Overdue))
            {
                ticket.EndRaised = true;
                _ends.Add(EndOf(ticket));
            }
        }

        private MatchTicketEnd EndOf(Ticket ticket)
        {
            var view = ticket.View;
            var kit = ticket.Refusal ?? (ticket.SearchEnded ? ticket.SearchEnd : KitResult.Success);
            var kitError = kit.Failed ? kit.Code.ToString() : null;
            var code = kit.Failed ? kit.HResult : 0;
            var duration = TimeSpan.FromMilliseconds(_clock.NowMilliseconds - ticket.CalledAt);
            return new MatchTicketEnd(
                view.State,
                view.StopReason,
                view.Cleanup,
                view.LateMatch,
                kitError,
                code,
                duration);
        }

        // The events go out after the frame's work, so a handler may call the adapter at once.
        private void RaiseEvents()
        {
            for (var index = 0; index < _changed.Count; index++)
            {
                TicketChanged?.Invoke(_changed[index]);
            }

            _changed.Clear();

            for (var index = 0; index < _ends.Count; index++)
            {
                TicketEnded?.Invoke(_ends[index]);
            }

            _ends.Clear();
        }

        /// <summary>One ticket of the seam, from its call until it is settled.</summary>
        private sealed class Ticket
        {
            public Ticket(TicketHandle handle, TicketView view, Deadline searchDeadline, long calledAt)
            {
                Handle = handle;
                View = view;
                SearchDeadline = searchDeadline;
                CalledAt = calledAt;
            }

            public TicketHandle Handle { get; }

            public Deadline SearchDeadline { get; }

            // The clock's milliseconds at the create or the join.
            public long CalledAt { get; }

            public TicketView View { get; set; }

            // The group's lobby and other members of a ticket that this player makes.
            public LobbyHandle GroupLobby { get; set; }

            public PlayerKey[] Members { get; set; } = Array.Empty<PlayerKey>();

            // The ticket ID that a member joins with.
            // Null for a ticket that this player makes. Never write it to a log.
            public string? JoinedId { get; set; }

            // The ticket ID that PlayFab gave the ticket that this player makes, once known. Never write it to a log.
            public string? MadeId { get; set; }

            // The PlayFab adapter has the ticket, from its start.
            public bool Started { get; set; }

            public MatchTicketHandle Kit { get; set; }

            public OperationHandle Operation { get; set; }

            public bool HasOperation { get; set; }

            public bool CancelSent { get; set; }

            // The caller stopped the search, by a cancel or a release, before the view showed its result.
            public bool StopAsked { get; set; }

            public bool Released { get; set; }

            // The PlayFab adapter ended the ticket's search, with this result.
            public bool SearchEnded { get; set; }

            public KitResult SearchEnd { get; set; }

            // The PlayFab adapter's refusal of the ticket, or of the read of its match.
            public KitResult? Refusal { get; set; }

            public ArrangedLobbyReference Reference { get; set; }

            // The ticket's final view is raised, in this update or an earlier one.
            public bool FinalRaised { get; set; }

            public bool EndRaised { get; set; }

            // The caller holds the ticket's match, whose lobby it may still join.
            public bool HoldsMatch => !Released && View.State == TicketState.Matched;
        }
    }

    /// <summary>The lobby of the PlayFab adapter behind a lobby of NetRumble, for the lobby of a group's
    /// ticket.</summary>
    internal interface IKitLobbyLookup
    {
        /// <summary>
        /// Gets the lobby of the PlayFab adapter that the caller holds as <paramref name="lobby"/>.
        /// False for a lobby that the caller does not hold, or that it leaves.
        /// </summary>
        bool TryGetKitLobby(LobbyHandle lobby, out KitLobbyHandle kitLobby);
    }
}
