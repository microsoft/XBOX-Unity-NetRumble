// The one writer of the player's multiplayer activity: it offers the lobby to friends while the lobby takes players.
// Ported from Godot NetRumble platform_session.gd,
// activity_service.gd and matchmaking_flow.gd.
#nullable enable

using System;
using NetRumble.Core.Matchmaking;
using NetRumble.Platform;
using NetRumble.Platform.Networking;
using NetRumble.Platform.Social;

namespace NetRumble.Core.Online
{
    /// <summary>
    /// What the player's session offers through the player's activity: a lobby and who may join it, or nothing.
    /// </summary>
    /// <remarks>The default value offers nothing.</remarks>
    public readonly struct ActivityOffer
    {
        private ActivityOffer(LobbyHandle lobby, ActivityJoinRestriction joinRestriction)
        {
            Lobby = lobby;
            JoinRestriction = joinRestriction;
        }

        /// <summary>No offer: the menus, Practice, or a session that takes no players now.</summary>
        public static ActivityOffer None => default;

        /// <summary>The lobby to offer, or <see cref="LobbyHandle.None"/>.</summary>
        public LobbyHandle Lobby { get; }

        /// <summary>Who may join, when the offer has a lobby.</summary>
        public ActivityJoinRestriction JoinRestriction { get; }

        /// <summary>True when the offer has a lobby.</summary>
        public bool OffersJoin => !Lobby.IsNone;

        /// <summary>
        /// The players who follow this player may join the lobby. <see cref="LobbyHandle.None"/> gives no offer.
        /// </summary>
        public static ActivityOffer ForFollowers(LobbyHandle lobby)
            => lobby.IsNone ? None : new ActivityOffer(lobby, ActivityJoinRestriction.Followers);

        /// <summary>
        /// Only the players whom this player invites may join the lobby. <see cref="LobbyHandle.None"/> gives no offer.
        /// </summary>
        public static ActivityOffer ForInvitedPlayers(LobbyHandle lobby)
            => lobby.IsNone ? None : new ActivityOffer(lobby, ActivityJoinRestriction.InvitedOnly);

        /// <summary>
        /// The offer of a Quick Match: its group for followers while it gathers,
        /// its play lobby for invited players while a later round gathers.
        /// </summary>
        public static ActivityOffer From(QuickMatchActivity activity)
            => activity.Audience switch
            {
                ActivityAudience.Followers => ForFollowers(activity.Lobby),
                ActivityAudience.InviteOnly => ForInvitedPlayers(activity.Lobby),
                _ => None,
            };

        /// <summary>The offer for a log line.</summary>
        public override string ToString() => OffersJoin ? JoinRestriction + " (" + Lobby + ")" : "no offer";
    }

    /// <summary>The two writes of an activity.</summary>
    /// <remarks>Zero is not a write, so an unset value never reads as one.</remarks>
    public enum ActivityWriteKind : byte
    {
        /// <summary>Publish the activity with an offer.</summary>
        Publish = 1,

        /// <summary>Delete the activity, so that the platform offers no join.</summary>
        Clear = 2,
    }

    /// <summary>Why the activity offers no join.</summary>
    public enum ActivityClearReason : byte
    {
        /// <summary>The activity offers a join.</summary>
        None = 0,

        /// <summary>
        /// No session offers a lobby: the menus, Practice,
        /// a session that ended, or a session whose host takes no new players.
        /// </summary>
        NoOffer = 1,

        /// <summary>The offered lobby takes no new players: a match started, or a group stopped to search.</summary>
        LobbyLocked = 2,

        /// <summary>
        /// The offered lobby's view or its connection string is not there:
        /// it has not arrived yet, or the player left the lobby.
        /// </summary>
        LobbyNotReadable = 3,

        /// <summary>The game quits.</summary>
        Retired = 4,
    }

    /// <summary>The end of one write of the activity, for the log.</summary>
    /// <remarks>
    /// <see cref="ToString"/> gives the log line, which shows no connection string and names no player.
    /// </remarks>
    public readonly struct ActivityWriteResult
    {
        internal ActivityWriteResult(
            ActivityWriteKind kind,
            PlatformResult outcome,
            in ActivityContent content,
            ActivityClearReason clearReason,
            int attempt,
            bool forEarlierAccount)
        {
            Kind = kind;
            Outcome = outcome;
            JoinRestriction = kind == ActivityWriteKind.Publish ? content.JoinRestriction : default;
            CurrentPlayers = kind == ActivityWriteKind.Publish ? content.CurrentPlayers : 0;
            MaxPlayers = kind == ActivityWriteKind.Publish ? content.MaxPlayers : 0;
            ClearReason = clearReason;
            Attempt = attempt;
            ForEarlierAccount = forEarlierAccount;
        }

        /// <summary>The write.</summary>
        public ActivityWriteKind Kind { get; }

        /// <summary>How the write ended.</summary>
        public PlatformResult Outcome { get; }

        /// <summary>Who could join, for a publish.</summary>
        public ActivityJoinRestriction JoinRestriction { get; }

        /// <summary>The players in the match, for a publish.</summary>
        public int CurrentPlayers { get; }

        /// <summary>The most players of the match, for a publish.</summary>
        public int MaxPlayers { get; }

        /// <summary>Why the activity offers no join, for a clear.</summary>
        public ActivityClearReason ClearReason { get; }

        /// <summary>1 for the first write of a wanted state, 2 and more for each retry after a failed write.</summary>
        public int Attempt { get; }

        /// <summary>True when the account changed while the write ran. The publisher then ignored the result.</summary>
        public bool ForEarlierAccount { get; }

        /// <summary>The result as one log line.</summary>
        public override string ToString()
        {
            var detail = Kind == ActivityWriteKind.Publish
                ? JoinRestriction + ", " + CurrentPlayers + " of " + MaxPlayers + " players"
                : ClearReason.ToString();
            return Kind
                + " "
                + Outcome
                + " ("
                + detail
                + ", attempt "
                + Attempt
                + (ForEarlierAccount ? ", for an earlier account" : string.Empty)
                + ")";
        }
    }

    /// <summary>
    /// The one writer of the player's multiplayer activity. It offers the lobby of the player's session to friends
    /// while the lobby takes players, it clears the offer when the lobby stops taking them, and it brings the
    /// platform's record to that wanted state, one write at a time.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The wanted state.</b> At each tick, the start-up gives the offer of the player's session: the lobby of a
    /// hosted session for followers while the session is in its lobby, the group of a Quick Match for followers while
    /// it gathers, or its play lobby for invited players while a later round gathers. The publisher reads the
    /// offered lobby itself. A lobby that is locked offers no join, so the activity goes when a match starts, also on
    /// a guest, because the host locks the lobby at each start. The numbers of players come from the lobby's members
    /// and size, so the activity stays current while players come and go.
    /// </para>
    /// <para>
    /// <b>The service's state.</b> The publisher keeps what the service last confirmed: published with a content, or
    /// cleared. A write that the service did not confirm may still have landed, so after it the state is unknown, and
    /// unknown always differs from the wanted state. So a failed publish that a close follows still sends the close.
    /// </para>
    /// <para>
    /// <b>One write at a time.</b> A new write starts only after the earlier one ended, and it reads the wanted state
    /// when it starts. So an older publish never lands after a newer clear. A change of the numbers alone waits half a
    /// second, so that many joins cost one write.
    /// </para>
    /// <para>
    /// <b>Retries after a failed answer only.</b> When the service answers a write with a failure that a later try
    /// can fix, the publisher tries again after 1, 2 and then 4 seconds, and then waits for a new wanted state.
    /// It never cuts, repeats or times a write that has not answered: XBOX services limit each call,
    /// and the counts of the writes that began and that ended show a write that never ends.
    /// After <see cref="Retire"/>, a failed answer ends the work, with no retry and no other write,
    /// because the platform removes the activity itself when the player stops playing the game.
    /// </para>
    /// <para>
    /// <b>Life.</b> The start-up makes one publisher, ticks it at each fixed step, stops it at a suspend and starts it
    /// again at the resume, forgets the service's state at a change of account, and retires it at a quit, when the
    /// quit's drain waits while <see cref="HasWorkLeft"/> is true.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    public sealed class ActivityPublisher
    {
        private const long NotScheduled = -1;

        // A change of the numbers of players alone waits this long, so that many joins cost one write.
        private const long CountsDelayMilliseconds = 500;

        // The waits before each retry of a failed write.
        // After the last one, the publisher waits for a new wanted state.
        private static readonly long[] RetryDelaysMilliseconds = { 1000, 2000, 4000 };

        private readonly IActivityWriter _writer;
        private readonly ILobbies _lobbies;
        private readonly ILobbyConnectionStrings _connectionStrings;
        private readonly IMonotonicClock _clock;

        // One buffer for every copy of a connection string, so a tick allocates nothing.
        private readonly char[] _connectionBuffer;

        private ActivityWriteKind _wantedKind = ActivityWriteKind.Clear;
        private ActivityContent _wantedContent;
        private ActivityClearReason _clearReason = ActivityClearReason.NoOffer;

        // The text of the wanted lobby's connection string. A new string is made only when the lobby changes.
        private string? _connectionString;

        private ServiceState _service = ServiceState.Cleared;
        private ActivityContent _serviceContent;
        private ActivityContent? _inviteContent;
        private int _inviteEpoch;

        private RequestId _write;
        private ActivityWriteKind _writeKind;
        private ActivityContent _writeContent;
        private ActivityClearReason _writeClearReason;
        private int _writeEpoch;
        private int _writeAttempt;

        private int _retriesUsed;
        private long _retryAt = NotScheduled;
        private long _countsDueAt = NotScheduled;
        private bool _hasFailedState;
        private ActivityWriteKind _failedKind;
        private ActivityContent _failedContent;

        private int _epoch;
        private bool _suspended;
        private bool _retired;

        // After the retire, a failed answer ends the work: no retry and no other write.
        private bool _endedAfterRetire;
        private int _writesBegun;
        private int _writesEnded;

        /// <param name="writer">The writer of the player's activity.</param>
        /// <param name="lobbies">The lobbies, for the offered lobby's lock, members and size.</param>
        /// <param name="connectionStrings">The connection strings of the lobbies that the player is in.</param>
        /// <param name="clock">The clock of the online flows.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public ActivityPublisher(
            IActivityWriter writer,
            ILobbies lobbies,
            ILobbyConnectionStrings connectionStrings,
            IMonotonicClock clock)
        {
            _writer = writer ?? throw new ArgumentNullException(nameof(writer));
            _lobbies = lobbies ?? throw new ArgumentNullException(nameof(lobbies));
            _connectionStrings = connectionStrings ?? throw new ArgumentNullException(nameof(connectionStrings));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _connectionBuffer = new char[Math.Max(1, connectionStrings.MaxLength)];
            _writer.Completed += OnWriteCompleted;
        }

        private enum ServiceState : byte
        {
            Unknown = 0,
            Published = 1,
            Cleared = 2,
        }

        /// <summary>
        /// A write ended. Raised once for each write, also for one that ended after a change of account.
        /// </summary>
        public event Action<ActivityWriteResult>? WriteEnded;

        /// <summary>
        /// The writes that began. With <see cref="WritesEnded"/>, the log shows a write that never ends.
        /// </summary>
        public int WritesBegun => _writesBegun;

        /// <summary>The writes that ended.</summary>
        public int WritesEnded => _writesEnded;

        public bool OffersJoin => _wantedKind == ActivityWriteKind.Publish;

        public bool IsInviteReady => OffersJoin
            && !_retired
            && !_suspended
            && _inviteContent is { } confirmed
            && SameOffer(confirmed, _wantedContent)
            && _inviteEpoch == _epoch;

        /// <summary>
        /// True while the publisher still works toward the wanted state: a write runs, or a write is due, also one that
        /// waits for its retry. The quit's drain waits while it is true, within the drain's deadline.
        /// </summary>
        public bool HasWorkLeft => !_write.IsNone || (!_suspended && NeedsWrite() && !HasFailedForGood());

        /// <summary>
        /// Brings the activity toward the offer of the player's session. Call it once at each fixed step,
        /// with the offer of the session that runs, or <see cref="ActivityOffer.None"/>.
        /// Allocates nothing, except the text of a new lobby's connection string.
        /// </summary>
        public void Tick(in ActivityOffer offer)
        {
            if (!_retired)
            {
                UpdateWantedState(offer);
            }

            if (!_suspended && _write.IsNone)
            {
                StartWriteWhenDue();
            }
        }

        /// <summary>
        /// A suspend: no write starts until <see cref="Resume"/>.
        /// A write that runs still ends, and the publisher takes its answer.
        /// </summary>
        public void Suspend() => _suspended = true;

        /// <summary>The resume: writes start again, and a write that is due starts at the next tick.</summary>
        public void Resume()
        {
            _suspended = false;
            StartEpisode();
        }

        /// <summary>
        /// A sign-out or a change of account: the activity of the earlier account
        /// is out of reach, so the publisher starts the next account at "cleared",
        /// and it ignores the answer of a write that still runs for the earlier account.
        /// </summary>
        public void ForgetAccount()
        {
            _epoch++;
            _inviteContent = null;
            _service = ServiceState.Cleared;
            _serviceContent = default;
            StartEpisode();
        }

        /// <summary>
        /// The game quits: the activity offers no join from now on, and its clear starts at once when no write runs.
        /// A failed answer after this call ends the work, with no retry, so the quit's drain does not wait for retries.
        /// Starts no work of a service in the call; the writer starts it in its own update.
        /// </summary>
        public void Retire()
        {
            _retired = true;
            _inviteContent = null;
            _wantedKind = ActivityWriteKind.Clear;
            _clearReason = ActivityClearReason.Retired;
            StartEpisode();
            if (!_suspended && _write.IsNone && NeedsWrite())
            {
                StartWrite();
            }
        }

        private void UpdateWantedState(in ActivityOffer offer)
        {
            if (!offer.OffersJoin)
            {
                WantClear(ActivityClearReason.NoOffer);
                return;
            }

            if (!_lobbies.TryRead(offer.Lobby, out var view))
            {
                WantClear(ActivityClearReason.LobbyNotReadable);
                return;
            }

            if (view.IsLocked)
            {
                WantClear(ActivityClearReason.LobbyLocked);
                return;
            }

            if (!_connectionStrings.TryCopy(offer.Lobby, _connectionBuffer, out var length)
                || length <= 0
                || length > _connectionBuffer.Length)
            {
                WantClear(ActivityClearReason.LobbyNotReadable);
                return;
            }

            var maxPlayers = Math.Max(1, view.Setup.MaxMembers);
            var currentPlayers = Math.Min(view.Members.Length, maxPlayers);
            WantPublish(
                new ReadOnlySpan<char>(_connectionBuffer, 0, length),
                offer.JoinRestriction,
                currentPlayers,
                maxPlayers);
        }

        private void WantClear(ActivityClearReason reason)
        {
            _inviteContent = null;

            if (_wantedKind != ActivityWriteKind.Clear)
            {
                StartEpisode();
            }

            _wantedKind = ActivityWriteKind.Clear;
            _clearReason = reason;
        }

        private void WantPublish(
            ReadOnlySpan<char> connectionString,
            ActivityJoinRestriction joinRestriction,
            int currentPlayers,
            int maxPlayers)
        {
            if (_connectionString is null || !connectionString.SequenceEqual(_connectionString.AsSpan()))
            {
                _connectionString = connectionString.ToString();
            }

            var content = new ActivityContent(_connectionString, joinRestriction, currentPlayers, maxPlayers);

            // A new lobby or a new restriction is a new thing to ask the service for; new numbers alone are not.
            if (_wantedKind != ActivityWriteKind.Publish || !SameOffer(content, _wantedContent))
            {
                StartEpisode();
            }

            _wantedKind = ActivityWriteKind.Publish;
            _wantedContent = content;
            _clearReason = ActivityClearReason.None;
        }

        private void StartWriteWhenDue()
        {
            if (!NeedsWrite())
            {
                _countsDueAt = NotScheduled;
                return;
            }

            if (HasFailedForGood())
            {
                return;
            }

            var now = _clock.NowMilliseconds;
            if (_retryAt != NotScheduled)
            {
                if (now < _retryAt)
                {
                    return;
                }

                _retryAt = NotScheduled;
            }

            if (OnlyTheNumbersDiffer())
            {
                if (_countsDueAt == NotScheduled)
                {
                    _countsDueAt = now + CountsDelayMilliseconds;
                    return;
                }

                if (now < _countsDueAt)
                {
                    return;
                }
            }

            StartWrite();
        }

        private void StartWrite()
        {
            _countsDueAt = NotScheduled;
            _writeKind = _wantedKind;
            _writeContent = _wantedContent;
            _writeClearReason = _clearReason;
            _writeEpoch = _epoch;
            _writeAttempt = _retriesUsed + 1;

            if (_writeKind != ActivityWriteKind.Publish
                || (_inviteContent is { } confirmed && !SameOffer(confirmed, _writeContent)))
            {
                _inviteContent = null;
            }

            // A write that the service does not confirm may still land,
            // so what the service has is unknown until the answer.
            _service = ServiceState.Unknown;
            _writesBegun++;
            _write = _writeKind == ActivityWriteKind.Publish ? _writer.Publish(in _writeContent) : _writer.Clear();
        }

        private void OnWriteCompleted(RequestId request, PlatformResult result)
        {
            if (request.IsNone || request != _write)
            {
                return;
            }

            _write = RequestId.None;
            _writesEnded++;
            var forEarlierAccount = _writeEpoch != _epoch;
            if (!forEarlierAccount)
            {
                TakeResult(result);
            }

            WriteEnded?.Invoke(
                new ActivityWriteResult(
                    _writeKind,
                    result,
                    in _writeContent,
                    _writeClearReason,
                    _writeAttempt,
                    forEarlierAccount));
        }

        private void TakeResult(PlatformResult result)
        {
            if (result.Succeeded)
            {
                _service = _writeKind == ActivityWriteKind.Publish ? ServiceState.Published : ServiceState.Cleared;
                _serviceContent = _writeContent;
                if (_writeKind == ActivityWriteKind.Publish)
                {
                    _inviteContent = _writeContent;
                    _inviteEpoch = _writeEpoch;
                }
                else
                {
                    _inviteContent = null;
                }

                _retriesUsed = 0;
                _hasFailedState = false;
                return;
            }

            _service = ServiceState.Unknown;

            // The game quits, and the platform removes the activity itself when the player stops playing the game.
            if (_retired)
            {
                _endedAfterRetire = true;
                return;
            }

            if (CanFixByRetry(result.Status) && _retriesUsed < RetryDelaysMilliseconds.Length)
            {
                _retryAt = _clock.NowMilliseconds + RetryDelaysMilliseconds[_retriesUsed];
                _retriesUsed++;
                return;
            }

            // Out of retries, or a failure that a retry cannot fix.
            // The state stays unknown, and a new wanted state asks again.
            _hasFailedState = true;
            _failedKind = _writeKind;
            _failedContent = _writeContent;
        }

        // A new thing to ask the service for gets its own retries, and it starts at once.
        private void StartEpisode()
        {
            _retriesUsed = 0;
            _retryAt = NotScheduled;
            _countsDueAt = NotScheduled;
            _hasFailedState = false;
        }

        private bool NeedsWrite()
            => _wantedKind == ActivityWriteKind.Clear
                ? _service != ServiceState.Cleared
                : _service != ServiceState.Published || _serviceContent != _wantedContent;

        private bool OnlyTheNumbersDiffer()
            => _wantedKind == ActivityWriteKind.Publish
                && _service == ServiceState.Published
                && SameOffer(_serviceContent, _wantedContent);

        private bool HasFailedForGood()
            => _endedAfterRetire
                || (_hasFailedState
                    && _failedKind == _wantedKind
                    && (_wantedKind == ActivityWriteKind.Clear || _failedContent == _wantedContent));

        private static bool SameOffer(in ActivityContent left, in ActivityContent right)
            => left.JoinRestriction == right.JoinRestriction
                && string.Equals(left.ConnectionString, right.ConnectionString, StringComparison.Ordinal);

        // A failure of the service or of the network can pass.
        // No user, no service and no privilege do not pass by themselves.
        private static bool CanFixByRetry(PlatformStatus status)
            => status == PlatformStatus.Failed
                || status == PlatformStatus.NetworkFailure
                || status == PlatformStatus.TimedOut;
    }
}
