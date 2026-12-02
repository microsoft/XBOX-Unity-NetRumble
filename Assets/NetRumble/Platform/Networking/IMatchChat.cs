// NetRumble's seam for voice and text chat between the players of an online session, with each player's voice state.
// Ported from Godot NetRumble chat_service.gd, and from MonoGame
// NetRumble GameCorePartyService.cs.
#nullable enable

using System;

namespace NetRumble.Platform.Networking
{
    /// <summary>How a send of typed text ended.</summary>
    /// <remarks>Zero is not an outcome, so an unset value never reads as one.</remarks>
    public enum ChatSendOutcome : byte
    {
        /// <summary>The chat service took the text. That does not prove that another player received it.</summary>
        Sent = 1,

        /// <summary>No player may receive the text now, so nothing was sent.</summary>
        NoRecipient = 2,

        /// <summary>The text check of XBOX services refused the text, so nothing was sent.</summary>
        Refused = 3,

        /// <summary>
        /// The text check gave no answer, failed or took too long. The check fails closed, so nothing
        /// was sent.
        /// </summary>
        NotChecked = 4,

        /// <summary>The local player has no chat in a network now, or the game stopped chat.</summary>
        ChatUnavailable = 5,

        /// <summary>The local player's chat, or what it may do, changed during the send, so nothing was sent.</summary>
        ChatChanged = 6,

        /// <summary>The send did not end before its deadline.</summary>
        TimedOut = 7,

        /// <summary>The send failed for another reason.</summary>
        Failed = 8,
    }

    /// <summary>The answer to one send of typed text: how it ended, and raw detail for the log.</summary>
    public readonly struct ChatSendResult
    {
        private readonly string? _diagnostics;

        /// <param name="outcome">How the send ended.</param>
        /// <param name="diagnostics">Raw detail for the log,
        /// such as the service's own code. Null when there is none.</param>
        public ChatSendResult(ChatSendOutcome outcome, string? diagnostics)
        {
            Outcome = outcome;
            _diagnostics = diagnostics;
        }

        /// <summary>How the send ended.</summary>
        public ChatSendOutcome Outcome { get; }

        /// <summary>Raw detail for the log only. Never branch on it, and never show it to a player.</summary>
        public string Diagnostics => _diagnostics ?? string.Empty;

        /// <summary>
        /// The answer as one log line: the outcome, then the raw detail, which loses its control
        /// characters first. It holds no text of a player.
        /// </summary>
        public override string ToString()
            => _diagnostics is null
                ? Outcome.ToString()
                : $"{Outcome} [{LogText.WithoutControlCharacters(_diagnostics)}]";
    }

    /// <summary>A typed text that another player sent, after the text check accepted it.</summary>
    public readonly struct ChatText
    {
        private readonly string? _text;

        /// <exception cref="ArgumentException">The sender is <see cref="PlayerKey.None"/>.</exception>
        /// <exception cref="ArgumentNullException">The text is null.</exception>
        public ChatText(PlayerKey sender, string text)
        {
            if (sender.IsNone)
            {
                throw new ArgumentException("A received text has a sender.", nameof(sender));
            }

            Sender = sender;
            _text = text ?? throw new ArgumentNullException(nameof(text));
        }

        /// <summary>The player who sent the text, from Party's authenticated endpoint, never from the text.</summary>
        public PlayerKey Sender { get; }

        /// <summary>
        /// The text. It comes from a player, so show it as plain text, never as rich text, and never
        /// write it to a log.
        /// </summary>
        public string Text => _text ?? string.Empty;
    }

#pragma warning disable CS1591
    public enum ChatVoiceDeviceStatus : byte
    {
        Unknown = 0,
        Ready = 1,
        NotSelected = 2,
        NotFound = 3,
        ConsentDenied = 4,
        UnsupportedFormat = 5,
        InUse = 6,
        Failed = 7,
    }

    public readonly struct ChatVoiceDeviceState
    {
        public ChatVoiceDeviceState(ChatVoiceDeviceStatus status, uint partyErrorCode)
        {
            Status = status;
            PartyErrorCode = status == ChatVoiceDeviceStatus.Ready ? 0u : partyErrorCode;
        }

        public ChatVoiceDeviceStatus Status { get; }

        public uint PartyErrorCode { get; }
    }
#pragma warning restore CS1591

    /// <summary>
    /// The state of a player's voice, as the chat service gives it for the microphone
    /// mark of a roster: whether the player talks, and why a voice cannot go.
    /// </summary>
    /// <remarks>
    /// It changes often, for example each time that the player starts or stops talking, so read it again in each frame
    /// that shows it. Zero is <see cref="Unknown"/>, so an unset value says nothing about the voice.
    /// </remarks>
    public enum VoiceState : byte
    {
        /// <summary>
        /// The chat service cannot say now: the chat has no voice of the player in a network, or a read failed.
        /// </summary>
        Unknown = 0,

        /// <summary>The voice can go, and the player is not talking.</summary>
        Silent = 1,

        /// <summary>The player is talking, and the voice goes.</summary>
        Talking = 2,

        /// <summary>
        /// Another player's voice is not allowed to reach the local player: the permissions of
        /// the chat do not let it, for example because the XBOX rules deny voice with the player.
        /// </summary>
        NotAllowed = 3,

        /// <summary>
        /// The local player's chat muted another player's voice:
        /// the local player muted the player, or the XBOX rules did.
        /// </summary>
        Muted = 4,

        /// <summary>The player has no microphone, or the microphone did not start.</summary>
        NoMicrophone = 5,

        /// <summary>The player's own microphone is muted, so it sends nothing.</summary>
        MicrophoneMuted = 6,
    }

    /// <summary>What the chat knows now about one other player.</summary>
    public readonly struct ChatPlayer
    {
        public ChatPlayer(bool voiceAllowed, bool textAllowed, bool mutedByPlayer, VoiceState voice)
        {
            VoiceAllowed = voiceAllowed;
            TextAllowed = textAllowed;
            MutedByPlayer = mutedByPlayer;
            Voice = voice;
        }

        /// <summary>True when the XBOX rules allow voice with the player now.</summary>
        public bool VoiceAllowed { get; }

        /// <summary>True when the XBOX rules allow typed text with the player now.</summary>
        public bool TextAllowed { get; }

        /// <summary>True when the local player muted the player's voice.</summary>
        public bool MutedByPlayer { get; }

        /// <summary>
        /// The state of the player's voice for the local player when the chat gave these facts.
        /// It changes often, so get the facts again in each frame that shows it.
        /// </summary>
        public VoiceState Voice { get; }
    }

    /// <summary>
    /// NetRumble's seam for voice and typed text chat between the players of an online session.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter will implement it over the PlayFab adapter's Party chat.
    /// The chat belongs to the signed-in player, not to one match: it joins each Party network of the
    /// player by itself, and a leave of a network does not end it.
    /// </para>
    /// <para>
    /// <b>Two authors.</b> The platform decides what the account may do: the communications privilege
    /// decides whether the player may chat at all, and the XBOX privacy rules decide, for each
    /// other player, whether voice and text are allowed. The player decides whom to hear: a
    /// mute of another player. The adapter keeps them apart. A mute never lifts what the rules stop, and
    /// a change of the rules never lifts a mute. The game cannot change the rules.
    /// </para>
    /// <para>
    /// <b>Stopped chat is absent.</b> After <see cref="DisallowChat"/>, the player has no voice and no
    /// typed text in any network, not only a muted microphone. Call it before the player joins a
    /// network when the communications privilege is denied.
    /// </para>
    /// <para>
    /// <b>The voice states.</b> The chat service gives the state of each voice for a talking mark: the local player's
    /// (<see cref="LocalVoice"/>) and each other player's (<see cref="ChatPlayer.Voice"/>). They change often,
    /// so no event tells of a change: read them in each frame that shows them. Each read allocates nothing.
    /// </para>
    /// <para>
    /// <b>Requests.</b> <see cref="SendText"/> returns a <see cref="RequestId"/> at once, and the send
    /// starts in the adapter's next update. The adapter answers each send exactly once with
    /// <see cref="SendCompleted"/>, from its own update. A send that is still open at its deadline ends
    /// with <see cref="ChatSendOutcome.TimedOut"/>. A send makes nothing that needs a cleanup, so a caller
    /// that stops waiting only drops the answer.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread. The adapter raises every event
    /// there, from its own update, and never while a call into the adapter runs.
    /// </para>
    /// </remarks>
    public interface IMatchChat
    {
        /// <summary>
        /// Lets the player chat, where the XBOX rules allow it. The chat joins each network of the player again.
        /// </summary>
        void AllowChat();

        /// <summary>Stops all chat of the player: no voice and no typed text in any network.</summary>
        void DisallowChat();

        /// <summary>
        /// The account of the local player changed, for example its privileges or its privacy settings.
        /// The adapter drops the answers of the XBOX rules for this session, and it checks each other
        /// player again. Chat with a player stays off until the new checks answer.
        /// </summary>
        void CheckPlayersAgain();

        /// <summary>True when the local player's chat is in at least one network.</summary>
        bool IsConnected { get; }

        /// <summary>True when the local microphone is muted. The microphone starts muted.</summary>
        bool IsMicrophoneMuted { get; }

#pragma warning disable CS1591
        bool HasLocalVoiceSession { get; }

        ChatVoiceDeviceState LocalVoiceInputDeviceState { get; }

        ChatVoiceDeviceState LocalVoiceOutputDeviceState { get; }
#pragma warning restore CS1591

        /// <summary>
        /// The state of the local player's voice now, as the chat service gives it for the microphone mark:
        /// <see cref="VoiceState.Unknown"/> while the player's chat is in no network. Allocates nothing.
        /// </summary>
        VoiceState LocalVoice { get; }

#pragma warning disable CS1591
        void SetVoiceRenderVolume(float volume);
#pragma warning restore CS1591

        /// <summary>Mutes the local microphone.</summary>
        void MuteMicrophone();

        /// <summary>
        /// Unmutes the local microphone. Voice reaches only the players whom the XBOX rules allow voice with.
        /// </summary>
        void UnmuteMicrophone();

        /// <summary>
        /// Checks the typed text with the text check of XBOX services, then sends it to the players whom
        /// the XBOX rules allow text with at that moment. One send runs at a time. The answer comes through
        /// <see cref="SendCompleted"/>.
        /// </summary>
        /// <param name="text">The text, already trimmed.
        /// It comes from the player, so the adapter never writes it to a log.</param>
        /// <param name="deadline">When the request stops waiting.</param>
        RequestId SendText(string text, Deadline deadline);

        /// <summary>
        /// Gets what the chat knows now about another player of the local player's networks,
        /// with the state of the player's voice now. False for a player whom the chat does not know. Allocates nothing.
        /// </summary>
        bool TryGetPlayer(PlayerKey player, out ChatPlayer facts);

        /// <summary>
        /// Mutes the voice of another player for the local player. Typed text with the player does not
        /// change. The mute ends when the player leaves.
        /// </summary>
        void MutePlayer(PlayerKey player);

        /// <summary>Ends the local player's mute of another player. It never lifts what the XBOX rules stop.</summary>
        void UnmutePlayer(PlayerKey player);

        /// <summary>A send ended. Raised once for each send.</summary>
        event Action<RequestId, ChatSendResult>? SendCompleted;

        /// <summary>Another player's typed text arrived, after the text check accepted it.</summary>
        event Action<ChatText>? TextReceived;

        /// <summary>
        /// What the chat knows about the other players changed: a player came or left, or the XBOX rules
        /// or a mute changed. Read <see cref="TryGetPlayer"/> again. A change of a voice state raises nothing.
        /// </summary>
        event Action? PlayersChanged;
    }
}
