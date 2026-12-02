// The online session of Host Match or Join Match: the lobby, each match, and the host's admission around each match.
// Ported from Godot NetRumble lobby_screen.gd, net_manager.gd and party_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core.Matchmaking;
using NetRumble.Core.Net;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Online
{
    /// <summary>Where a hosted session is. A screen shows the dialog of a step from it.</summary>
    /// <remarks>Zero is not a step, so an unset value never reads as one.</remarks>
    public enum HostedSessionStep : byte
    {
        /// <summary>
        /// The lobby: the players ready up and choose their look.
        /// On the host, admission is open. A wait for people, with no deadline.
        /// </summary>
        Lobby = 1,

        /// <summary>
        /// The host closed its admission, and the lobby locks within its budget.
        /// The match starts only after a confirmed lock.
        /// </summary>
        Locking = 2,

        /// <summary>
        /// The lock failed, and nothing is in flight. The dialog "Could Not Start Match" offers Try
        /// Again and Stay In Lobby. Admission stays closed. A wait for a person, with no deadline.
        /// </summary>
        LockFailed = 3,

        /// <summary>
        /// A match runs, and then each player reads its results. A wait for people, with no deadline.
        /// </summary>
        Playing = 4,

        /// <summary>
        /// The host is back in the lobby, and it waits until no earlier lock
        /// or unlock can still change the lobby, within the reopen's budget.
        /// </summary>
        AwaitingRequestsSettled = 5,

        /// <summary>
        /// The lobby unlocks, within what is left of the reopen's budget.
        /// Admission opens only after a confirmed unlock.
        /// </summary>
        Unlocking = 6,

        /// <summary>
        /// The unlock failed, and nothing is in flight. The dialog "Match Still Closed"
        /// offers Try Again and Leave Match. A wait for a person, with no deadline.
        /// </summary>
        UnlockFailed = 7,
    }

    /// <summary>How a hosted session ended.</summary>
    /// <remarks>
    /// Two ends are silent: <see cref="Left"/> and <see cref="Retired"/>. Every other end has words in the string
    /// table, and the player goes to the main menu. Zero is not an end, so an unset value never reads as one.
    /// </remarks>
    public enum HostedSessionEnd : byte
    {
        /// <summary>The player left.</summary>
        Left = 1,

        /// <summary>
        /// A suspend, a sign-out, a quit or a change of account ended the session. That event shows its own message.
        /// </summary>
        Retired = 2,

        /// <summary>A guest's host left, or nothing proves the host any more.</summary>
        HostLeft = 3,

        /// <summary>
        /// The owner of a guest's lobby changed, so peer 1 is no longer the host that the join pinned.
        /// </summary>
        HostChanged = 4,

        /// <summary>The match network ended. <see cref="HostedSessionResult.Connection"/> says why.</summary>
        ConnectionLost = 5,

        /// <summary>
        /// The host's lobby is gone, or another member owns it, so the host can no longer lock or unlock it.
        /// </summary>
        LobbyLost = 6,

        /// <summary>
        /// A lock or an unlock of the host's lobby did not answer within its budget,
        /// and its work can still run, so nothing proves the state of the lobby.
        /// </summary>
        LobbyUnconfirmed = 7,
    }

    /// <summary>
    /// The one result of a hosted session: how it ended, with the end of the network when the network ended it.
    /// </summary>
    /// <remarks>
    /// The result carries no words. <see cref="ToString"/> gives the log line, which names no player and no code.
    /// </remarks>
    public readonly struct HostedSessionResult
    {
        private HostedSessionResult(HostedSessionEnd end, ConnectionEnd connection, ConnectivityStatus connectivity)
        {
            End = end;
            Connection = connection;
            Connectivity = connectivity;
        }

        /// <summary>How the session ended.</summary>
        public HostedSessionEnd End { get; }

        /// <summary>For <see cref="HostedSessionEnd.ConnectionLost"/>: how the match network ended.</summary>
        public ConnectionEnd Connection { get; }

        /// <summary>
        /// For a network that ended because the device stayed offline
        /// (<see cref="ConnectionEndReason.ConnectivityLost"/>): the device's connection at that end,
        /// which says which words to show. <see cref="ConnectivityStatus.Unknown"/> for every other end.
        /// </summary>
        public ConnectivityStatus Connectivity { get; }

        internal static HostedSessionResult Of(HostedSessionEnd end)
            => new HostedSessionResult(end, default, ConnectivityStatus.Unknown);

        internal static HostedSessionResult ConnectionLost(ConnectionEnd connection, ConnectivityStatus connectivity)
            => new HostedSessionResult(HostedSessionEnd.ConnectionLost, connection, connectivity);

        /// <summary>
        /// The result as one log line: the end, and the reason of a network that ended. No player and no code.
        /// </summary>
        public override string ToString()
            => End == HostedSessionEnd.ConnectionLost
                ? "session " + End + " (" + Connection.Reason + ")"
                : "session " + End;
    }

    /// <summary>
    /// The state machine of one hosted session, after its opening: the lobby, each match, and on the host the close of
    /// admission before each match and its reopen after it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The start.</b> The host starts a match as soon as the start rule holds (<see cref="StartRule"/>), with no
    /// Start button, as Godot's lobby does. It closes its own admission first, so its door refuses a newcomer from then
    /// on, and then it locks the lobby, so that no search finds the match. The match starts only after a confirmed
    /// lock. The players can change while the lobby locks, so the host reads the start rule again after the lock:
    /// a rule that no longer holds opens the lobby again. A player who comes late reads "That match has
    /// already started.", from the host's door, or the words of the service's refusal of a locked lobby.
    /// </para>
    /// <para>
    /// <b>The reopen.</b> When the host is back in the lobby after a match, it clears the match's rows,
    /// every player unready, and it unlocks the lobby. It first waits until no earlier lock can still change the lobby,
    /// so that a late lock never leaves the lobby locked behind an open door. Its admission opens only
    /// after a confirmed unlock. A guest goes back to the lobby at once, and it waits there for the host.
    /// </para>
    /// <para>
    /// <b>Failures.</b> A lock or an unlock that fails, with nothing in flight, waits for the host's answer
    /// in a dialog, with no deadline, as in Godot. Try Again sends a new request, with a new budget.
    /// Stay In Lobby opens the lobby again, and no match starts until the host presses Ready again, as in Godot.
    /// While the dialog shows, a loss of the session, a suspend, a sign-out and a quit still end the session.
    /// A lock or an unlock that did not answer in time, while its work can still run, ends the session at once:
    /// nothing proves the lobby's state, and the shared cleanup takes that work.
    /// </para>
    /// <para>
    /// <b>The host.</b> A guest trusts peer 1 only while it is the host that its join
    /// pinned (<see cref="HostAuthority"/>). When the guest's own lobby is lost,
    /// the match goes on over Party as long as peer 1 is still that host. A host whose lobby is lost,
    /// or owned by another member, ends the session, because it can no longer lock or unlock it.
    /// While a match runs, an owner that the lobby's service moved ends nothing: the host plays the match out,
    /// and a guest goes on under the pinned host. Both judge the lobby again when they are back in it.
    /// </para>
    /// <para>
    /// <b>One result.</b> The session ends exactly once (<see cref="Ended"/>). Its end gives back the open request,
    /// and gives the lobby, its network and every request that the session made to the shared cleanup, once, through
    /// the seat. Nothing in an end starts the work of a service. Each input checks the deadline of its step first.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    internal sealed class HostedSession
    {
        private static readonly TimeSpan LockBudget = TimeSpan.FromSeconds(OnlineTimeBudgets.LobbyLockSeconds);

        private readonly OnlineContext _context;
        private readonly OpenedSession _opened;
        private readonly PartyMatchNetwork _network;
        private readonly StartRule _startRule;
        private readonly List<RequestId> _madeLobbyRequests = new List<RequestId>();

        // The clock's reading when the session began. The diagnostics of its lobby checks count their times from it.
        private readonly long _beganAtMilliseconds;
        private HostedSessionStep _step;
        private bool _ended;
        private Deadline _stepEnds;
        private RequestId _lobbyRequest;
        private PlatformStatus _failure;

        // The matches of this player's session that ended:
        // 0 until its first match ends. It names the round of each start.
        private int _round;
        private bool _startBlocked;

        /// <param name="context">The services, the clock, the device's connection and the setup.</param>
        /// <param name="opened">What the opening handed on. The session owns all of it from now on.</param>
        /// <param name="startRule">The start rule of each match.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ArgumentException">A guest's opening pinned no host.</exception>
        public HostedSession(OnlineContext context, OpenedSession opened, StartRule startRule)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _opened = opened ?? throw new ArgumentNullException(nameof(opened));
            if (opened.Kind == OpeningKind.Join && opened.Authority is null)
            {
                throw new ArgumentException("A guest's session needs the host that its join pinned.", nameof(opened));
            }

            _network = opened.Network;
            _startRule = startRule;
            _step = HostedSessionStep.Lobby;
            _beganAtMilliseconds = context.Clock.NowMilliseconds;
            Subscribe();
        }

        /// <summary>The session ended. Raised exactly once, with its result.</summary>
        public event Action<HostedSessionResult>? Ended;

        /// <summary>
        /// The session committed to a match: the start path starts it now. Raised once for each match.
        /// </summary>
        public event Action<MatchStart>? MatchCommitted;

        /// <summary>The step changed. Read <see cref="Step"/> again.</summary>
        public event Action? Changed;

        /// <summary>True on the host of the match.</summary>
        public bool IsHost => _opened.Kind == OpeningKind.Host;

        /// <summary>Where the session is.</summary>
        public HostedSessionStep Step => _step;

        /// <summary>
        /// For <see cref="HostedSessionStep.LockFailed"/> and
        /// <see cref="HostedSessionStep.UnlockFailed"/>: the status of the request that failed.
        /// </summary>
        public PlatformStatus Failure => _failure;

        /// <summary>
        /// True on a host that chose Stay In Lobby after a lock that failed:
        /// no match starts until the host presses Ready again, so the lobby does not lock again at once.
        /// </summary>
        public bool IsStartBlocked => _startBlocked && !_ended;

        /// <summary>
        /// The match's code, which the host shows while its admission is open;
        /// empty at every other time and on a guest. Never write it to a log.
        /// </summary>
        public JoinCode Code => IsHost && _step == HostedSessionStep.Lobby && !_ended ? _opened.Code : default;

        /// <summary>The match network: its roster, its Ready and its look are what the lobby shows.</summary>
        public PartyMatchNetwork Network => _network;

        /// <summary>True once the session ended.</summary>
        public bool HasEnded => _ended;

        /// <summary>
        /// The lobby that the player's activity may offer to followers:
        /// the session's lobby while the session is in its lobby and the host takes new players,
        /// on the host and on a guest, and <see cref="LobbyHandle.None"/> at every other step and after the end.
        /// A guest's network mirrors the host's admission, so a guest stops the offer as soon as the host
        /// closes its match, as the host does. The activity also offers nothing while the lobby is locked.
        /// </summary>
        public LobbyHandle ActivityLobby
            => !_ended && _step == HostedSessionStep.Lobby && _network.IsAcceptingJoins
                ? _opened.Lobby
                : LobbyHandle.None;

        /// <summary>
        /// The session's lobby at every step, on the host and on a guest,
        /// or <see cref="LobbyHandle.None"/> after the end.
        /// </summary>
        public LobbyHandle Lobby => _ended ? LobbyHandle.None : _opened.Lobby;

        /// <summary>
        /// The player pressed Ready, or took it back. On the host, this is also the way out of a blocked start:
        /// the match may start again. Changes nothing while a match runs.
        /// </summary>
        public void SetReady(bool ready)
        {
            TakeOverdueStep();
            if (_ended || _step == HostedSessionStep.Playing)
            {
                return;
            }

            if (IsHost)
            {
                _startBlocked = false;
            }

            _network.PublishLocalReady(ready);
            if (IsHost && !_ended)
            {
                TryLock();
            }
        }

        /// <summary>The player chose the look of the ship. Changes nothing while a match runs.</summary>
        public void SetAppearance(int colorId, int styleId)
        {
            TakeOverdueStep();
            if (!_ended && _step != HostedSessionStep.Playing)
            {
                _network.PublishLocalAppearance(colorId, styleId);
            }
        }

        /// <summary>
        /// The host's Try Again in a failure dialog. After a lock that failed, the lobby locks again,
        /// with a new budget, if the start rule still holds, and opens again if it does not.
        /// After an unlock that failed, the lobby unlocks again, with a new budget. Changes nothing at any other step.
        /// </summary>
        public void TryAgain()
        {
            TakeOverdueStep();
            if (_ended)
            {
                return;
            }

            if (_step == HostedSessionStep.LockFailed)
            {
                _startBlocked = false;
                if (_startRule.Allows(_network.Players))
                {
                    BeginLock();
                }
                else
                {
                    BeginReopen();
                }
            }
            else if (_step == HostedSessionStep.UnlockFailed)
            {
                BeginReopen();
            }
        }

        /// <summary>
        /// The host's Stay In Lobby after a lock that failed: the lobby opens again,
        /// and no match starts until the host presses Ready again. Changes nothing at any other step.
        /// </summary>
        public void StayInLobby()
        {
            TakeOverdueStep();
            if (!_ended && _step == HostedSessionStep.LockFailed)
            {
                _startBlocked = true;
                BeginReopen();
            }
        }

        /// <summary>
        /// The player is back in the lobby after a match. The host clears the match's rows, every player unready,
        /// and it opens the lobby again. A guest waits in the lobby for the host. Both judge the lobby again,
        /// because an owner that moved while the match ran ends the session now. Changes nothing outside a match.
        /// </summary>
        public void ReturnToLobby()
        {
            TakeOverdueStep();
            if (_ended || _step != HostedSessionStep.Playing)
            {
                return;
            }

            _round++;
            if (!IsHost)
            {
                MoveTo(HostedSessionStep.Lobby);
                if (!_ended)
                {
                    CheckLobby();
                }

                return;
            }

            _network.ResetForNextMatch();
            if (!_ended)
            {
                BeginReopen();
            }

            if (!_ended)
            {
                CheckLobby();
            }
        }

        /// <summary>The player leaves, also from a failure dialog. The session ends with no message.</summary>
        public void Leave()
        {
            TakeOverdueStep();
            End(HostedSessionResult.Of(HostedSessionEnd.Left));
        }

        /// <summary>
        /// A suspend, a sign-out, a quit or a change of account. The session ends with no message,
        /// because that event shows its own. Starts no work of a service.
        /// </summary>
        public void Retire() => End(HostedSessionResult.Of(HostedSessionEnd.Retired));

        /// <summary>
        /// Checks the deadline of the step, and whether the earlier requests settled.
        /// Call it once at each fixed step. Allocates nothing.
        /// </summary>
        public void Tick()
        {
            TakeOverdueStep();
            if (!_ended && _step == HostedSessionStep.AwaitingRequestsSettled && AreRequestsSettled())
            {
                Unlock();
            }
        }

        /// <summary>
        /// The number of players that the session's lobby takes: the size of the lobby,
        /// while the lobby reads, else the size of the setup's game mode. Allocates nothing.
        /// </summary>
        internal int Capacity
            => _context.Services.Lobbies.TryRead(_opened.Lobby, out var view)
                ? view!.Setup.MaxMembers
                : _context.Setup.GameMode.PlayerCount;

        /// <summary>
        /// Gets the key of a player of the network, from the player's authenticated Party endpoint. False while
        /// the network does not know it. The key names a player: never write it to a log. Allocates nothing.
        /// </summary>
        internal bool TryGetPlayerKey(int peerId, out PlayerKey key)
            => _context.Services.Networks.TryGetPeerKey(_opened.Lobby, peerId, out key);

        /// <summary>
        /// Fills <paramref name="keys"/> with the key of each player of the network whose key the network knows,
        /// from its authenticated Party endpoint. The keys name players: never write them to a log.
        /// </summary>
        internal void CollectPlayerKeys(List<PlayerKey> keys)
        {
            keys.Clear();
            var networks = _context.Services.Networks;
            foreach (var player in _network.Players)
            {
                if (networks.TryGetPeerKey(_opened.Lobby, player.PeerId, out var key))
                {
                    keys.Add(key);
                }
            }
        }

        // --- The host: the close of admission and the lock -----------------------

        // The host's lobby starts its match as soon as the start rule holds,
        // unless the host stayed after a failed lock: admission closes first, then the lobby locks.
        private void TryLock()
        {
            if (IsHost && _step == HostedSessionStep.Lobby && !_startBlocked && _startRule.Allows(_network.Players))
            {
                BeginLock();
            }
        }

        private void BeginLock()
        {
            _network.SetAcceptingJoins(false);
            if (_ended)
            {
                return;
            }

            _stepEnds = Deadline.After(_context.Clock, LockBudget);
            _lobbyRequest = _context.Services.Lobbies.Lock(_opened.Lobby, _stepEnds);
            _madeLobbyRequests.Add(_lobbyRequest);
            MoveTo(HostedSessionStep.Locking);
        }

        // The players can change while the lobby locks, so the start rule is read again:
        // a rule that no longer holds opens the lobby again.
        private void OnLocked()
        {
            if (!_startRule.Allows(_network.Players))
            {
                BeginReopen();
                return;
            }

            MoveTo(HostedSessionStep.Playing);
            if (!_ended)
            {
                MatchCommitted?.Invoke(new MatchStart(_round, _network, null, Array.Empty<PlayerKey>()));
            }
        }

        // The lock failed, or did not answer in time. With nothing in flight, the host answers a dialog.
        // A lock whose work can still run proves nothing about the lobby,
        // so the session ends at once, and the shared cleanup takes that work.
        private void FailLock(PlatformStatus status)
        {
            AbandonOpenRequest();
            _failure = status;
            if (!AreRequestsSettled())
            {
                End(HostedSessionResult.Of(HostedSessionEnd.LobbyUnconfirmed));
                return;
            }

            MoveTo(HostedSessionStep.LockFailed);
        }

        // --- The host: the reopen and the unlock --------------------------------

        // The reopen has one budget for its wait and its unlock.
        // It writes nothing while an earlier lock can still land.
        private void BeginReopen()
        {
            _stepEnds = Deadline.After(_context.Clock, LockBudget);
            if (!AreRequestsSettled())
            {
                MoveTo(HostedSessionStep.AwaitingRequestsSettled);
                return;
            }

            Unlock();
        }

        private void Unlock()
        {
            _lobbyRequest = _context.Services.Lobbies.Unlock(_opened.Lobby, _stepEnds);
            _madeLobbyRequests.Add(_lobbyRequest);
            MoveTo(HostedSessionStep.Unlocking);
        }

        // The lobby takes players again, and only now does the host's door.
        // Players may have readied while the unlock ran.
        private void OnUnlocked()
        {
            _network.SetAcceptingJoins(true);
            if (_ended)
            {
                return;
            }

            MoveTo(HostedSessionStep.Lobby);
            if (!_ended)
            {
                TryLock();
            }
        }

        // The unlock failed, or did not answer in time. With nothing in flight,
        // the host answers a dialog. Else the session ends at once, as for a lock.
        private void FailUnlock(PlatformStatus status)
        {
            AbandonOpenRequest();
            _failure = status;
            if (!AreRequestsSettled())
            {
                End(HostedSessionResult.Of(HostedSessionEnd.LobbyUnconfirmed));
                return;
            }

            MoveTo(HostedSessionStep.UnlockFailed);
        }

        // --- Inputs ------------------------------------------------------------

        // An answer after the step's budget fails as a time-out, also an answer that worked.
        private void OnLobbyRequestCompleted(RequestId request, LobbyResult result)
        {
            if (_ended || request != _lobbyRequest)
            {
                return;
            }

            _lobbyRequest = RequestId.None;
            var late = _stepEnds.HasPassed(_context.Clock);
            var status = result.Outcome.Failed ? result.Outcome.Status : PlatformStatus.TimedOut;
            if (_step == HostedSessionStep.Locking)
            {
                if (result.Outcome.Failed || late)
                {
                    FailLock(status);
                }
                else
                {
                    OnLocked();
                }
            }
            else if (_step == HostedSessionStep.Unlocking)
            {
                if (result.Outcome.Failed || late)
                {
                    FailUnlock(status);
                }
                else
                {
                    OnUnlocked();
                }
            }
        }

        private void OnRosterChanged()
        {
            TakeOverdueStep();
            if (!_ended)
            {
                TryLock();
            }
        }

        // A guest follows the host's start: the host's network reports a state of the new match.
        private void OnMatchStateChanged(MatchState state)
        {
            TakeOverdueStep();
            if (_ended || IsHost || _step != HostedSessionStep.Lobby || state == MatchState.Loading)
            {
                return;
            }

            MoveTo(HostedSessionStep.Playing);
            if (!_ended)
            {
                MatchCommitted?.Invoke(new MatchStart(_round, _network, null, Array.Empty<PlayerKey>()));
            }
        }

        // A network that ended because the device stayed offline keeps the device's connection
        // of that moment, so its words say whether the device has no network or no internet.
        private void OnConnectionLost(ConnectionEnd end)
        {
            TakeOverdueStep();
            if (_ended)
            {
                return;
            }

            if (!IsHost && end.Reason == ConnectionEndReason.HostLeft)
            {
                End(HostedSessionResult.Of(HostedSessionEnd.HostLeft));
                return;
            }

            var connectivity = end.Reason == ConnectionEndReason.ConnectivityLost
                ? _context.Connectivity.Status
                : ConnectivityStatus.Unknown;
            End(HostedSessionResult.ConnectionLost(end, connectivity));
        }

        private void OnLobbyChanged(LobbyHandle lobby)
        {
            if (lobby != _opened.Lobby)
            {
                return;
            }

            TakeOverdueStep();
            if (!_ended)
            {
                CheckLobby();
            }
        }

        private void OnLobbyLost(LobbyHandle lobby)
        {
            if (lobby != _opened.Lobby)
            {
                return;
            }

            TakeOverdueStep();
            if (_ended)
            {
                return;
            }

            if (IsHost)
            {
                End(HostedSessionResult.Of(HostedSessionEnd.LobbyLost));
                return;
            }

            CheckLobby();
        }

        // The host must own its lobby to lock and unlock it. A guest trusts peer 1 only as the host that its
        // join pinned. While a match runs, the match goes on over Party, and the lobby matters again only when
        // the players are back in it: the service can move the owner of the lobby when the host's connection
        // to its notifications drops, so a host that no longer owns its lobby plays the match out,
        // and a guest goes on under the pinned host. The diagnostics get what each check read and which check decided.
        private void CheckLobby()
        {
            var services = _context.Services;
            var readable = services.Lobbies.TryRead(_opened.Lobby, out var view);
            var inMatch = _step == HostedSessionStep.Playing;
            if (IsHost)
            {
                var owns = readable && view!.LocalPlayerIsOwner;
                var playsOn = readable && !owns && inMatch;
                ReportCheck(
                    readable ? view : null,
                    readable ? view!.LocalPlayer : PlayerKey.None,
                    !readable
                        ? HostCheck.LobbyUnread
                        : owns ? HostCheck.HostOwns : playsOn ? HostCheck.HostNotOwnerInMatch : HostCheck.HostNotOwner);
                if (!owns && !playsOn)
                {
                    End(HostedSessionResult.Of(HostedSessionEnd.LobbyLost));
                }

                return;
            }

            var hostKnown = services.Networks.TryGetPeerKey(_opened.Lobby, MatchTransport.HostPeerId, out var host);
            var owner = readable ? view!.Owner : PlayerKey.None;
            var authority = _opened.Authority!;
            var verdict = authority.Judge(
                readable,
                owner,
                hostKnown,
                host,
                inMatch ? GuestStage.Match : GuestStage.Lobby,
                out var check);
            ReportCheck(readable ? view : null, authority.PinnedOwner, check);
            switch (verdict)
            {
                case HostVerdict.OwnerChanged:
                    End(HostedSessionResult.Of(HostedSessionEnd.HostChanged));
                    break;
                case HostVerdict.Lost:
                    End(HostedSessionResult.Of(HostedSessionEnd.HostLeft));
                    break;
            }
        }

        // What one check of the lobby read, against the host that the session knows:
        // the host itself, or the guest's pinned host.
        private void ReportCheck(LobbyView? lobby, PlayerKey knownHost, HostCheck check)
        {
            var facts = lobby is null
                ? MatchLobbyFacts.Unread
                : MatchLobbyFacts.Read(lobby, string.Empty, knownHost, _network.Players.Count);
            var milliseconds = _context.Clock.NowMilliseconds - _beganAtMilliseconds;
            _context.Setup.LobbyDiagnostics.LobbyChecked(
                new HostedLobbyRecord(IsHost, _step, facts, check, milliseconds));
        }

        // The deadline of the step comes before any input: a lock or an unlock past its budget fails as a time-out.
        private void TakeOverdueStep()
        {
            if (_ended || !_stepEnds.HasPassed(_context.Clock))
            {
                return;
            }

            if (_step == HostedSessionStep.Locking)
            {
                FailLock(PlatformStatus.TimedOut);
            }
            else if (_step == HostedSessionStep.AwaitingRequestsSettled || _step == HostedSessionStep.Unlocking)
            {
                FailUnlock(PlatformStatus.TimedOut);
            }
        }

        // True when no request of the session can still change the lobby:
        // each one has an answer other than a time-out, or its work has ended.
        // Each settled request leaves the list, so the list holds only the requests that can still act.
        private bool AreRequestsSettled()
        {
            var lobbies = _context.Services.Lobbies;
            for (var index = _madeLobbyRequests.Count - 1; index >= 0; index--)
            {
                if (lobbies.IsSettled(_madeLobbyRequests[index]))
                {
                    _madeLobbyRequests.RemoveAt(index);
                }
            }

            return _madeLobbyRequests.Count == 0;
        }

        private void MoveTo(HostedSessionStep step)
        {
            _step = step;
            Changed?.Invoke();
        }

        // Every end: the open request goes back, and the lobby, its network and every request that
        // can still act go to the shared cleanup, through the seat. Starts no work of a service.
        private void End(HostedSessionResult result)
        {
            if (_ended)
            {
                return;
            }

            _ended = true;
            AbandonOpenRequest();
            Unsubscribe();
            _network.Dispose();
            var handOver = new SessionHandOver();
            foreach (var request in _madeLobbyRequests)
            {
                handOver.AddLobbyRequest(request);
            }

            handOver.AddLobby(_opened.Lobby);
            _opened.Seat.Close(handOver);
            Ended?.Invoke(result);
        }

        private void AbandonOpenRequest()
        {
            _context.Services.Lobbies.Abandon(_lobbyRequest);
            _lobbyRequest = RequestId.None;
        }

        private void Subscribe()
        {
            var services = _context.Services;
            services.Lobbies.RequestCompleted += OnLobbyRequestCompleted;
            services.Lobbies.LobbyChanged += OnLobbyChanged;
            services.Lobbies.LobbyLost += OnLobbyLost;
            _network.RosterChanged += OnRosterChanged;
            _network.MatchStateChanged += OnMatchStateChanged;
            _network.ConnectionLost += OnConnectionLost;
        }

        private void Unsubscribe()
        {
            var services = _context.Services;
            services.Lobbies.RequestCompleted -= OnLobbyRequestCompleted;
            services.Lobbies.LobbyChanged -= OnLobbyChanged;
            services.Lobbies.LobbyLost -= OnLobbyLost;
            _network.RosterChanged -= OnRosterChanged;
            _network.MatchStateChanged -= OnMatchStateChanged;
            _network.ConnectionLost -= OnConnectionLost;
        }
    }
}
