// The signed-in player's chat in an online session: permission, microphone, mutes, typed text, the log and captions.
// Ported from Godot NetRumble net_manager.gd, chat_service.gd and platform_session.gd,
// and from MonoGame NetRumble GameCorePartyService.cs and SttOverlay.cs.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Online
{
    /// <summary>How a send of typed text ended, or why the chat refused to start it.</summary>
    /// <remarks>Zero is not a status, so an unset value never reads as one.</remarks>
    public enum ChatSendStatus : byte
    {
        /// <summary>
        /// The chat service took the text, and the log shows it as the local player's row. That does
        /// not prove that another player received it.
        /// </summary>
        Sent = 1,

        /// <summary>
        /// Refused: the text has only white space, or more than <see cref="MatchChat.MaxTextLength"/> characters.
        /// </summary>
        TextLength = 2,

        /// <summary>Refused: typed text is only for an online match, not for the lobby or the menus.</summary>
        NotInMatch = 3,

        /// <summary>
        /// Refused: the communications privilege stopped chat for the session (<see cref="ChatSendEnd.Restriction"/>).
        /// </summary>
        ChatStopped = 4,

        /// <summary>The local player's chat is in no network now.</summary>
        ChatUnavailable = 5,

        /// <summary>Refused: another send runs. One send runs at a time.</summary>
        Busy = 6,

        /// <summary>No player may receive the text now, so nothing was sent.</summary>
        NoRecipient = 7,

        /// <summary>The text check of XBOX services refused the text, so nothing was sent.</summary>
        Refused = 8,

        /// <summary>The text check gave no answer, or it failed. It fails closed, so nothing was sent.</summary>
        NotChecked = 9,

        /// <summary>The chat, or what the player may do, changed during the send, so nothing was sent.</summary>
        ChatChanged = 10,

        /// <summary>The match or the session ended during the send. The log shows no row for it.</summary>
        MatchEnded = 11,

        /// <summary>The send did not end within <see cref="OnlineTimeBudgets.ChatSendSeconds"/>.</summary>
        TimedOut = 12,

        /// <summary>The send failed for another reason.</summary>
        Failed = 13,

        /// <summary>
        /// A suspend, a sign-out, a quit or a change of account ended the send. It shows no message,
        /// because that event shows its own.
        /// </summary>
        Retired = 14,
    }

    /// <summary>The microphone mark of a player on a roster.</summary>
    /// <remarks>Zero is not a mark, so an unset value never reads as one.</remarks>
    public enum MicrophoneMark : byte
    {
        /// <summary>
        /// No mark: chat is off, the chat does not know the player,
        /// the player has no microphone, or the chat service cannot say what the voice does.
        /// </summary>
        None = 1,

        /// <summary>The player's voice can reach the other players, and the player is not talking.</summary>
        Available = 2,

        /// <summary>
        /// The voice is muted: the local player's own microphone, or another player whom the local player muted,
        /// whom the XBOX rules or the chat's permissions silence, or who muted their own microphone.
        /// </summary>
        Muted = 3,

        /// <summary>The player is talking: the voice goes.</summary>
        Talking = 4,
    }

    public enum MissingVoiceMarkReason : byte
    {
        None,
        ChatNotAllowed,
        NoPeerMapping,
        PlayerUnknown,
        NoRemoteInput,
        VoiceUnknown,
    }

    /// <summary>The end of a send of typed text, or the refusal to start one.</summary>
    /// <remarks>
    /// It never holds the text. The chat entry words it from the string table, and
    /// <see cref="ToString"/> gives the log line.
    /// </remarks>
    public readonly struct ChatSendEnd
    {
        private readonly ChatSendResult _answer;

        private ChatSendEnd(ChatSendStatus status, PrivilegeCheck restriction, ChatSendResult answer)
        {
            Status = status;
            Restriction = restriction;
            _answer = answer;
        }

        /// <summary>How the send ended, or why the chat refused it.</summary>
        public ChatSendStatus Status { get; }

        /// <summary>
        /// For <see cref="ChatSendStatus.ChatStopped"/>: the check of the communications privilege that turned chat
        /// off, a denial or a check that failed, whose words say why. Unset for every other status.
        /// </summary>
        public PrivilegeCheck Restriction { get; }

        /// <summary>True when the chat service took the text.</summary>
        public bool WasSent => Status == ChatSendStatus.Sent;

        internal static ChatSendEnd Of(ChatSendStatus status) => new ChatSendEnd(status, default, default);

        internal static ChatSendEnd Stopped(PrivilegeCheck restriction)
            => new ChatSendEnd(ChatSendStatus.ChatStopped, restriction, default);

        internal static ChatSendEnd Answered(ChatSendStatus status, ChatSendResult answer)
            => new ChatSendEnd(status, default, answer);

        /// <summary>
        /// The end as one log line: the status, the denial that stopped chat, and the chat's own answer
        /// with its raw detail. It holds no text of a player.
        /// </summary>
        public override string ToString()
        {
            var line = Status.ToString();
            if (Status == ChatSendStatus.ChatStopped)
            {
                line += " (" + Restriction + ")";
            }

            return _answer.Outcome == default ? line : line + " [answer " + _answer + "]";
        }
    }

    /// <summary>
    /// The chat of the signed-in player in an online session: whether the player may chat, the
    /// microphone, the mute of other players, typed text in a match, and the chat log of the match.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The session.</b> Each online flow calls <see cref="BeginSession"/> with the answer of the
    /// communications privilege from its online entry, before the player joins a network, so that
    /// denied chat is absent from the network. The flow calls <see cref="EndSession"/> when
    /// its session ends. A suspend, a sign-out, a quit or a change of account calls
    /// <see cref="Retire"/>. Neither starts work of a service.
    /// </para>
    /// <para>
    /// <b>A change of the account.</b> When the account's privileges change, or the account signs in
    /// again, the start-up calls <see cref="CheckAccountAgain"/>. The chat checks the communications
    /// privilege again at once, without the platform's window, and it stops or allows chat. It has the
    /// XBOX rules checked again for each other player. The texts of other players leave the
    /// log, because the rules that let them in are checked again.
    /// </para>
    /// <para>
    /// <b>The match.</b> The lobby is voice only. Typed text runs only between <see cref="BeginMatch"/>
    /// and <see cref="EndMatch"/>, and both clear the log, so each match starts empty.
    /// </para>
    /// <para>
    /// <b>Who shows in the log.</b> The log shows a text only while chat is allowed, and only from a
    /// player of the match's roster (<see cref="SetRoster"/>) whom the XBOX rules allow text with. A
    /// row of a player who left, or whose text the rules no longer allow, goes away.
    /// </para>
    /// <para>
    /// <b>Typed text.</b> <see cref="TrySend"/> refuses at once, or it starts one send. Each send that
    /// started ends exactly once through <see cref="SendEnded"/>: with the chat's answer, at its
    /// deadline from <see cref="Tick"/>, or at the end of the match or the session. The text check of
    /// XBOX services checks each text before it goes, and it fails closed. The log shows the
    /// local player's own row only after the chat service took the text. The chat entry of a match asks
    /// <see cref="TryOpenEntry"/> before it opens, and each refusal raises <see cref="EntryRefused"/>.
    /// </para>
    /// <para>
    /// <b>The microphone and the mutes.</b> The microphone starts muted. The player can toggle it only
    /// while chat is allowed and the chat is in a network. The player can mute another player whom the
    /// XBOX rules allow voice with. A mute never lifts what the rules stop. The microphone marks of a
    /// roster (<see cref="LocalMark"/>, <see cref="MarkOf"/>) show a voice that talks and a muted voice, as MonoGame
    /// NetRumble reads the chat service's voice states, and show nothing while chat is off. A mute and the rules decide
    /// before the voice state, so a player whom the local player muted or the rules silence never shows as talking. The
    /// voice states change often, so the screens read the marks in each frame that shows them.
    /// </para>
    /// <para>
    /// <b>Names.</b> A row names its sender only by the player's key. The screens show the name.
    /// </para>
    /// <para>
    /// <b>Captions.</b> The captions of a match (<see cref="Captions"/>) show the phrases of the other players'
    /// voices that the chat service transcribed, as MonoGame NetRumble does: six rows at most, each for six seconds.
    /// A phrase shows only in a match, while chat is allowed, from a player of the match's roster whom the local
    /// player may hear: the XBOX rules allow voice with the player, and the local player did not mute the player.
    /// The player's setting (<see cref="ICaptionSource.Mode"/>) turns them off, and then the rows go at once.
    /// When the setting asks for captions and the chat service cannot give them, or fails a phrase of such a player,
    /// one notice row says so, once in each match. Typed text never shows in the captions.
    /// </para>
    /// <para>
    /// <b>Life.</b> The start-up makes one for each signed-in player, and it calls <see cref="Tick"/>
    /// at each fixed step. The chat listens to its adapter's events for as long as it lives, so make it
    /// once, with the adapter that it uses.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    public sealed class MatchChat
    {
        /// <summary>The most characters of a typed text.</summary>
        public const int MaxTextLength = 100;

        private static readonly TimeSpan SendTimeLimit = TimeSpan.FromSeconds(OnlineTimeBudgets.ChatSendSeconds);

        private const int MaxMissingMarkLines = 8;
        private const long MissingMarkStableMilliseconds = 1000;

        private readonly MissingMarkObservation[] _missingMarks = new MissingMarkObservation[MaxMissingMarkLines];
        private int _missingMarkCount;
        private int _missingMarkLines;
        private readonly IMatchChat _chat;
        private readonly ICaptionSource _captions;
        private readonly IPlayerPrivileges _privileges;
        private readonly IMonotonicClock _clock;
        private readonly HashSet<PlayerKey> _roster = new HashSet<PlayerKey>();
        private readonly Func<ChatRow, bool> _canRead;
        private readonly Func<ChatRow, bool> _isLocal = row => row.IsLocal;
        private readonly Func<CaptionRow, bool> _canKeepCaption;
        private readonly Func<CaptionRow, bool> _isNotice = row => row.IsNotice;
        private bool _sessionOpen;
        private PrivilegeCheck _communications;
        private bool _inMatch;
        private bool _captionNoticeShown;
        private RequestId _send;
        private Deadline _sendEnds;
        private string? _sendText;

        /// <param name="chat">The chat adapter of the signed-in player.</param>
        /// <param name="captions">The captions of the chat service, or a stand-in that has none.</param>
        /// <param name="privileges">The privileges of the signed-in player.</param>
        /// <param name="clock">The clock of a send's deadline and of the time of each caption.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public MatchChat(IMatchChat chat, ICaptionSource captions, IPlayerPrivileges privileges, IMonotonicClock clock)
        {
            _chat = chat ?? throw new ArgumentNullException(nameof(chat));
            _captions = captions ?? throw new ArgumentNullException(nameof(captions));
            _privileges = privileges ?? throw new ArgumentNullException(nameof(privileges));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _canRead = CanRead;
            _canKeepCaption = CanKeepCaption;
            Log = new ChatLog();
            Captions = new CaptionLog();
            _chat.SendCompleted += OnSendCompleted;
            _chat.TextReceived += OnTextReceived;
            _chat.PlayersChanged += OnPlayersChanged;
            _captions.LineReceived += OnCaptionReceived;
            _captions.LineFailed += OnCaptionFailed;
        }

        /// <summary>
        /// Something that the screens show changed: the log, the captions, the microphone, whether chat is allowed,
        /// or what the chat knows about the other players. Read them again.
        /// </summary>
        public event Action? Changed;

        public event Action<int, MissingVoiceMarkReason>? MissingVoiceMark;

        /// <summary>A send that <see cref="TrySend"/> started ended. Raised exactly once for each such send.</summary>
        public event Action<ChatSendEnd>? SendEnded;

        /// <summary>
        /// <see cref="TrySend"/> refused a text and started nothing. Raised once for each refusal, inside the call,
        /// so the start-up can write its outcome line. The caller words the refusal from the result of the call.
        /// </summary>
        public event Action<ChatSendEnd>? SendRefused;

        /// <summary>
        /// <see cref="TryOpenEntry"/> refused to open the chat entry of a match.
        /// Raised once for each refusal, inside the call, so the start-up can write its outcome line.
        /// The caller words the refusal from the result of the call.
        /// </summary>
        public event Action<ChatSendEnd>? EntryRefused;

        /// <summary>
        /// A row came into the chat log of the match, which the match screen shows: true for the local player's own
        /// text, once the chat service took it, and false for a text of another player. Raised once for each row,
        /// after the log changed, so the start-up can write its outcome line. It never gives the text or the sender.
        /// </summary>
        public event Action<bool>? RowShown;

        /// <summary>
        /// A row came into the captions of the match, which the match screen shows: true for the notice that
        /// captions are not available, and false for a phrase of another player. Raised once for each row, after the
        /// captions changed, so the start-up can write its outcome line. It never gives the phrase or the speaker.
        /// </summary>
        public event Action<bool>? CaptionShown;

        /// <summary>The chat log of the match.</summary>
        public ChatLog Log { get; }

        /// <summary>
        /// The captions of the match: the phrases of the other players' voices, each for a few seconds.
        /// </summary>
        public CaptionLog Captions { get; }

        /// <summary>True while a session is open and its communications privilege lets the player chat.</summary>
        public bool IsChatAllowed => _sessionOpen && _communications.AllowsUse;

        /// <summary>True while a send runs. The chat entry waits, and it keeps the player's text.</summary>
        public bool IsSending => !_send.IsNone;

        /// <summary>True when the local microphone is muted. It starts muted.</summary>
        public bool IsMicrophoneMuted => _chat.IsMicrophoneMuted;

        /// <summary>
        /// True while the voice key acts: chat is allowed, and the chat is in a network. Allocates nothing.
        /// </summary>
        public bool CanToggleMicrophone => IsChatAllowed && _chat.IsConnected;

        /// <summary>
        /// The local player's microphone mark: none while the voice key does not act
        /// (<see cref="CanToggleMicrophone"/>); muted while the microphone is muted; else the mark of the chat
        /// service's state of the local voice: talking, available, muted, or none for no microphone. Allocates nothing.
        /// </summary>
        public MicrophoneMark LocalMark
        {
            get
            {
                if (!CanToggleMicrophone)
                {
                    return MicrophoneMark.None;
                }

                return _chat.IsMicrophoneMuted ? MicrophoneMark.Muted : MarkOfVoice(_chat.LocalVoice);
            }
        }

        /// <summary>
        /// Why the chat entry of a match cannot open now, or <c>default</c> when it can:
        /// typed text is only for an online match, the communications privilege stopped
        /// chat (with its denial), or the chat is in no network. Allocates nothing.
        /// </summary>
        public ChatSendEnd EntryRefusal
        {
            get
            {
                if (!_sessionOpen || !_inMatch)
                {
                    return ChatSendEnd.Of(ChatSendStatus.NotInMatch);
                }

                if (!_communications.AllowsUse)
                {
                    return ChatSendEnd.Stopped(_communications);
                }

                return _chat.IsConnected ? default : ChatSendEnd.Of(ChatSendStatus.ChatUnavailable);
            }
        }

        /// <summary>
        /// The player asked for the chat entry of a match. Returns true when the entry can open now.
        /// Returns false, with the refusal of <see cref="EntryRefusal"/>, when it cannot,
        /// and raises <see cref="EntryRefused"/>. Starts no work of a service.
        /// </summary>
        /// <param name="refusal">Why the entry cannot open, when the method returns false.</param>
        public bool TryOpenEntry(out ChatSendEnd refusal)
        {
            refusal = EntryRefusal;
            if (refusal.Status == default)
            {
                return true;
            }

            EntryRefused?.Invoke(refusal);
            return false;
        }

        /// <summary>
        /// An online flow passed its entry: opens the chat of its session, and allows or stops chat with
        /// the answer of the communications privilege. Call it before the player joins a network. A
        /// session that is still open ends first, as with <see cref="EndSession"/>.
        /// </summary>
        /// <param name="communications">The check of the communications privilege from the flow's online entry.</param>
        /// <exception cref="ArgumentException">The check is not a check of the communications privilege.</exception>
        public void BeginSession(PrivilegeCheck communications)
        {
            if (communications.Privilege != PlayerPrivilege.Communications)
            {
                throw new ArgumentException(
                    "A session takes a check of the communications privilege.",
                    nameof(communications));
            }

            Close(ChatSendStatus.MatchEnded);
            Array.Clear(_missingMarks, 0, _missingMarks.Length);
            _missingMarkCount = 0;
            _missingMarkLines = 0;
            _sessionOpen = true;
            _communications = communications;
            if (communications.AllowsUse)
            {
                _chat.AllowChat();
            }
            else
            {
                _chat.DisallowChat();
            }

            Changed?.Invoke();
        }

        /// <summary>
        /// The flow's session ended: ends a send that runs, clears the log and forgets the roster.
        /// Starts no work of a service, and leaves the chat adapter as it is: the next session allows or
        /// stops chat again.
        /// </summary>
        public void EndSession() => Close(ChatSendStatus.MatchEnded);

        /// <summary>
        /// A suspend, a sign-out, a quit or a change of account: ends a send that runs with no message,
        /// clears the log and forgets the roster. Starts no work of a service, so a suspend handler can
        /// call it, and leaves the chat adapter as it is.
        /// </summary>
        public void Retire() => Close(ChatSendStatus.Retired);

        /// <summary>
        /// The account's privileges changed, or the account signed in again: checks the communications
        /// privilege again at once, stops or allows chat, and has the XBOX rules checked again for each
        /// other player. The texts of other players leave the log. Does nothing while no session is open.
        /// </summary>
        public void CheckAccountAgain()
        {
            if (!_sessionOpen)
            {
                return;
            }

            _chat.CheckPlayersAgain();
            var wasAllowed = _communications.AllowsUse;
            _communications = _privileges.Check(PlayerPrivilege.Communications);
            if (_communications.AllowsUse && !wasAllowed)
            {
                _chat.AllowChat();
            }
            else if (!_communications.AllowsUse && wasAllowed)
            {
                _chat.DisallowChat();
            }

            Log.KeepOnly(_isLocal);
            Log.KeepOnly(_canRead);

            // The checks of the voice of each other player run again too,
            // so the phrases of other players leave the captions.
            Captions.KeepOnly(_isNotice);
            Changed?.Invoke();
        }

        /// <summary>A match of the session starts: typed text runs from now on, and the log starts empty.</summary>
        public void BeginMatch() => ResetMatch(inMatch: true);

        /// <summary>The match ends: typed text stops, a send that runs ends, and the log clears.</summary>
        public void EndMatch() => ResetMatch(inMatch: false);

        /// <summary>
        /// The match's roster changed: the players whose texts the log and whose phrases the captions may show.
        /// The chat copies the keys, and the rows of a player who left go away.
        /// </summary>
        /// <exception cref="ArgumentNullException">The roster is null.</exception>
        public void SetRoster(IEnumerable<PlayerKey> players)
        {
            if (players is null)
            {
                throw new ArgumentNullException(nameof(players));
            }

            _roster.Clear();
            foreach (var player in players)
            {
                if (!player.IsNone)
                {
                    _roster.Add(player);
                }
            }

            var rows = Log.Count;
            var captions = Captions.Count;
            Log.KeepOnly(_canRead);
            Captions.KeepOnly(_canKeepCaption);
            if (Log.Count != rows || Captions.Count != captions)
            {
                Changed?.Invoke();
            }
        }

        /// <summary>
        /// Mutes or unmutes the local microphone. Does nothing while the voice key does not act
        /// (<see cref="CanToggleMicrophone"/>).
        /// </summary>
        public void ToggleMicrophone()
        {
            if (!CanToggleMicrophone)
            {
                return;
            }

            if (_chat.IsMicrophoneMuted)
            {
                _chat.UnmuteMicrophone();
            }
            else
            {
                _chat.MuteMicrophone();
            }

            Changed?.Invoke();
        }

        /// <summary>
        /// True when the player can mute or unmute <paramref name="player"/>: chat is allowed, the chat
        /// knows the player, and the XBOX rules allow voice with the player. A player whom the rules
        /// silence has no mute to toggle. Allocates nothing.
        /// </summary>
        public bool CanMute(PlayerKey player)
            => IsChatAllowed && _chat.TryGetPlayer(player, out var facts) && facts.VoiceAllowed;

        /// <summary>
        /// True when the local player muted the voice of <paramref name="player"/>. Allocates nothing.
        /// </summary>
        public bool IsMuted(PlayerKey player) => _chat.TryGetPlayer(player, out var facts) && facts.MutedByPlayer;

        /// <summary>
        /// The microphone mark of another player: none while chat is not allowed or the chat does not know the player;
        /// muted when the local player muted the player or the XBOX rules stop voice with the player;
        /// else the mark of the chat service's state of the player's voice:
        /// talking, available, muted, or none for no microphone. Allocates nothing.
        /// </summary>
        public MicrophoneMark MarkOf(PlayerKey player) => MarkOf(player, out _);

        public MicrophoneMark MarkOf(PlayerKey player, out MissingVoiceMarkReason reason)
        {
            if (!IsChatAllowed)
            {
                reason = MissingVoiceMarkReason.ChatNotAllowed;
                return MicrophoneMark.None;
            }

            if (!_chat.TryGetPlayer(player, out var facts))
            {
                reason = MissingVoiceMarkReason.PlayerUnknown;
                return MicrophoneMark.None;
            }

            var mark = facts.MutedByPlayer || !facts.VoiceAllowed ? MicrophoneMark.Muted : MarkOfVoice(facts.Voice);
            reason = mark != MicrophoneMark.None ? MissingVoiceMarkReason.None
                : facts.Voice == VoiceState.NoMicrophone ? MissingVoiceMarkReason.NoRemoteInput
                : MissingVoiceMarkReason.VoiceUnknown;
            return mark;
        }

        public void ObserveLobbyMark(int peerId, int row, MissingVoiceMarkReason reason)
        {
            if (!_sessionOpen || _missingMarkLines >= MaxMissingMarkLines)
            {
                return;
            }

            var index = 0;
            while (index < _missingMarkCount && _missingMarks[index].PeerId != peerId)
            {
                index++;
            }

            if (index == _missingMarkCount)
            {
                if (reason == MissingVoiceMarkReason.None || _missingMarkCount == _missingMarks.Length)
                {
                    return;
                }

                _missingMarks[index].PeerId = peerId;
                _missingMarkCount++;
            }

            ref var observation = ref _missingMarks[index];
            if (observation.Reason != reason)
            {
                observation.Reason = reason;
                observation.StartMilliseconds = reason == MissingVoiceMarkReason.None ? 0 : _clock.NowMilliseconds;
                observation.Logged = false;
                return;
            }

            if (reason == MissingVoiceMarkReason.None || observation.Logged
                || _clock.NowMilliseconds - observation.StartMilliseconds < MissingMarkStableMilliseconds)
            {
                return;
            }

            observation.Logged = true;
            _missingMarkLines++;
            MissingVoiceMark?.Invoke(row, reason);
        }

        private struct MissingMarkObservation
        {
            public int PeerId;
            public MissingVoiceMarkReason Reason;
            public long StartMilliseconds;
            public bool Logged;
        }

        // MonoGame NetRumble's reading of the chat service's voice states: a voice that talks, a voice that can go,
        // a voice that cannot, and no mark when the player has no microphone or the service cannot say.
        private static MicrophoneMark MarkOfVoice(VoiceState voice) => voice switch
        {
            VoiceState.Talking => MicrophoneMark.Talking,
            VoiceState.Silent => MicrophoneMark.Available,
            VoiceState.NotAllowed or VoiceState.Muted or VoiceState.MicrophoneMuted => MicrophoneMark.Muted,
            _ => MicrophoneMark.None,
        };

        /// <summary>
        /// Mutes or unmutes the voice of <paramref name="player"/> for the local player. Typed text with
        /// the player does not change. Does nothing when <see cref="CanMute"/> is false.
        /// </summary>
        public void ToggleMute(PlayerKey player)
        {
            if (!CanMute(player))
            {
                return;
            }

            if (IsMuted(player))
            {
                _chat.UnmutePlayer(player);
            }
            else
            {
                _chat.MutePlayer(player);
            }

            Changed?.Invoke();
        }

        /// <summary>
        /// Starts a send of typed text. Returns true when the send started: its end comes through
        /// <see cref="SendEnded"/>. Returns false, with the refusal, when nothing started.
        /// </summary>
        /// <param name="text">
        /// The player's text, with at most <see cref="MaxTextLength"/> characters and at least one that is
        /// not white space. The chat sends it without the white space at its ends. It comes from the
        /// player, so it never goes to a log.
        /// </param>
        /// <param name="refusal">Why nothing started, when the method returns false.</param>
        /// <exception cref="ArgumentNullException">The text is null.</exception>
        public bool TrySend(string text, out ChatSendEnd refusal)
        {
            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            refusal = Refusal(text);
            if (refusal.Status != default)
            {
                SendRefused?.Invoke(refusal);
                return false;
            }

            _sendText = text.Trim();
            _sendEnds = Deadline.After(_clock, SendTimeLimit);
            _send = _chat.SendText(_sendText, _sendEnds);
            return true;
        }

        /// <summary>
        /// Checks the deadline of a send, and takes the captions that have shown long enough off, or every
        /// caption while the player's setting turns them off. Call it once at each fixed step. Allocates nothing.
        /// </summary>
        public void Tick()
        {
            if (!_send.IsNone && _sendEnds.HasPassed(_clock))
            {
                EndSend(ChatSendEnd.Of(ChatSendStatus.TimedOut));
            }

            var captions = Captions.Count;
            if (_captions.Mode == CaptionMode.Off)
            {
                Captions.Clear();
            }
            else
            {
                Captions.DropExpired(_clock.NowMilliseconds);
            }

            if (Captions.Count != captions)
            {
                Changed?.Invoke();
            }
        }

        // The checks of a send, in Godot's order: the text, then whether chat runs here, then the one send at a time.
        private ChatSendEnd Refusal(string text)
        {
            if (text.Length > MaxTextLength || IsBlank(text))
            {
                return ChatSendEnd.Of(ChatSendStatus.TextLength);
            }

            var entry = EntryRefusal;
            if (entry.Status != default)
            {
                return entry;
            }

            return _send.IsNone ? default : ChatSendEnd.Of(ChatSendStatus.Busy);
        }

        private static bool IsBlank(string text)
        {
            foreach (var character in text)
            {
                if (!char.IsWhiteSpace(character))
                {
                    return false;
                }
            }

            return true;
        }

        private bool CanRead(ChatRow row)
        {
            if (!_inMatch || !IsChatAllowed)
            {
                return false;
            }

            return row.IsLocal
                || (_roster.Contains(row.Sender) && _chat.TryGetPlayer(row.Sender, out var facts) && facts.TextAllowed);
        }

        // A phrase shows only in a match, while chat is allowed, from a player of the match's
        // roster whom the local player may hear: the XBOX rules allow voice with the player,
        // and the local player did not mute the player. The chat service gives only such phrases,
        // and the rule holds here again, because the roster and a mute can change between two updates.
        private bool MayHear(PlayerKey speaker)
        {
            if (!_inMatch || !IsChatAllowed)
            {
                return false;
            }

            return _roster.Contains(speaker)
                && _chat.TryGetPlayer(speaker, out var facts)
                && facts.VoiceAllowed
                && !facts.MutedByPlayer;
        }

        // The notice stays for its time while the match runs,
        // and a phrase stays while the local player may still hear its speaker.
        private bool CanKeepCaption(CaptionRow row)
            => row.IsNotice ? _inMatch && IsChatAllowed : MayHear(row.Speaker);

        private void ResetMatch(bool inMatch)
        {
            var endsSend = !_send.IsNone;
            ForgetSend();
            _inMatch = inMatch;
            Log.Clear();
            ClearCaptions();

            // A setting that asks for captions which the chat service
            // cannot give gets its notice at the start of each match.
            var noCaptions = inMatch && IsChatAllowed && _captions.Mode != CaptionMode.Off && !_captions.IsAvailable;
            if (noCaptions)
            {
                AddCaptionNotice();
            }

            Changed?.Invoke();
            if (noCaptions)
            {
                CaptionShown?.Invoke(true);
            }

            if (endsSend)
            {
                SendEnded?.Invoke(ChatSendEnd.Of(ChatSendStatus.MatchEnded));
            }
        }

        // The state is final before any event, so a handler may start the next session or send at once.
        private void Close(ChatSendStatus endOfSend)
        {
            var shown = _sessionOpen || _inMatch || Log.Count > 0 || Captions.Count > 0;
            var endsSend = !_send.IsNone;
            ForgetSend();
            _sessionOpen = false;
            _communications = default;
            _inMatch = false;
            _roster.Clear();
            Log.Clear();
            ClearCaptions();
            if (shown)
            {
                Changed?.Invoke();
            }

            if (endsSend)
            {
                SendEnded?.Invoke(ChatSendEnd.Of(endOfSend));
            }
        }

        private void ClearCaptions()
        {
            Captions.Clear();
            _captionNoticeShown = false;
        }

        // The notice that captions are not available comes at most once in a match.
        private void AddCaptionNotice()
        {
            Captions.Add(CaptionRow.Notice(_clock.NowMilliseconds));
            _captionNoticeShown = true;
        }

        private void ForgetSend()
        {
            _send = RequestId.None;
            _sendText = null;
        }

        // The local player's own row comes only after the chat
        // service took the text, and only while the log may show it.
        private void EndSend(ChatSendEnd end)
        {
            var text = _sendText;
            ForgetSend();
            if (end.WasSent && text is not null)
            {
                var row = new ChatRow(PlayerKey.None, text);
                if (CanRead(row))
                {
                    Log.Add(row);
                    Changed?.Invoke();
                    RowShown?.Invoke(true);
                }
            }

            SendEnded?.Invoke(end);
        }

        private void OnSendCompleted(RequestId request, ChatSendResult result)
        {
            if (_send.IsNone || request != _send)
            {
                return;
            }

            // An answer after the deadline is late: the deadline decides first, as at a tick.
            var status = _sendEnds.HasPassed(_clock) ? ChatSendStatus.TimedOut : StatusOf(result.Outcome);
            EndSend(ChatSendEnd.Answered(status, result));
        }

        private void OnTextReceived(ChatText text)
        {
            var row = new ChatRow(text.Sender, text.Text);
            if (row.Text.Length > MaxTextLength || IsBlank(row.Text) || !CanRead(row))
            {
                return;
            }

            Log.Add(row);
            Changed?.Invoke();
            RowShown?.Invoke(false);
        }

        private void OnPlayersChanged()
        {
            Log.KeepOnly(_canRead);
            Captions.KeepOnly(_canKeepCaption);
            Changed?.Invoke();
        }

        // A phrase of a player whom the local player may hear,
        // without the white space at its ends, as MonoGame NetRumble shows it.
        private void OnCaptionReceived(CaptionLine line)
        {
            var text = line.Text.Trim();
            if (text.Length == 0 || _captions.Mode == CaptionMode.Off || !MayHear(line.Speaker))
            {
                return;
            }

            Captions.Add(CaptionRow.Phrase(line.Speaker, text, _clock.NowMilliseconds));
            Changed?.Invoke();
            CaptionShown?.Invoke(false);
        }

        // Party asks a game to tell the player when a phrase could not be transcribed,
        // so the captions show the notice, once in a match.
        private void OnCaptionFailed(PlayerKey speaker)
        {
            if (_captionNoticeShown || _captions.Mode == CaptionMode.Off || !MayHear(speaker))
            {
                return;
            }

            AddCaptionNotice();
            Changed?.Invoke();
            CaptionShown?.Invoke(true);
        }

        private static ChatSendStatus StatusOf(ChatSendOutcome outcome)
        {
            // An answer outside the seam's outcomes is a failure, never a send.
            if (!Enum.IsDefined(typeof(ChatSendOutcome), outcome))
            {
                return ChatSendStatus.Failed;
            }

#pragma warning disable CS8524 // The check above leaves only named outcomes. A missing outcome still shows as CS8509.
            return outcome switch
            {
                ChatSendOutcome.Sent => ChatSendStatus.Sent,
                ChatSendOutcome.NoRecipient => ChatSendStatus.NoRecipient,
                ChatSendOutcome.Refused => ChatSendStatus.Refused,
                ChatSendOutcome.NotChecked => ChatSendStatus.NotChecked,
                ChatSendOutcome.ChatUnavailable => ChatSendStatus.ChatUnavailable,
                ChatSendOutcome.ChatChanged => ChatSendStatus.ChatChanged,
                ChatSendOutcome.TimedOut => ChatSendStatus.TimedOut,
                ChatSendOutcome.Failed => ChatSendStatus.Failed,
            };
#pragma warning restore CS8524
        }

        /// <summary>
        /// The players of the match whom a send of typed text reaches now: chat is allowed and in a network,
        /// and the XBOX rules allow text with the player. A send that reaches none ends with
        /// <see cref="ChatSendStatus.NoRecipient"/> before the text check runs. Allocates nothing.
        /// </summary>
        public int TextRecipients
        {
            get
            {
                if (!IsChatAllowed || !_chat.IsConnected)
                {
                    return 0;
                }

                var recipients = 0;
                foreach (var player in _roster)
                {
                    if (_chat.TryGetPlayer(player, out var facts) && facts.TextAllowed)
                    {
                        recipients++;
                    }
                }

                return recipients;
            }
        }
    }
}
