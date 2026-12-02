// NetRumble's chat over the PlayFab adapter's Party chat: voice and typed text with other players, and each one's voice
// state. Ported from Godot NetRumble chat_service.gd, and from MonoGame
// NetRumble GameCorePartyService.cs.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.Chat;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform;
using NetRumble.Platform.Networking;
using ChatPlayer = NetRumble.Platform.Networking.ChatPlayer;
using ChatText = NetRumble.Platform.Networking.ChatText;
using IMonotonicClock = NetRumble.Platform.IMonotonicClock;
using KitChatPlayer = NetRumble.Adapters.PlayFab.Chat.ChatPlayer;
using KitChatText = NetRumble.Adapters.PlayFab.Chat.ChatText;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// NetRumble's chat (<see cref="IMatchChat"/>) over the PlayFab adapter's Party chat (<see cref="PlayerChat"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The XBOX rules.</b> The PlayFab adapter's chat applies the communications privilege and the
    /// XBOX privacy rules for each other player, and it keeps the player's mutes apart from them.
    /// The adapter only passes the game's commands on, and reads what the PlayFab adapter knows about each player.
    /// </para>
    /// <para>
    /// <b>Sends.</b> <see cref="SendText"/> starts the send in the next update. The PlayFab adapter checks the text
    /// with the game's text check (<see cref="XboxChatTextCheck"/>) first, and then sends it to the players whom
    /// the rules allow text with. The answer comes from the update: <see cref="ChatSendOutcome.NoRecipient"/>
    /// for the PlayFab adapter's <see cref="KitErrorCode.NoTextRecipient"/>, <see cref="ChatSendOutcome.Refused"/> for
    /// <see cref="KitErrorCode.TextRefused"/>, <see cref="ChatSendOutcome.NotChecked"/> for a check that gave no answer
    /// or ran out of time, <see cref="ChatSendOutcome.ChatUnavailable"/> for <see cref="KitErrorCode.InvalidState"/>,
    /// <see cref="ChatSendOutcome.ChatChanged"/> for <see cref="KitErrorCode.Canceled"/>,
    /// and <see cref="ChatSendOutcome.Failed"/> for every other failure. At its deadline,
    /// a send ends with <see cref="ChatSendOutcome.TimedOut"/>, and the PlayFab adapter cancels it, so the text is not
    /// sent.
    /// </para>
    /// <para>
    /// <b>Received texts.</b> The PlayFab adapter gives a text only after the text check accepted it,
    /// with the sender that Party authenticated. The adapter copies it during the PlayFab adapter's pump,
    /// with no garbage, and makes its string and raises it from its update.
    /// </para>
    /// <para>
    /// <b>Players.</b> The PlayFab adapter reports no change of its players, so the update compares what the PlayFab
    /// adapter knows about each player with the last frame, and raises <see cref="PlayersChanged"/> once for each
    /// change.
    /// </para>
    /// <para>
    /// <b>Voice states.</b> The PlayFab adapter reads Party's chat indicator of each voice at each read:
    /// the local player's (<see cref="PlayerChat.LocalIndicator"/>) and each other
    /// player's (<see cref="NetRumble.Adapters.PlayFab.Chat.ChatPlayer.Indicator"/>).
    /// The adapter gives them with NetRumble's names, as MonoGame NetRumble reads them, at each read too, and compares
    /// none of them with the last frame, because they change each time that a player starts or stops talking.
    /// </para>
    /// <para>
    /// <b>Names.</b> A received text and a player carry the player's key only. The names of other players come with the
    /// names adapter, which waits for the owner's decision about the label before a gamertag arrives.
    /// </para>
    /// <para>
    /// <b>Life.</b> The start-up makes one with the PlayFab adapter's chat, and calls <see cref="Update"/> once a
    /// frame, after the PlayFab adapter's pump. Use it on the main thread only. It writes no log line, and never a text
    /// of a player.
    /// </para>
    /// </remarks>
    public sealed class PlayFabMatchChat : IMatchChat
    {
        private const string DeadlineDetail = "The send did not end before its deadline.";

        private readonly PlayerChat _kit;
        private readonly IMonotonicClock _clock;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private readonly List<Send> _sends = new List<Send>();

        // The PlayFab adapter's chat keeps as many texts for its check, and drops the oldest beyond them as well.
        private readonly PlayerTextQueue _received = new PlayerTextQueue(
            PlayerChatSettings.DefaultMaxReceivedTexts,
            PlayerChatSettings.MaxTextLengthLimit);
        private readonly List<(RequestId Request, ChatSendResult Result)> _answers =
            new List<(RequestId, ChatSendResult)>();
        private readonly List<Known> _known = new List<Known>();
        private long _lastRequest;
        private bool _playersChanged;
        private bool _updating;

        /// <param name="kit">The PlayFab adapter's chat of the local player.</param>
        /// <param name="clock">The clock of every deadline.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="InvalidOperationException">The PlayFab adapter refused the adapter's listener.</exception>
        public PlayFabMatchChat(PlayerChat kit, IMonotonicClock clock)
        {
            _kit = kit ?? throw new ArgumentNullException(nameof(kit));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));

            var added = _kit.Listeners.Add(new Listener(this));

            if (added.Failed)
            {
                throw new InvalidOperationException(KitCallText.Describe("PlayerChat.Listeners.Add", added));
            }
        }

        /// <inheritdoc />
        public event Action<RequestId, ChatSendResult>? SendCompleted;

        /// <inheritdoc />
        public event Action<ChatText>? TextReceived;

        /// <inheritdoc />
        public event Action? PlayersChanged;

        /// <inheritdoc />
        public bool IsConnected
        {
            get
            {
                _thread.Verify();
                return _kit.ConnectedNetworkCount > 0;
            }
        }

        /// <inheritdoc />
        public bool IsMicrophoneMuted
        {
            get
            {
                _thread.Verify();
                return _kit.IsMicrophoneMuted;
            }
        }

        /// <inheritdoc />
        public VoiceState LocalVoice
        {
            get
            {
                _thread.Verify();
                return VoiceOf(_kit.LocalIndicator);
            }
        }

        /// <inheritdoc />
        public bool HasLocalVoiceSession
        {
            get
            {
                _thread.Verify();
                return _kit.State == PlayerChatState.Ready;
            }
        }

        /// <inheritdoc />
        public ChatVoiceDeviceState LocalVoiceInputDeviceState
        {
            get
            {
                _thread.Verify();
                return DeviceStateOf(_kit.VoiceInputDeviceState);
            }
        }

        /// <inheritdoc />
        public ChatVoiceDeviceState LocalVoiceOutputDeviceState
        {
            get
            {
                _thread.Verify();
                return DeviceStateOf(_kit.VoiceOutputDeviceState);
            }
        }

        /// <summary>
        /// The settings of the PlayFab adapter's chat for NetRumble:
        /// the longest text of the game's rules, and the time limit of the text check.
        /// Give them to <see cref="PlayerChat.Create"/>. The other values keep the PlayFab adapter's defaults.
        /// </summary>
        /// <param name="maxTextLength">The longest typed text, in characters.
        /// The start-up gives the limit of the chat's rules.</param>
        /// <param name="textCheckTimeout">The time limit of one text check.
        /// The start-up gives the time of a send.</param>
        /// <exception cref="ArgumentOutOfRangeException">A value is out of the PlayFab adapter's range.</exception>
        public static PlayerChatSettings ChatSettings(int maxTextLength, TimeSpan textCheckTimeout)
            => new PlayerChatSettings(
                maxTextLength,
                PlayerChatSettings.DefaultMaxReceivedTexts,
                PlayerChatSettings.DefaultOperationCapacity,
                PlayerChatSettings.DefaultListenerCapacity,
                textCheckTimeout);

        /// <inheritdoc />
        public void AllowChat()
        {
            _thread.Verify();
            _ = _kit.AllowChat();
        }

        /// <inheritdoc />
        public void DisallowChat()
        {
            _thread.Verify();

            // The PlayFab adapter retries a microphone or a network that Party refused, so stopped chat stays stopped.
            _ = _kit.DisallowChat();
        }

        /// <inheritdoc />
        public void CheckPlayersAgain()
        {
            _thread.Verify();

            // Without a local player in Party, nothing is checked yet: the checks run when the player joins a network.
            _ = _kit.CheckPlayersAgain();
        }

        /// <inheritdoc />
        public void SetVoiceRenderVolume(float volume)
        {
            _thread.Verify();
            _ = _kit.SetVoiceRenderVolume(volume);
        }

        /// <inheritdoc />
        public void MuteMicrophone()
        {
            _thread.Verify();
            _ = _kit.MuteMicrophone();
        }

        /// <inheritdoc />
        public void UnmuteMicrophone()
        {
            _thread.Verify();

            // While chat is stopped, the PlayFab adapter refuses the unmute, and the microphone stays muted.
            _ = _kit.UnmuteMicrophone();
        }

        /// <inheritdoc />
        /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
        public RequestId SendText(string text, Deadline deadline)
        {
            _thread.Verify();

            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            _lastRequest++;
            var send = new Send(new RequestId(_lastRequest), text, deadline);
            _sends.Add(send);
            return send.Id;
        }

        /// <inheritdoc />
        public bool TryGetPlayer(PlayerKey player, out ChatPlayer facts)
        {
            _thread.Verify();

            if (TryFind(player, out var found))
            {
                facts = new ChatPlayer(
                    found.VoiceAllowed,
                    found.TextAllowed,
                    found.MutedByPlayer,
                    VoiceOf(found.Indicator));
                return true;
            }

            facts = default;
            return false;
        }

        /// <inheritdoc />
        public void MutePlayer(PlayerKey player)
        {
            _thread.Verify();

            // A player whom the PlayFab adapter does not track has nothing to mute. The next update reports the change.
            if (PlayFabKeys.TryGetEntity(player, out var entity))
            {
                _ = _kit.MutePlayer(entity);
            }
        }

        /// <inheritdoc />
        public void UnmutePlayer(PlayerKey player)
        {
            _thread.Verify();

            if (PlayFabKeys.TryGetEntity(player, out var entity))
            {
                _ = _kit.UnmutePlayer(entity);
            }
        }

        /// <summary>
        /// Moves each send forward in the PlayFab adapter, and gives the answers, the received texts
        /// and the changes of the players. Call it once a frame, after the PlayFab adapter's pump.
        /// </summary>
        /// <exception cref="InvalidOperationException">A handler of the chat's events called it.</exception>
        public void Update()
        {
            _thread.Verify();

            if (_updating)
            {
                throw new InvalidOperationException("A handler of the chat called its update.");
            }

            _updating = true;

            try
            {
                for (var index = 0; index < _sends.Count; index++)
                {
                    Advance(_sends[index]);
                }

                _sends.RemoveAll(send => send.IsDone);
                ComparePlayers();
                RaiseEvents();
            }
            finally
            {
                _updating = false;
            }
        }

        // The outcome of a send, from the PlayFab adapter's result of the command or of its operation.
        private static ChatSendResult ToSendResult(KitResult result)
        {
            if (result.Succeeded)
            {
                return new ChatSendResult(ChatSendOutcome.Sent, null);
            }

            var outcome = result.Code switch
            {
                KitErrorCode.NoTextRecipient => ChatSendOutcome.NoRecipient,
                KitErrorCode.TextRefused => ChatSendOutcome.Refused,
                KitErrorCode.TextCheckFailed => ChatSendOutcome.NotChecked,
                KitErrorCode.TimedOut => ChatSendOutcome.NotChecked,
                KitErrorCode.InvalidState => ChatSendOutcome.ChatUnavailable,
                KitErrorCode.Canceled => ChatSendOutcome.ChatChanged,
                _ => ChatSendOutcome.Failed,
            };

            return new ChatSendResult(outcome, KitCallText.Describe("PlayerChat.SendText", result));
        }

        private static ChatVoiceDeviceState DeviceStateOf(PartyVoiceDeviceState state)
        {
            ChatVoiceDeviceStatus status = DeviceStatusOf(state.Status);
            uint error = status == ChatVoiceDeviceStatus.Ready ? 0u : state.PartyErrorCode;
            return new ChatVoiceDeviceState(status, error);
        }

        private static ChatVoiceDeviceStatus DeviceStatusOf(PartyVoiceDeviceStatus status) => status switch
        {
            PartyVoiceDeviceStatus.Ready => ChatVoiceDeviceStatus.Ready,
            PartyVoiceDeviceStatus.NotSelected => ChatVoiceDeviceStatus.NotSelected,
            PartyVoiceDeviceStatus.NotFound => ChatVoiceDeviceStatus.NotFound,
            PartyVoiceDeviceStatus.ConsentDenied => ChatVoiceDeviceStatus.ConsentDenied,
            PartyVoiceDeviceStatus.UnsupportedFormat => ChatVoiceDeviceStatus.UnsupportedFormat,
            PartyVoiceDeviceStatus.InUse => ChatVoiceDeviceStatus.InUse,
            PartyVoiceDeviceStatus.Failed => ChatVoiceDeviceStatus.Failed,
            _ => ChatVoiceDeviceStatus.Unknown,
        };

        // Party's chat indicator of another player's voice, as the PlayFab adapter gives it, with NetRumble's name.
        private static VoiceState VoiceOf(ChatIndicator indicator) => indicator switch
        {
            ChatIndicator.Silent => VoiceState.Silent,
            ChatIndicator.Talking => VoiceState.Talking,
            ChatIndicator.VoiceOff => VoiceState.NotAllowed,
            ChatIndicator.Muted => VoiceState.Muted,
            ChatIndicator.NoInput => VoiceState.NoMicrophone,
            ChatIndicator.RemoteMuted => VoiceState.MicrophoneMuted,
            _ => VoiceState.Unknown,
        };

        // Party's chat indicator of the local player's voice, as the PlayFab adapter gives it, with NetRumble's name.
        private static VoiceState VoiceOf(LocalChatIndicator indicator) => indicator switch
        {
            LocalChatIndicator.Silent => VoiceState.Silent,
            LocalChatIndicator.Talking => VoiceState.Talking,
            LocalChatIndicator.Muted => VoiceState.MicrophoneMuted,
            LocalChatIndicator.NoInput => VoiceState.NoMicrophone,
            _ => VoiceState.Unknown,
        };

        private void Advance(Send send)
        {
            if (!send.Started)
            {
                send.Started = true;

                if (send.Deadline.HasPassed(_clock))
                {
                    Answer(send, new ChatSendResult(ChatSendOutcome.TimedOut, DeadlineDetail));
                    send.IsDone = true;
                    return;
                }

                // The PlayFab adapter checks the text in this call when the check answers at once.
                var started = _kit.SendText(send.Text, out var operation);

                if (started.Failed)
                {
                    Answer(send, ToSendResult(started));
                    send.IsDone = true;
                    return;
                }

                send.Operation = operation;
            }

            // The deadline decides before a late answer of the PlayFab adapter.
            // The cancel ends the send at once, and the text is not sent.
            if (!send.Answered && send.Deadline.HasPassed(_clock))
            {
                Answer(send, new ChatSendResult(ChatSendOutcome.TimedOut, DeadlineDetail));
                _ = send.Operation.Cancel();
            }

            if (!send.Operation.TryGetResult(out var ended))
            {
                return;
            }

            _ = send.Operation.Release();
            send.IsDone = true;
            Answer(send, ToSendResult(ended));
        }

        private void Answer(Send send, ChatSendResult result)
        {
            if (send.Answered)
            {
                return;
            }

            send.Answered = true;
            _answers.Add((send.Id, result));
        }

        // Finds what the PlayFab adapter knows now about a player. Allocates nothing.
        private bool TryFind(PlayerKey player, out KitChatPlayer found)
        {
            if (PlayFabKeys.TryGetEntity(player, out var entity))
            {
                var count = _kit.RemotePlayerCount;

                for (var index = 0; index < count; index++)
                {
                    if (_kit.GetRemotePlayer(index, out found).Succeeded && found.Entity == entity)
                    {
                        return true;
                    }
                }
            }

            found = default;
            return false;
        }

        // Compares what the PlayFab adapter knows about each player with the last frame.
        // The order of the PlayFab adapter's players changes when one leaves, so each player is found by its entity.
        private void ComparePlayers()
        {
            var count = _kit.RemotePlayerCount;
            var changed = count != _known.Count;

            for (var index = 0; index < count && !changed; index++)
            {
                changed = !_kit.GetRemotePlayer(index, out var player).Succeeded || !IsKnown(player);
            }

            if (!changed)
            {
                return;
            }

            _known.Clear();

            for (var index = 0; index < count; index++)
            {
                if (_kit.GetRemotePlayer(index, out var player).Succeeded)
                {
                    _known.Add(new Known(player));
                }
            }

            _playersChanged = true;
        }

        private bool IsKnown(in KitChatPlayer player)
        {
            foreach (var known in _known)
            {
                if (known.Entity == player.Entity)
                {
                    return known.Matches(player);
                }
            }

            return false;
        }

        // The events go out after the frame's work, so a handler may call the adapter at once.
        private void RaiseEvents()
        {
            for (var index = 0; index < _answers.Count; index++)
            {
                var (request, result) = _answers[index];
                SendCompleted?.Invoke(request, result);
            }

            _answers.Clear();

            if (_playersChanged)
            {
                _playersChanged = false;
                PlayersChanged?.Invoke();
            }

            // The update makes the strings of the text and of its sender's key, never the PlayFab adapter's pump.
            while (_received.Count > 0)
            {
                var sender = PlayFabKeys.Of(_received.OldestSender);

                if (sender.IsNone)
                {
                    _received.RemoveOldest();
                    continue;
                }

                var text = new ChatText(sender, _received.OldestText.ToString());
                _received.RemoveOldest();
                TextReceived?.Invoke(text);
            }
        }

        // A text that the PlayFab adapter's check accepted. The PlayFab adapter calls it during its pump, so it must
        // not throw.
        private void OnTextReceived(in KitChatText text)
        {
            if (text.Sender.IsEmpty || text.Length > PlayerChatSettings.MaxTextLengthLimit
                || text.CopyTo(_received.NextSlot(), out var written).Failed)
            {
                return;
            }

            _received.Add(text.Sender, written);
        }

        /// <summary>The PlayFab adapter's listener of the chat. It runs during the PlayFab adapter's pump. It must not
        /// throw.</summary>
        private sealed class Listener : IPlayerChatListener
        {
            private readonly PlayFabMatchChat _owner;

            public Listener(PlayFabMatchChat owner) => _owner = owner;

            public void OnTextReceived(in KitChatText text) => _owner.OnTextReceived(text);
        }

        /// <summary>What the PlayFab adapter knew about one player in the last frame.</summary>
        private readonly struct Known
        {
            private readonly bool _voiceAllowed;
            private readonly bool _textAllowed;
            private readonly bool _mutedByPlayer;

            public Known(in KitChatPlayer player)
            {
                Entity = player.Entity;
                _voiceAllowed = player.VoiceAllowed;
                _textAllowed = player.TextAllowed;
                _mutedByPlayer = player.MutedByPlayer;
            }

            public EntityId Entity { get; }

            public bool Matches(in KitChatPlayer player)
                => _voiceAllowed == player.VoiceAllowed
                    && _textAllowed == player.TextAllowed
                    && _mutedByPlayer == player.MutedByPlayer;
        }

        /// <summary>One send of typed text, from its call until the PlayFab adapter ends it.</summary>
        private sealed class Send
        {
            public Send(RequestId id, string text, Deadline deadline)
            {
                Id = id;
                Text = text;
                Deadline = deadline;
            }

            public RequestId Id { get; }

            // The player's text. It is never written to a log.
            public string Text { get; }

            public Deadline Deadline { get; }

            public bool Started { get; set; }

            public bool Answered { get; set; }

            public bool IsDone { get; set; }

            public OperationHandle Operation { get; set; }
        }
    }
}
