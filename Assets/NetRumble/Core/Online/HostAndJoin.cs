// The one entry point of Host Match and Join Match for the signed-in player, one attempt at a time.
// Ported from Godot NetRumble net_manager.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core.Net;
using NetRumble.Core.Tuning;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Online
{
    /// <summary>Where the current attempt of Host Match or Join Match is.</summary>
    public enum HostAndJoinPhase : byte
    {
        /// <summary>No attempt runs.</summary>
        Idle = 0,

        /// <summary>The entry checks the device's connection, the privileges and the earlier online work.</summary>
        Entering = 1,

        /// <summary>The opening makes the hosted match, or joins one by its code.</summary>
        Opening = 2,

        /// <summary>
        /// The hosted session runs: the lobby, its matches, and the host's close and reopen of admission.
        /// </summary>
        InSession = 3,
    }

    /// <summary>
    /// The one entry point of Host Match and Join Match for the signed-in player. The screens send the
    /// player's choices here, and the game's suspend, sign-out and quit steps call <see cref="Retire"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>One attempt at a time.</b> An attempt runs the entry (<see cref="OnlineEntry"/>),
    /// then the opening (<see cref="HostMatchFlow"/> or <see cref="JoinMatchFlow"/>),
    /// then the hosted session (<see cref="HostedSession"/>). Each part raises exactly one result,
    /// and the attempt ends with the first result that is not a success. Each result names its end,
    /// so the start-up can write it to the log. The join of an invitation into a hosted match
    /// starts at the opening (<see cref="TryEnterInvited"/>), because its own join ran the entry.
    /// </para>
    /// <para>
    /// <b>The seat.</b> The entry opens the attempt's seat of the shared cleanup, and the opening and then the session
    /// own it. The attempt closes its seat once, at its end, with everything that it still holds. No seat moves from
    /// one attempt to the next: a newer join starts only after the older attempt ended and the shared cleanup is clear,
    /// and then it passes the entry with its own seat. The callers do that waiting, outside this class.
    /// </para>
    /// <para>
    /// <b>The chat.</b> The attempt opens the chat of its session with the entry's answer of the
    /// communications privilege, before the player joins a network. It starts and ends the chat of each match,
    /// gives the chat the players of the network, and ends the chat at the end of the session.
    /// For the join of an invitation, the invitation's join opened the chat, and the attempt ends it.
    /// </para>
    /// <para>
    /// <b>One start path.</b> <see cref="MatchCommitted"/> carries the same
    /// value as Quick Match's: the start path starts each match from it.
    /// </para>
    /// <para>
    /// <b>Life.</b> The start-up makes one for each signed-in player, with the same entry as Quick Match. It calls
    /// <see cref="Tick"/> at each fixed step, after the services' update. The entry has its own tick.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    public sealed class HostAndJoin : IOnlineRoster
    {
        private readonly OnlineEntry _entry;
        private readonly MatchChat _chat;
        private readonly OnlineContext _context;
        private readonly StartRule _startRule;
        private readonly List<PlayerKey> _playerKeys = new List<PlayerKey>();
        private HostAndJoinPhase _phase;
        private OpeningKind _kind;
        private JoinCode _code;
        private OpeningEnd _stopAsked;
        private HostMatchFlow? _host;
        private JoinMatchFlow? _join;
        private HostedSession? _session;

        /// <param name="entry">The entry check of every online session. Quick Match uses the same one.</param>
        /// <param name="chat">The chat logic of the signed-in player.</param>
        /// <param name="context">The services, the clock, the device's connection and the setup.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public HostAndJoin(OnlineEntry entry, MatchChat chat, OnlineContext context)
        {
            _entry = entry ?? throw new ArgumentNullException(nameof(entry));
            _chat = chat ?? throw new ArgumentNullException(nameof(chat));
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _startRule = StartRule.ForHostMatch(context.Setup.GameMode);
            _entry.Ended += OnEntryEnded;
        }

        /// <summary>
        /// The entry of this attempt ended. Raised exactly once for each attempt that reached the entry.
        /// </summary>
        public event Action<OnlineEntryResult>? EntryEnded;

        /// <summary>
        /// The opening of this attempt ended. Raised exactly once for each attempt whose entry passed,
        /// whose code was refused, or that the join of an invitation started.
        /// </summary>
        public event Action<OpeningResult>? OpeningEnded;

        /// <summary>The hosted session of this attempt ended. Raised exactly once for each session.</summary>
        public event Action<HostedSessionResult>? SessionEnded;

        /// <summary>
        /// The session committed to a match: the start path starts it now,
        /// on the network that the start names. Start a match of Host Match only on this event.
        /// </summary>
        public event Action<MatchStart>? MatchCommitted;

        /// <summary>Something that the screens show changed: the phase or the step. Read them again.</summary>
        public event Action? Changed;

        /// <summary>Where the current attempt is.</summary>
        public HostAndJoinPhase Phase => _phase;

        /// <summary>True while an attempt runs: its entry, its opening or its session.</summary>
        public bool HasOnlineSession => _phase != HostAndJoinPhase.Idle;

        /// <summary>
        /// True while the attempt holds a match network: its opening has made or joined one, or its session runs.
        /// A suspend that retires the attempt then leaves a match, so the player hears why after the resume.
        /// An entry, or an opening before its network, leaves no match.
        /// </summary>
        public bool HoldsMatchNetwork
            => _session is not null || (_host?.HasNetwork ?? false) || (_join?.HasNetwork ?? false);

        /// <summary>Which opening the current attempt makes. Only meaningful while an attempt runs.</summary>
        public OpeningKind Kind => _kind;

        /// <summary>Where the hosted session is, or null while no session runs.</summary>
        public HostedSessionStep? SessionStep => _session?.Step;

        /// <summary>
        /// True on a host that stayed in the lobby after a lock that failed:
        /// no match starts until the host presses Ready again.
        /// </summary>
        public bool IsStartBlocked => _session?.IsStartBlocked ?? false;

        /// <summary>For a failure dialog of the session: the status of the request that failed.</summary>
        public PlatformStatus SessionFailure => _session?.Failure ?? PlatformStatus.Ok;

        /// <summary>
        /// The match's code, which the host shows while its admission is open;
        /// empty at every other time. Never write it to a log.
        /// </summary>
        public JoinCode Code => _session?.Code ?? default;

        /// <summary>
        /// The match network of the session, whose roster the lobby shows, or null while no session runs.
        /// </summary>
        public IMatchNetwork? Network => _session?.Network;

        /// <summary>The rules of the matches of Host Match and Join Match: the game mode of the setup.</summary>
        public GameModeConfig Rules => _context.Setup.GameMode;

        /// <summary>
        /// The number of players that the session's lobby takes, for the lobby's roster:
        /// the size of the lobby that the session reads, else the size of the setup's game mode. Allocates nothing.
        /// </summary>
        public int Capacity => _session?.Capacity ?? _context.Setup.GameMode.PlayerCount;

        /// <summary>
        /// The lobby that the player's activity may offer to followers, or <see cref="LobbyHandle.None"/>
        /// while no session is in its lobby, or while its host takes no new players.
        /// The start-up gives it to the publisher at each fixed step.
        /// </summary>
        public LobbyHandle ActivityLobby => _session?.ActivityLobby ?? LobbyHandle.None;

        /// <summary>
        /// The lobby of the session that runs, at every step of the session, or <see cref="LobbyHandle.None"/>.
        /// The start-up compares it with an invitation: an invitation to this lobby changes nothing.
        /// </summary>
        public LobbyHandle SessionLobby => _session?.Lobby ?? LobbyHandle.None;

        /// <summary>
        /// The player chose Host Match: starts an attempt with the entry.
        /// Returns false, and starts nothing, while an attempt or another entry runs.
        /// </summary>
        public bool TryHost()
        {
            if (_phase != HostAndJoinPhase.Idle || !_entry.TryBegin())
            {
                return false;
            }

            BeginEntry(OpeningKind.Host, default);
            return true;
        }

        /// <summary>
        /// The player typed a code and chose Join: starts an attempt. Returns false, and starts nothing,
        /// while an attempt or another entry runs. A text that is not a join code ends the attempt at
        /// once with <see cref="OpeningEnd.BadCode"/>, before the entry and before any call of a service.
        /// </summary>
        public bool TryJoin(string? typedCode)
        {
            if (_phase != HostAndJoinPhase.Idle || _entry.IsRunning)
            {
                return false;
            }

            if (!JoinCode.TryParse(typedCode, out var code))
            {
                OpeningEnded?.Invoke(OpeningResult.BadCode());
                return true;
            }

            if (!_entry.TryBegin())
            {
                return false;
            }

            BeginEntry(OpeningKind.Join, code);
            return true;
        }

        /// <summary>
        /// The join of an invitation found a hosted match: this attempt takes the invitation's seat and the
        /// lobby that the invitation's join entered, and it runs the rest of a join as after a typed code:
        /// the check of the lobby, the code that the lobby advertises, the network and the host's admission,
        /// all by <paramref name="ends"/>, the deadline of the invitation's join. That join passed the entry and
        /// began the chat of the session, so this attempt has no entry, and it does not begin the chat again;
        /// it ends the chat as for its own attempts. Returns false, and takes nothing, while an attempt runs;
        /// the caller then keeps the seat and the lobby. Starts no work of a service in the call.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="seat"/> is null.</exception>
        /// <exception cref="ArgumentException">The seat is closed,
        /// or the lobby is <see cref="LobbyHandle.None"/>.</exception>
        public bool TryEnterInvited(OnlineSeat seat, LobbyHandle lobby, Deadline ends)
        {
            if (seat is null)
            {
                throw new ArgumentNullException(nameof(seat));
            }

            if (!seat.IsOpen || lobby.IsNone)
            {
                throw new ArgumentException(
                    "The join of an invitation brings its open seat and the lobby that it joined.",
                    nameof(lobby));
            }

            if (_phase != HostAndJoinPhase.Idle)
            {
                return false;
            }

            _phase = HostAndJoinPhase.Opening;
            _kind = OpeningKind.Join;
            _code = default;
            _stopAsked = 0;
            var join = JoinMatchFlow.ForInvitation(_context, seat, lobby, ends);
            join.Ended += OnOpeningEnded;
            _join = join;
            join.Begin();
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// The player canceled the opening. The opening ends with no message.
        /// During the entry, the cancel counts when the entry ends: an entry that passes
        /// then closes its seat and opens nothing. Use <see cref="Leave"/> in a session.
        /// </summary>
        public void Cancel()
        {
            switch (_phase)
            {
                case HostAndJoinPhase.Entering:
                    AskStop(OpeningEnd.Canceled);
                    break;
                case HostAndJoinPhase.Opening:
                    _host?.Cancel();
                    _join?.Cancel();
                    break;
            }
        }

        /// <summary>
        /// A newer join takes this attempt's place: the opening ends with no message,
        /// and it starts no work of a service. During the entry, it counts when the entry ends,
        /// as a cancel does. Call it first, then start the newer join only once this attempt
        /// ended and the shared cleanup is clear. A session ends with <see cref="Leave"/>.
        /// </summary>
        public void Replace()
        {
            switch (_phase)
            {
                case HostAndJoinPhase.Entering:
                    AskStop(OpeningEnd.Replaced);
                    break;
                case HostAndJoinPhase.Opening:
                    _host?.Replace();
                    _join?.Replace();
                    break;
            }
        }

        /// <summary>
        /// Gets the key of a player of the session's network, from the player's authenticated Party endpoint,
        /// for the player's confirmed name and for the mute of the player's voice.
        /// False while no session runs, and while the network does not know the player's key yet.
        /// The key names a player: never write it to a log. Allocates nothing.
        /// </summary>
        public bool TryGetPlayerKey(int peerId, out PlayerKey key)
        {
            if (_session is { } session)
            {
                return session.TryGetPlayerKey(peerId, out key);
            }

            key = PlayerKey.None;
            return false;
        }

        /// <summary>The player pressed Ready in the lobby, or took it back.</summary>
        public void SetReady(bool ready) => _session?.SetReady(ready);

        /// <summary>The player chose the look of the ship in the lobby.</summary>
        public void SetAppearance(int colorId, int styleId) => _session?.SetAppearance(colorId, styleId);

        /// <summary>The host's Try Again in the dialog of a lock or an unlock that failed.</summary>
        public void TryAgain() => _session?.TryAgain();

        /// <summary>The host's Stay In Lobby in the dialog of a lock that failed.</summary>
        public void StayInLobby() => _session?.StayInLobby();

        /// <summary>
        /// The player is back in the lobby after a match: its chat ends, and the session opens the lobby again.
        /// </summary>
        public void ReturnToLobby()
        {
            if (_session is { Step: HostedSessionStep.Playing } session)
            {
                _chat.EndMatch();
                session.ReturnToLobby();
            }
        }

        /// <summary>
        /// The player leaves the session, also from the dialog of
        /// an unlock that failed. The session ends with no message.
        /// </summary>
        public void Leave() => _session?.Leave();

        /// <summary>
        /// A suspend, a sign-out, a quit or a change of account: ends the attempt with no message,
        /// whatever its part, and ends the chat. Starts no work of a service.
        /// </summary>
        public void Retire()
        {
            switch (_phase)
            {
                case HostAndJoinPhase.Entering:
                    AskStop(OpeningEnd.Retired);
                    _entry.Retire();
                    break;
                case HostAndJoinPhase.Opening:
                    _host?.Retire();
                    _join?.Retire();
                    break;
                case HostAndJoinPhase.InSession:
                    _session?.Retire();
                    break;
            }
        }

        /// <summary>
        /// Runs the opening and the session: their deadlines and their counts.
        /// Call it once at each fixed step. Allocates nothing.
        /// </summary>
        public void Tick()
        {
            _host?.Tick();
            _join?.Tick();
            _session?.Tick();
        }

        // --- The entry -----------------------------------------------------------

        private void BeginEntry(OpeningKind kind, JoinCode code)
        {
            _phase = HostAndJoinPhase.Entering;
            _kind = kind;
            _code = code;
            _stopAsked = 0;
            Changed?.Invoke();
        }

        // A cancel, a replacement or a retire during the entry. The first one counts.
        private void AskStop(OpeningEnd end)
        {
            if (_stopAsked == 0)
            {
                _stopAsked = end;
            }
        }

        // The entry is shared with Quick Match, so only the end of this attempt's entry counts here.
        private void OnEntryEnded(OnlineEntryResult result)
        {
            if (_phase != HostAndJoinPhase.Entering)
            {
                return;
            }

            if (!result.Passed)
            {
                _phase = HostAndJoinPhase.Idle;
                EntryEnded?.Invoke(result);
                Changed?.Invoke();
                return;
            }

            // The seat is this attempt's from here, also when a handler stops the attempt.
            var seat = result.Seat!;
            EntryEnded?.Invoke(result);
            if (_stopAsked != 0)
            {
                seat.Close(new SessionHandOver());
                EndOpening(OpeningResult.Of(_kind, _stopAsked));
                return;
            }

            _chat.BeginSession(result.Communications.Check);
            _phase = HostAndJoinPhase.Opening;
            if (_kind == OpeningKind.Host)
            {
                var host = new HostMatchFlow(_context, seat);
                host.Ended += OnOpeningEnded;
                _host = host;
                host.Begin();
            }
            else
            {
                var join = new JoinMatchFlow(_context, seat, _code);
                join.Ended += OnOpeningEnded;
                _join = join;
                join.Begin();
            }

            Changed?.Invoke();
        }

        // --- The opening ---------------------------------------------------------

        private void OnOpeningEnded(OpeningResult result)
        {
            if (_host is { } host)
            {
                host.Ended -= OnOpeningEnded;
                _host = null;
            }

            if (_join is { } join)
            {
                join.Ended -= OnOpeningEnded;
                _join = null;
            }

            if (!result.Succeeded)
            {
                EndChat(result.End == OpeningEnd.Retired);
                EndOpening(result);
                return;
            }

            var session = new HostedSession(_context, result.Session!, _startRule);
            session.Ended += OnSessionEnded;
            session.MatchCommitted += OnMatchCommitted;
            session.Changed += OnSessionChanged;
            session.Network.RosterChanged += OnRosterChanged;
            _session = session;
            _phase = HostAndJoinPhase.InSession;
            OnRosterChanged();
            OpeningEnded?.Invoke(result);
            Changed?.Invoke();
        }

        private void EndOpening(OpeningResult result)
        {
            _phase = HostAndJoinPhase.Idle;
            OpeningEnded?.Invoke(result);
            Changed?.Invoke();
        }

        // --- The session ---------------------------------------------------------

        private void OnSessionEnded(HostedSessionResult result)
        {
            if (_session is { } session)
            {
                session.Ended -= OnSessionEnded;
                session.MatchCommitted -= OnMatchCommitted;
                session.Changed -= OnSessionChanged;
                session.Network.RosterChanged -= OnRosterChanged;
                _session = null;
            }

            EndChat(result.End == HostedSessionEnd.Retired);
            _phase = HostAndJoinPhase.Idle;
            SessionEnded?.Invoke(result);
            Changed?.Invoke();
        }

        private void OnMatchCommitted(MatchStart start)
        {
            _chat.BeginMatch();
            MatchCommitted?.Invoke(start);
        }

        private void OnSessionChanged() => Changed?.Invoke();

        // The chat may show the texts of the network's players only.
        private void OnRosterChanged()
        {
            if (_session is { } session)
            {
                session.CollectPlayerKeys(_playerKeys);
                _chat.SetRoster(_playerKeys);
            }
        }

        private void EndChat(bool retired)
        {
            if (retired)
            {
                _chat.Retire();
            }
            else
            {
                _chat.EndSession();
            }
        }
    }
}
