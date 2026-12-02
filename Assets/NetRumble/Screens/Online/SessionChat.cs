// The chat of the online session for the lobby and match screens: mic marks, voice key, mute, log, text and captions.
// Ported from Godot NetRumble net_manager.gd and chat_service.gd.
#nullable enable

using System;
using System.Diagnostics.CodeAnalysis;
using NetRumble.Core;
using NetRumble.Core.Online;
using NetRumble.Platform.Networking;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The chat of the online session that runs, as the lobby and the match screens use it: the microphone mark of each
    /// player, the voice key, the mute of another player, the chat log of a match, typed text, and the captions of the
    /// voice chat in a match.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="MatchChat"/> owns the rules, and this class only finds each player's key in the session for them,
    /// from the player's authenticated Party endpoint (<see cref="IOnlineRoster.TryGetPlayerKey"/>).
    /// A player whose key the session does not know yet has no mark, cannot be muted,
    /// and sends no row that the log or the captions show. A key names a player: it never reaches a screen or a log.
    /// </para>
    /// <para>
    /// The lobby is voice only. Typed text, the chat log and the captions run only in a match,
    /// as in Godot and MonoGame. Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    internal sealed class SessionChat
    {
        private readonly MatchChat _chat;
        private readonly IOnlineRoster _roster;

        /// <param name="chat">The chat logic of the signed-in player.</param>
        /// <param name="roster">The online session that runs, which gives each player's key:
        /// Host Match and Join Match, or Quick Match.</param>
        public SessionChat(MatchChat chat, IOnlineRoster roster)
        {
            _chat = chat ?? throw new ArgumentNullException(nameof(chat));
            _roster = roster ?? throw new ArgumentNullException(nameof(roster));
        }

        /// <summary>A send that <see cref="TrySend"/> started ended. Raised exactly once for each such send.</summary>
        public event Action<ChatSendEnd>? SendEnded
        {
            add => _chat.SendEnded += value;
            remove => _chat.SendEnded -= value;
        }

        /// <summary>
        /// True while the session's communications privilege lets the player chat: the lobby offers its voice key then.
        /// </summary>
        public bool IsChatAllowed => _chat.IsChatAllowed;

        /// <summary>True when the local microphone is muted.</summary>
        public bool IsMicrophoneMuted => _chat.IsMicrophoneMuted;

        /// <summary>The chat log of the match: four rows at most, each with its sender's key.</summary>
        public ChatLog Log => _chat.Log;

        /// <summary>
        /// The captions of the voice chat in the match: six rows at most,
        /// each a phrase with its speaker's key, or the notice that captions are not available.
        /// </summary>
        public CaptionLog Captions => _chat.Captions;

        /// <summary>
        /// The player asked for the chat entry of a match: true when it can open now;
        /// false, with why it cannot, when it cannot. The chat tells the start-up of each refusal.
        /// </summary>
        public bool TryOpenEntry(out ChatSendEnd refusal) => _chat.TryOpenEntry(out refusal);

        /// <summary>True while a send runs.</summary>
        public bool IsSending => _chat.IsSending;

        /// <summary>
        /// Mutes or unmutes the local microphone, while chat is allowed and the chat is in a network.
        /// </summary>
        public void ToggleMicrophone() => _chat.ToggleMicrophone();

        /// <summary>The microphone mark of a player of the roster. Allocates nothing.</summary>
        public MicrophoneMark MarkOf(PlayerState player)
        {
            if ((player ?? throw new ArgumentNullException(nameof(player))).IsLocalPlayer)
            {
                return _chat.LocalMark;
            }

            return TryGetKey(player, out var key) ? _chat.MarkOf(key) : MicrophoneMark.None;
        }

        public MicrophoneMark LobbyMarkOf(PlayerState player, int row)
        {
            if (player.IsLocalPlayer || player.IsBot)
            {
                return MarkOf(player);
            }

            MicrophoneMark mark;
            MissingVoiceMarkReason reason;
            if (!_chat.IsChatAllowed)
            {
                mark = MicrophoneMark.None;
                reason = MissingVoiceMarkReason.ChatNotAllowed;
            }
            else if (!TryGetKey(player, out var key))
            {
                mark = MicrophoneMark.None;
                reason = MissingVoiceMarkReason.NoPeerMapping;
            }
            else
            {
                mark = _chat.MarkOf(key, out reason);
            }

            _chat.ObserveLobbyMark(player.PeerId, row, reason);
            return mark;
        }

        /// <summary>
        /// True when the local player can mute or unmute <paramref name="player"/>, another player of the session.
        /// </summary>
        public bool CanMute(PlayerState player) => TryGetKey(player, out var key) && _chat.CanMute(key);

        /// <summary>True when the local player muted <paramref name="player"/>.</summary>
        public bool IsMuted(PlayerState player) => TryGetKey(player, out var key) && _chat.IsMuted(key);

        /// <summary>
        /// Mutes or unmutes the voice of <paramref name="player"/>. Does nothing when <see cref="CanMute"/> is false.
        /// </summary>
        public void ToggleMute(PlayerState player)
        {
            if (TryGetKey(player, out var key))
            {
                _chat.ToggleMute(key);
            }
        }

        /// <summary>
        /// Starts a send of typed text. True when the send started:
        /// its end comes through <see cref="SendEnded"/>. False, with the refusal, when nothing started.
        /// </summary>
        public bool TrySend(string text, out ChatSendEnd refusal) => _chat.TrySend(text, out refusal);

        /// <summary>
        /// Finds the player of <paramref name="players"/> who sent <paramref name="row"/>: the local player for the
        /// local player's own row, else the player whose key the row names. False when no player of the roster sent it.
        /// </summary>
        public bool TryGetSender(ChatRow row, PlayerRoster players, [MaybeNullWhen(false)] out PlayerState sender)
        {
            foreach (var player in players ?? throw new ArgumentNullException(nameof(players)))
            {
                if (row.IsLocal ? player.IsLocalPlayer : TryGetKey(player, out var key) && key == row.Sender)
                {
                    sender = player;
                    return true;
                }
            }

            sender = null;
            return false;
        }

        /// <summary>
        /// Finds the player of <paramref name="players"/> who spoke <paramref name="row"/>:
        /// the other player whose key the row names. False for the notice, and when no player of the roster spoke it.
        /// </summary>
        public bool TryGetSpeaker(CaptionRow row, PlayerRoster players, [MaybeNullWhen(false)] out PlayerState speaker)
        {
            if (players is null)
            {
                throw new ArgumentNullException(nameof(players));
            }

            if (!row.IsNotice)
            {
                foreach (var player in players)
                {
                    if (TryGetKey(player, out var key) && key == row.Speaker)
                    {
                        speaker = player;
                        return true;
                    }
                }
            }

            speaker = null;
            return false;
        }

        // Only another person of the session has a key: the local player has the local rules, and a bot has none.
        private bool TryGetKey(PlayerState player, out PlayerKey key)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            if (player.IsLocalPlayer || player.IsBot)
            {
                key = PlayerKey.None;
                return false;
            }

            return _roster.TryGetPlayerKey(player.PeerId, out key);
        }

        /// <summary>
        /// True while the voice key acts: chat is allowed, and the chat is in the session's network
        /// (<see cref="MatchChat.CanToggleMicrophone"/>).
        /// </summary>
        public bool CanToggleMicrophone => _chat.CanToggleMicrophone;

        /// <summary>
        /// The players of the match whom a send of typed text reaches now (<see cref="MatchChat.TextRecipients"/>).
        /// </summary>
        public int TextRecipients => _chat.TextRecipients;
    }
}
