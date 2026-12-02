// The one owner of the cleanup that online sessions leave: it drains it, restarts services if it must, gates entries.
// Ported from Godot NetRumble net_manager.gd, party_service.gd, matchmaking_flow.gd,
// matchmaking_service.gd, platform-services.md and known-issues.md.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using NetRumble.Core.Tuning;
using NetRumble.Platform;
using NetRumble.Platform.Matchmaking;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Net
{
    /// <summary>Whether earlier online work still stands in the way of a new online session.</summary>
    /// <remarks>Zero is not a readiness, so an unset value never reads as one.</remarks>
    public enum CleanupReadiness : byte
    {
        /// <summary>Nothing earlier stands in the way: an online session may start.</summary>
        Clear = 1,

        /// <summary>
        /// Earlier online work still owes cleanup, or a restart of the multiplayer services runs. It
        /// can still end, and then online play opens again.
        /// </summary>
        Pending = 2,

        /// <summary>
        /// The cleanup needs a restart of the multiplayer services, and the game has no limit for a
        /// restart pass, or no rule for a late one. So the cleanup starts no restart. The ordinary
        /// cleanup goes on, and online play opens again if the debt still ends.
        /// </summary>
        RecoveryLimitMissing = 3,

        /// <summary>
        /// A restart of the multiplayer services failed or ran late, or the cleanup may ask for no
        /// other one. Online play needs a restart of the game.
        /// </summary>
        RestartRequired = 4,
    }

    /// <summary>Why online play needs a restart of the game.</summary>
    public enum RestartRequiredReason : byte
    {
        /// <summary>It does not.</summary>
        None = 0,

        /// <summary>A restart of the multiplayer services failed.</summary>
        RestartFailed = 1,

        /// <summary>A restart of the multiplayer services did not answer by the limit of its pass.</summary>
        RestartLate = 2,

        /// <summary>Debt still stood after the last restart that the cleanup may ask for.</summary>
        DebtAfterRestarts = 3,
    }

    /// <summary>
    /// The one owner of the cleanup that online sessions leave behind. It drains that cleanup,
    /// restarts the multiplayer services when the cleanup cannot end in the ordinary way, and tells
    /// every online entry when it may start.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Life.</b> The start-up makes one before any sign-in and keeps it until the game quits, so
    /// it outlives every player, session and flow. The start-up calls <see cref="Tick"/> from its own
    /// update in every state of the game: the menus, a lobby, a match, and while the cleanup of an
    /// ended session still runs.
    /// </para>
    /// <para>
    /// <b>Seats and hand-overs.</b> An online session opens a seat at its entry
    /// (<see cref="TryOpenSeat"/>), and it closes the seat at every end with what it still holds
    /// (<see cref="OnlineSeat.Close"/>). The cleanup then gives back each open request, leaves each
    /// lobby and its network, and releases each ticket, each through its own handle. No call starts
    /// work of a service, so a sign-out or a suspend can hand over from its own callback. One online
    /// session holds a seat at a time, of any kind: Quick Match, Host Match, a join or an invitation.
    /// So a new session waits until the seat is free (<see cref="HasOpenSeat"/>).
    /// </para>
    /// <para>
    /// <b>Debt.</b> The debt is everything that a closed seat handed over and that is not settled
    /// yet, and every debt that a service reports (<see cref="MultiplayerServices.OweCleanup"/>).
    /// Both are states, read again when a decision needs them. A hand-over counts at once, before
    /// any update.
    /// </para>
    /// <para>
    /// <b>Ordinary cleanup first.</b> Each hand-over gives its objects the ordinary cleanup budget
    /// (<see cref="OnlineTimeBudgets.MatchCleanupSeconds"/>) once, from that hand-over. The cleanup
    /// takes each object once: a repeated hand-over skips what the cleanup owes already and what has
    /// settled. So a repeat never starts the budget of owed work again, and only new objects get a
    /// budget of their own. The debt that the services report gets the same budget once, from the
    /// first look at it while no seat is open.
    /// </para>
    /// <para>
    /// <b>Recovery.</b> Debt that still stands after its budget needs a restart of the multiplayer
    /// services: Party, lobbies and matchmaking only, never the sign-in, the account or the saves.
    /// So does a handed-over ticket whose cancel still has no answer when
    /// <see cref="MatchmakingTuning.CancelGrace"/> has passed since every lobby and network of its
    /// session settled, also a lobby whose leave another hand-over owns. The cleanup counts that grace
    /// itself, from the settlement, because the adapter's own time limit
    /// (<see cref="TicketCleanup.Overdue"/>) counts from the cancel. The cleanup never restarts while
    /// a seat is open. One restart runs at a time. A second one runs only for debt that is due again
    /// after a confirmed first one, and there is never a third.
    /// </para>
    /// <para>
    /// <b>Proof.</b> Only a confirmed restart ends the debt: the restart reports
    /// <see cref="RestartState.Confirmed"/>, and its recovery epoch is higher than at the start of
    /// the pass. Everything handed over before that restart is then gone. A failed answer, a
    /// time-out or a missing answer proves nothing.
    /// </para>
    /// <para>
    /// <b>Limits.</b> <see cref="MatchmakingTuning.MultiplayerRecoveryPass"/> gives the limit of
    /// each pass, and <see cref="MatchmakingTuning.MultiplayerRecoveryLateRule"/> the rule for a pass
    /// past it. While either has no value, the cleanup starts no restart, invents no limit and
    /// erases no debt: when a restart is due, the readiness is
    /// <see cref="CleanupReadiness.RecoveryLimitMissing"/>. A failed restart, a late one, or debt
    /// after the last allowed restart makes the readiness <see cref="CleanupReadiness.RestartRequired"/>.
    /// The cleanup checks the limit before it accepts a confirmation, so a confirmation that it sees
    /// only after the limit counts as late. The cleanup then asks for no other restart, and nothing
    /// that it does holds back the game's quit: the player's work no longer counts
    /// (<see cref="HasPlayerWork"/>), because nothing can end it.
    /// </para>
    /// <para>
    /// <b>Players.</b> A sign-out, a change of account or a suspend (<see cref="DetachPlayer"/>)
    /// erases nothing: the cleanup keeps the debt and goes on working on it, and every online entry,
    /// of every account, waits for it. Only the hold of a player's earlier sessions on that player's
    /// offline play ends (<see cref="HasPlayerWork"/>).
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread. <see cref="ReadinessChanged"/>
    /// comes only from <see cref="Tick"/>, never from inside another call.
    /// </para>
    /// </remarks>
    public sealed class MultiplayerCleanup
    {
        // A second restart runs only for debt that stood after a confirmed first one. There is never a third.
        private const int MaxRestartPasses = 2;

        private static readonly TimeSpan OrdinaryBudget = TimeSpan.FromSeconds(OnlineTimeBudgets.MatchCleanupSeconds);

        private readonly MultiplayerServices _services;
        private readonly IMultiplayerRestart _restart;
        private readonly IMonotonicClock _clock;
        private readonly TimeSpan _cancelGrace;
        private readonly TimeSpan? _passLimit;
        private readonly LateRecoveryRule? _lateRule;
        private readonly List<HandedOver> _handedOver = new List<HandedOver>();

        private int _openSeats;

        // Goes up at each sign-out, change of account and suspend. A seat keeps the value of its opening.
        private int _playerGeneration;

        // The end of the ordinary budget of the debt that the services report. Only the end of that debt,
        // or a confirmed restart, clears it.
        private Deadline? _reportedDebtEnds;
        private bool _recoveryLimitMissing;
        private RecoveryStep _recovery;
        private int _passes;
        private int _epochAtStart;
        private Deadline _passEnds;
        private RestartRequiredReason _restartReason;
        private CleanupReadiness _announcedReadiness = CleanupReadiness.Clear;
        private RestartRequiredReason _announcedRestartReason;
        private bool _announcedPlayerWork;
        private bool _announcedOpenSeat;

        /// <param name="services">The lobby, Party network and match ticket services.</param>
        /// <param name="restart">The restart of the multiplayer services.</param>
        /// <param name="clock">The clock of every deadline.</param>
        /// <param name="tuning">
        /// The grace for a cancel without an answer, the limit of a restart pass and the rule for a
        /// late one. The limit and the rule can have no value.
        /// </param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">
        /// The cancel grace is negative, the limit of a restart pass is not more than zero, or the late
        /// rule is not a rule.
        /// </exception>
        public MultiplayerCleanup(
            MultiplayerServices services,
            IMultiplayerRestart restart,
            IMonotonicClock clock,
            MatchmakingTuning tuning)
        {
            _services = services ?? throw new ArgumentNullException(nameof(services));
            _restart = restart ?? throw new ArgumentNullException(nameof(restart));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            if (tuning is null)
            {
                throw new ArgumentNullException(nameof(tuning));
            }

            if (tuning.CancelGrace < TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(tuning),
                    tuning.CancelGrace,
                    "The cancel grace is never negative.");
            }

            if (tuning.MultiplayerRecoveryPass is { } passLimit && passLimit <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(tuning),
                    passLimit,
                    "A restart pass has a limit of more than zero.");
            }

            if (tuning.MultiplayerRecoveryLateRule is { } lateRule
                && lateRule != LateRecoveryRule.CountAsFailed
                && lateRule != LateRecoveryRule.AcceptLateConfirmation)
            {
                throw new ArgumentOutOfRangeException(nameof(tuning), lateRule, "The late rule is one of two rules.");
            }

            _cancelGrace = tuning.CancelGrace;
            _passLimit = tuning.MultiplayerRecoveryPass;
            _lateRule = tuning.MultiplayerRecoveryLateRule;
        }

        /// <summary>
        /// The readiness or the restart reason changed, a seat opened or closed, or the hold on the
        /// player's offline play changed. Read the values again: the event says only that something
        /// changed.
        /// </summary>
        public event Action? ReadinessChanged;

        /// <summary>
        /// Whether earlier online work still stands in the way of a new online session, for every account.
        /// </summary>
        public CleanupReadiness Readiness
        {
            get
            {
                if (_restartReason != RestartRequiredReason.None)
                {
                    return CleanupReadiness.RestartRequired;
                }

                if (_recovery == RecoveryStep.Running)
                {
                    return CleanupReadiness.Pending;
                }

                if (!HasDebt)
                {
                    return CleanupReadiness.Clear;
                }

                return _recoveryLimitMissing ? CleanupReadiness.RecoveryLimitMissing : CleanupReadiness.Pending;
            }
        }

        /// <summary>
        /// Why online play needs a restart of the game, for the log. <see cref="RestartRequiredReason.None"/>
        /// unless <see cref="Readiness"/> is <see cref="CleanupReadiness.RestartRequired"/>.
        /// </summary>
        public RestartRequiredReason RestartReason => _restartReason;

        /// <summary>
        /// True while something that the current player's online sessions handed over is not cleaned
        /// up yet, and the cleanup can still end it: in its ordinary budget, or with a restart that
        /// runs or can still come. Offline play and the game's quit wait for it. A sign-out, a change
        /// of account or a suspend ends this hold (<see cref="DetachPlayer"/>), but not the debt. Once
        /// the cleanup has stopped for good, the debt stays, but nothing that the cleanup does can end
        /// it, so it holds back nothing.
        /// </summary>
        public bool HasPlayerWork
        {
            get
            {
                if (HasStopped)
                {
                    return false;
                }

                foreach (var record in _handedOver)
                {
                    if (record.Session.PlayerGeneration == _playerGeneration)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        private bool HasDebt => _handedOver.Count > 0 || _services.OweCleanup;

        // Online play needs a restart of the game, and no late confirmation can end the debt any more: the cleanup asks
        // for no other restart.
        private bool HasStopped => _restartReason != RestartRequiredReason.None && _recovery != RecoveryStep.Overdue;

        private bool IsRestartConfirmed
            => _restart.State == RestartState.Confirmed && _restart.RecoveryEpoch > _epochAtStart;

        /// <summary>
        /// True while an online session holds a seat, from its entry to its end. One session holds a
        /// seat at a time, so a new online session of any kind waits until this is false.
        /// </summary>
        public bool HasOpenSeat => _openSeats > 0;

        /// <summary>
        /// Opens a seat for a new online session or entry. Returns false, and opens nothing, while
        /// another session holds a seat (<see cref="HasOpenSeat"/>), and unless <see cref="Readiness"/>
        /// is <see cref="CleanupReadiness.Clear"/>.
        /// </summary>
        public bool TryOpenSeat([NotNullWhen(true)] out OnlineSeat? seat)
        {
            if (HasOpenSeat || Readiness != CleanupReadiness.Clear)
            {
                seat = null;
                return false;
            }

            // Clear means that the last debt is gone, so its wait and its restarts are over too.
            EndDebtEpisode();
            seat = new OnlineSeat(this, new Session(_playerGeneration));
            _openSeats++;
            return true;
        }

        /// <summary>
        /// The player signed out, the account changed, or the game was suspended. What the player's
        /// sessions handed over stays owed, and the cleanup goes on working on it. It no longer holds
        /// back offline play (<see cref="HasPlayerWork"/>). A seat that is still open keeps the player
        /// who opened it, so what it hands over later does not hold back the next player either.
        /// </summary>
        public void DetachPlayer() => _playerGeneration++;

        /// <summary>
        /// Checks the cleanup and the restart, and decides the next step. Call it once at each fixed
        /// step, in every state of the game. Allocates nothing.
        /// </summary>
        public void Tick()
        {
            PruneSettledWork();
            switch (_recovery)
            {
                case RecoveryStep.Running:
                    WatchRestart();
                    break;
                case RecoveryStep.Overdue:
                    WatchLateConfirmation();
                    break;
                default:
                    if (_restartReason == RestartRequiredReason.None)
                    {
                        DecideRecovery();
                    }

                    break;
            }

            AnnounceChanges();
        }

        internal void SeatClosed()
        {
            if (_openSeats > 0)
            {
                _openSeats--;
            }
        }

        // Starts no work of a service: each call only hands an object to its service, which acts in its own update.
        // Takes each object once. A repeat skips what a hand-over owes already and what has settled, so owed
        // work keeps the budget of its first hand-over. The session still keeps every lobby that it lists and
        // that has not settled, also one whose leave another hand-over owns: its tickets wait for all of them.
        internal void TakeOver(SessionHandOver handOver, Session session)
        {
            var record = new HandedOver(session, _restart.RecoveryEpoch, Deadline.After(_clock, OrdinaryBudget));
            foreach (var request in handOver.LobbyRequests)
            {
                if (!_services.Lobbies.IsSettled(request) && !IsOwed(request, owed => owed.LobbyRequests))
                {
                    record.LobbyRequests.Add(request);
                    _services.Lobbies.Abandon(request);
                }
            }

            foreach (var request in handOver.NetworkRequests)
            {
                if (!_services.Networks.IsSettled(request) && !IsOwed(request, owed => owed.NetworkRequests))
                {
                    record.NetworkRequests.Add(request);
                    _services.Networks.Abandon(request);
                }
            }

            foreach (var lobby in handOver.Lobbies)
            {
                if (IsLobbySettled(lobby))
                {
                    continue;
                }

                session.WaitFor(lobby);
                if (!IsOwed(lobby, owed => owed.Lobbies))
                {
                    record.Lobbies.Add(lobby);
                    _ = _services.Networks.Leave(lobby, record.LeaveBy);
                    _ = _services.Lobbies.Leave(lobby, record.LeaveBy);
                }
            }

            foreach (var ticket in handOver.Tickets)
            {
                if (!_services.Tickets.IsSettled(ticket) && !IsOwed(ticket, owed => owed.Tickets))
                {
                    record.Tickets.Add(ticket);
                    _services.Tickets.Release(ticket);
                }
            }

            if (!record.IsDone)
            {
                _handedOver.Add(record);
            }
        }

        // True when a hand-over that the cleanup still holds owes the object.
        private bool IsOwed<T>(T item, Func<HandedOver, List<T>> itemsOf)
            where T : IEquatable<T>
        {
            foreach (var record in _handedOver)
            {
                if (itemsOf(record).Contains(item))
                {
                    return true;
                }
            }

            return false;
        }

        private bool IsLobbySettled(LobbyHandle lobby)
            => _services.Lobbies.IsSettled(lobby) && _services.Networks.IsSettled(lobby);

        private void DropSettledLobbies(List<LobbyHandle> lobbies)
        {
            for (var item = lobbies.Count - 1; item >= 0; item--)
            {
                if (IsLobbySettled(lobbies[item]))
                {
                    lobbies.RemoveAt(item);
                }
            }
        }

        private void PruneSettledWork()
        {
            for (var index = _handedOver.Count - 1; index >= 0; index--)
            {
                var record = _handedOver[index];
                DropSettledLobbies(record.Lobbies);
                DropSettledLobbies(record.Session.Lobbies);
                for (var item = record.Tickets.Count - 1; item >= 0; item--)
                {
                    if (_services.Tickets.IsSettled(record.Tickets[item]))
                    {
                        record.Tickets.RemoveAt(item);
                    }
                }

                for (var item = record.LobbyRequests.Count - 1; item >= 0; item--)
                {
                    if (_services.Lobbies.IsSettled(record.LobbyRequests[item]))
                    {
                        record.LobbyRequests.RemoveAt(item);
                    }
                }

                for (var item = record.NetworkRequests.Count - 1; item >= 0; item--)
                {
                    if (_services.Networks.IsSettled(record.NetworkRequests[item]))
                    {
                        record.NetworkRequests.RemoveAt(item);
                    }
                }

                record.FollowSessionLobbies(_clock, _cancelGrace);
                if (record.IsDone)
                {
                    _handedOver.RemoveAt(index);
                }
            }
        }

        private void DecideRecovery()
        {
            if (!HasDebt)
            {
                EndDebtEpisode();
                return;
            }

            if (_openSeats > 0)
            {
                return;
            }

            TrackReportedDebt();
            if (!IsRecoveryDue())
            {
                return;
            }

            if (_passLimit is null || _lateRule is null)
            {
                _recoveryLimitMissing = true;
                return;
            }

            if (_passes >= MaxRestartPasses)
            {
                Stop(RestartRequiredReason.DebtAfterRestarts);
                return;
            }

            _epochAtStart = _restart.RecoveryEpoch;
            _passEnds = Deadline.After(_clock, _passLimit.Value);
            _passes++;
            _recovery = RecoveryStep.Running;
            _restart.Start();
        }

        // The debt that the services report gets the ordinary budget once, from the first look at it while no
        // seat is open. A new budget starts only for new debt, after the services owed nothing.
        private void TrackReportedDebt()
        {
            if (_services.OweCleanup)
            {
                _reportedDebtEnds ??= Deadline.After(_clock, OrdinaryBudget);
            }
            else
            {
                _reportedDebtEnds = null;
            }
        }

        // Due when a hand-over, or the debt that the services report, has used its ordinary budget, or when a
        // handed-over ticket's cancel has no answer after the grace.
        private bool IsRecoveryDue()
        {
            if (_reportedDebtEnds is { } reportedDebtEnds && reportedDebtEnds.HasPassed(_clock))
            {
                return true;
            }

            foreach (var record in _handedOver)
            {
                if (record.LeaveBy.HasPassed(_clock))
                {
                    return true;
                }
            }

            return AnyCancelUnansweredAfterGrace();
        }

        // A handed-over ticket whose cancel still has no answer when the grace after the settlement of every lobby
        // and network of its session has passed. The adapter's overdue mark counts from the cancel, so it alone
        // decides nothing.
        private bool AnyCancelUnansweredAfterGrace()
        {
            foreach (var record in _handedOver)
            {
                if (!record.HasCancelGracePassed(_clock))
                {
                    continue;
                }

                foreach (var ticket in record.Tickets)
                {
                    if (_services.Tickets.TryRead(ticket, out var view) && view.Cleanup != TicketCleanup.Done)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private void WatchRestart()
        {
            // The limit comes first. A confirmation that the cleanup sees only after the limit counts as
            // late, also when it came between two ticks: the restart gives no time of its own.
            var late = _passEnds.HasPassed(_clock);
            if (late && _lateRule == LateRecoveryRule.CountAsFailed)
            {
                Stop(_restart.State == RestartState.Failed
                    ? RestartRequiredReason.RestartFailed
                    : RestartRequiredReason.RestartLate);
                return;
            }

            if (IsRestartConfirmed)
            {
                EndPass();
                return;
            }

            if (_restart.State == RestartState.Failed)
            {
                Stop(RestartRequiredReason.RestartFailed);
                return;
            }

            if (late)
            {
                // Only the late rule that accepts a later confirmation gets here.
                _restartReason = RestartRequiredReason.RestartLate;
                _recovery = RecoveryStep.Overdue;
            }
        }

        private void WatchLateConfirmation()
        {
            if (IsRestartConfirmed)
            {
                EndPass();
            }
            else if (_restart.State == RestartState.Failed)
            {
                Stop(RestartRequiredReason.RestartFailed);
            }
        }

        // The proof: everything handed over before the confirmed restart is gone with it.
        private void EndPass()
        {
            var epoch = _restart.RecoveryEpoch;
            for (var index = _handedOver.Count - 1; index >= 0; index--)
            {
                if (_handedOver[index].Epoch < epoch)
                {
                    _handedOver.RemoveAt(index);
                }
            }

            _recovery = RecoveryStep.None;
            _restartReason = RestartRequiredReason.None;
            _reportedDebtEnds = null;
        }

        // Final: the cleanup asks for no other restart.
        private void Stop(RestartRequiredReason reason)
        {
            _recovery = RecoveryStep.None;
            _restartReason = reason;
            _recoveryLimitMissing = false;
        }

        // No debt is left, so the next debt gets a new ordinary budget and up to two restarts again.
        private void EndDebtEpisode()
        {
            _reportedDebtEnds = null;
            _recoveryLimitMissing = false;
            _passes = 0;
        }

        private void AnnounceChanges()
        {
            var readiness = Readiness;
            var playerWork = HasPlayerWork;
            var openSeat = HasOpenSeat;
            if (readiness == _announcedReadiness
                && _restartReason == _announcedRestartReason
                && playerWork == _announcedPlayerWork
                && openSeat == _announcedOpenSeat)
            {
                return;
            }

            _announcedReadiness = readiness;
            _announcedRestartReason = _restartReason;
            _announcedPlayerWork = playerWork;
            _announcedOpenSeat = openSeat;
            ReadinessChanged?.Invoke();
        }

        /// <summary>
        /// What the shared cleanup keeps of one online session: the player who opened its seat, and the
        /// session's lobbies that have not settled yet.
        /// </summary>
        /// <remarks>
        /// The seat carries it, and each of its closes passes it back, so every hand-over of the session
        /// shares it. The cancel grace of each ticket that the session hands over waits for all of these
        /// lobbies and their networks: also for a lobby whose leave another hand-over owns, and also when a
        /// later close hands over only a ticket. Each lobby that the session adds counts at once, when the
        /// close lists it, so it starts a running grace again even if it settles before the next look.
        /// </remarks>
        internal sealed class Session
        {
            internal Session(int playerGeneration) => PlayerGeneration = playerGeneration;

            // The player who opened the seat: the cleanup's count of sign-outs and suspends at that time.
            internal int PlayerGeneration { get; }

            // Each lobby once, until it has settled.
            internal List<LobbyHandle> Lobbies { get; } = new List<LobbyHandle>();

            // Goes up each time the session adds a lobby that it did not wait for yet. A lobby that it lists again
            // changes nothing.
            internal int LobbyGeneration { get; private set; }

            // Adds a lobby that has not settled. Only a lobby that is new to the session moves the generation.
            internal void WaitFor(LobbyHandle lobby)
            {
                if (!Lobbies.Contains(lobby))
                {
                    Lobbies.Add(lobby);
                    LobbyGeneration++;
                }
            }
        }

        private enum RecoveryStep : byte
        {
            None,
            Running,

            // The pass ran late, and its confirmation can still come.
            Overdue,
        }

        // What one hand-over gave the cleanup and is not settled yet: only objects that no other hand-over owes.
        private sealed class HandedOver
        {
            private Deadline? _cancelGraceEnds;

            // The session's lobby generation when the cancel grace started.
            private int _graceLobbyGeneration;

            public HandedOver(Session session, int epoch, Deadline leaveBy)
            {
                Session = session;
                Epoch = epoch;
                LeaveBy = leaveBy;
            }

            public List<LobbyHandle> Lobbies { get; } = new List<LobbyHandle>();

            public List<TicketHandle> Tickets { get; } = new List<TicketHandle>();

            public List<RequestId> LobbyRequests { get; } = new List<RequestId>();

            public List<RequestId> NetworkRequests { get; } = new List<RequestId>();

            // The session that handed these over. Its lobbies are the ones that the tickets here wait for.
            public Session Session { get; }

            // The end of the ordinary budget of this hand-over. It never starts again.
            public Deadline LeaveBy { get; }

            // The recovery epoch at the hand-over. A confirmed restart with a higher epoch ends all of it.
            public int Epoch { get; }

            public bool IsDone
                => Lobbies.Count == 0 && Tickets.Count == 0 && LobbyRequests.Count == 0 && NetworkRequests.Count == 0;

            // The cancel grace waits for every lobby and network of the session, also for one whose leave
            // another hand-over owns. It starts at the first look that finds them all settled while this
            // hand-over still owes a ticket. A lobby that the session adds later starts it again: the
            // generation shows that lobby also when it settled before this look. The ordinary budget still
            // bounds the wait.
            public void FollowSessionLobbies(IMonotonicClock clock, TimeSpan cancelGrace)
            {
                if (Session.Lobbies.Count > 0 || _graceLobbyGeneration != Session.LobbyGeneration)
                {
                    _cancelGraceEnds = null;
                }

                if (_cancelGraceEnds is null && Session.Lobbies.Count == 0 && Tickets.Count > 0)
                {
                    _cancelGraceEnds = Deadline.After(clock, cancelGrace);
                    _graceLobbyGeneration = Session.LobbyGeneration;
                }
            }

            public bool HasCancelGracePassed(IMonotonicClock clock)
                => _cancelGraceEnds is { } graceEnds && graceEnds.HasPassed(clock);
        }
    }
}
