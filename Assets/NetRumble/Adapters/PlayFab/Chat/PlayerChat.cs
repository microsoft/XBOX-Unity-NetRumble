using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;
using Unity.Profiling;

namespace NetRumble.Adapters.PlayFab.Chat
{
#pragma warning disable CS1591
    public enum PartyVoiceDeviceStatus : byte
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

    public readonly struct PartyVoiceDeviceState
    {
        internal PartyVoiceDeviceState(PartyVoiceDeviceStatus status, uint partyErrorCode)
        {
            Status = status;
            PartyErrorCode = partyErrorCode;
        }

        public PartyVoiceDeviceStatus Status
        {
            [HotPath]
            get;
        }

        public uint PartyErrorCode
        {
            [HotPath]
            get;
        }
    }
#pragma warning restore CS1591

    /// <summary>
    /// The voice and text chat of the local player over PlayFab Party.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The chat builds on the <see cref="PartyOwner"/>. The owner owns Party, and it applies the chat rules to each
    /// remote player: the check of the player's Xbox ID claim, the separate Xbox privacy checks of voice and text,
    /// and the mute and avoid lists.
    /// </para>
    /// <para>
    /// The chat connects the local player's chat control to each Party network in which Party authenticates the
    /// local player. It sends typed text after the game's text check, and only to the players whom the rules allow.
    /// It gives each received text, after the same check, to the game's listeners with the sender's
    /// authenticated identity. It mutes and unmutes the microphone and the voices of other players.
    /// The game can stop chat and allow it again, for example when the player's communications
    /// privilege changes, and it can run the checks again when the account changes.
    /// </para>
    /// <para>
    /// With <see cref="KitFeatures.PartyAccessibility"/>, the chat also gives captions:
    /// it asks Party to transcribe the voices of the other players, and it gives each phrase
    /// to the game's caption listeners, only from a player whom the local player may hear.
    /// </para>
    /// <para>
    /// The runtime pumps the chat as an <see cref="IKitSubsystem"/>,
    /// after the Party owner. Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed partial class PlayerChat : IKitSubsystem
    {
        /// <summary>
        /// The largest size of a typed text, in UTF-8 bytes without the closing null.
        /// </summary>
        /// <remarks>
        /// It is Party's limit, <c>c_maxChatTextMessageStringLength</c> in the GDK header <c>Party.h</c>.
        /// </remarks>
        public const int MaxTextUtf8Bytes = ChatTextRules.MaxUtf8Bytes;

        private const string ChatOffMessage =
            "The PlayFab adapter chat needs KitFeatures.PartyChat. Turn it on in the settings.";
        private const string NotReadyForNetworkMessage =
            "The local player joined a Party network before the local chat control was ready. "
                + "Chat stays off in that network. Join networks after the local player is ready.";
        private const string ConnectFailedMessage =
            "The PlayFab adapter could not connect the local chat control to a Party network. Chat stays off in that "
                + "network.";
        private const string DisconnectFailedMessage =
            "The PlayFab adapter could not disconnect the local chat control from a Party network.";
        private const string NetworksUnreadableMessage =
            "The PlayFab adapter could not read the Party networks of the local player.";
        private const string VolumeFailedMessage =
            "Party could not set the voice render volume. The PlayFab adapter tries again in each frame.";
        private const string MicrophoneFailedMessage =
            "Party could not mute or unmute the microphone. The PlayFab adapter tries again in each frame.";
        private const string UnknownSenderMessage =
            "The PlayFab adapter dropped a typed text from a chat control that it does not track.";
        private const string TextNotAllowedMessage =
            "The PlayFab adapter dropped a typed text from a player whose text the chat rules do not allow.";
        private const string TextNotValidMessage =
            "The PlayFab adapter dropped a typed text that is empty or longer than PlayerChatSettings.MaxTextLength.";
        private const string ReceivedTextsFullMessage =
            "The PlayFab adapter dropped a typed text, because PlayerChatSettings.MaxReceivedTexts texts wait for the "
                + "text check already.";
        private const string CheckNotStartedMessage =
            "The game's text check could not start for a received text. The PlayFab adapter dropped the text.";
        private const string TextRefusedMessage =
            "The game's text check refused a received text. The PlayFab adapter dropped the text.";
        private const string CheckFailedMessage =
            "The game's text check gave no answer for a received text. The PlayFab adapter dropped the text.";
        private const string CheckTimedOutMessage =
            "The game's text check took too long for a received text. The PlayFab adapter dropped the text.";
        private const string StateChangeRefusedMessage =
            "The PlayFab adapter refused a change of the chat state. This is a bug. Refused state:";

        private static readonly ProfilerMarker PumpMarker =
            new ProfilerMarker(KitMarkerNames.Package + "Party.Chat.Pump");

        private readonly PartyOwner _owner;
        private readonly PlayerChatSettings _settings;
        private readonly GuardedChatTextCheck _textCheck;
        private readonly KitLog _log;
        private readonly IMonotonicClock _clock;
        private readonly OperationTable _operations;
        private readonly ListenerRegistry<IPlayerChatListener> _listeners;
        private readonly ReceivedChatTexts _receivedTexts;
        private readonly StateMachine<PlayerChatState> _state;
        private readonly StateChangeReader _stateChanges;

        // The captions: the transcription options of each chat control
        // of the session, and the phrases for the caption listeners.
        private readonly ChatCaptions _captions;

        // The local chat control of the session that the chat follows, or null.
        // The owner keeps one wrapper for each session.
        private PARTY_CHAT_CONTROL_HANDLE _sessionChatControl;
        private int _connectedNetworks;

        // What the game wants for the microphone, and what Party has for the chat control of the session.
        // Each new chat control starts muted, so voice never opens a live microphone that the player did not ask for.
        private bool _microphoneMuted = true;
        private bool _microphoneApplied;
        private bool _appliedMicrophoneMuted;
        private bool _microphoneFailureLogged;
        private float _voiceRenderVolume = 1f;
        private bool _volumeFailureLogged;

        // The one check that runs: for the running send, or for the oldest received text.
        private TextCheckJob _check;
        private MonotonicTime _checkDeadline;

        // True while the chat calls a member of the game's text check, which must not call the PlayFab adapter
        // (IChatTextCheck). Each chat command refuses with InvalidState then, and changes nothing.
        // A cancel of the send's handle is no chat command: UpdateSend sees it after the check answers.
        // The flag does not cover the state changes that the Party owner gives the chat,
        // so a check that pumps the Party owner can still end the text work. SendText, UpdateSend and
        // UpdateReceivedTexts look for that after their calls, and ReleaseCheck releases each check only once.
        private bool _callingTextCheck;

        // The running send. Its text waits for the check, and its recipients are chosen after the check. The operation
        // table owns the deadline of the send, and it ends the send at the start of the pump (ExpireDeadlines).
        private string _sendText;
        private OperationHandle _sendOperation;

        // Creation is the warm-up of the chat: it allocates its tables and its ring here.
        // Each size comes from the chat's own settings, not from the settings asset of the runtime.
        private PlayerChat(KitRuntime runtime, PartyOwner owner, PlayerChatSettings settings, IChatTextCheck textCheck)
        {
            _owner = owner;
            _settings = settings;
            _log = runtime.Log;
            _clock = runtime.Clock;
            _textCheck = new GuardedChatTextCheck(textCheck, _log);
            _operations = new OperationTable(settings.OperationCapacity);
            _listeners = new ListenerRegistry<IPlayerChatListener>(settings.ListenerCapacity, _log);
            _receivedTexts = new ReceivedChatTexts(settings.MaxReceivedTexts);
            _state = new StateMachine<PlayerChatState>(
                PlayerChatState.NoChatControl,
                new StateTransition<PlayerChatState>(PlayerChatState.NoChatControl, PlayerChatState.Ready),
                new StateTransition<PlayerChatState>(PlayerChatState.Ready, PlayerChatState.NoChatControl),
                new StateTransition<PlayerChatState>(PlayerChatState.NoChatControl, PlayerChatState.ShutDown),
                new StateTransition<PlayerChatState>(PlayerChatState.Ready, PlayerChatState.ShutDown));
            _stateChanges = new StateChangeReader(this);
            _captions = new ChatCaptions(owner, _log, settings.ListenerCapacity, runtime.Configuration);
        }

        /// <summary>
        /// Gets the current state.
        /// </summary>
        public PlayerChatState State
        {
            [HotPath]
            get => _state.Current;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// It becomes true at once in <see cref="BeginShutdown"/>.
        /// The chat starts no native work that can call it back.
        /// </remarks>
        public bool IsShutDown => _state.Current == PlayerChatState.ShutDown;

        /// <summary>
        /// Gets the registry of the chat's listeners. Add each listener once, for example at start-up.
        /// </summary>
        /// <remarks>
        /// <see cref="PlayerChatSettings.ListenerCapacity"/> limits the number of listeners.
        /// </remarks>
        public IListenerRegistry<IPlayerChatListener> Listeners => _listeners;

        /// <summary>
        /// Gets the registry of the chat's caption listeners. Add each listener once, for example at start-up.
        /// </summary>
        /// <remarks>
        /// <see cref="PlayerChatSettings.ListenerCapacity"/> limits the number of caption listeners too.
        /// </remarks>
        public IListenerRegistry<ICaptionListener> CaptionListeners => _captions.Listeners;

        /// <summary>
        /// Gets a value that is true when the settings turn on
        /// <see cref="KitFeatures.PartyAccessibility"/>, so the chat can give captions.
        /// </summary>
        public bool AreCaptionsAvailable
        {
            [HotPath]
            get => _captions.IsAvailable;
        }

        /// <summary>
        /// Gets the caption mode that the game set with <see cref="SetCaptionMode"/>.
        /// The chat starts with <see cref="CaptionMode.Off"/>.
        /// </summary>
        public CaptionMode CaptionMode
        {
            [HotPath]
            get => _captions.Mode;
        }

        /// <summary>
        /// Gets a value that is false while the game stops chat with <see cref="DisallowChat"/>.
        /// </summary>
        public bool IsChatAllowed
        {
            [HotPath]
            get => _owner.IsChatAllowed;
        }

        /// <summary>
        /// Gets a value that is true when the game wants the microphone muted. A new chat control starts muted.
        /// </summary>
        /// <remarks>
        /// The chat gives the value to Party as soon as the local player has a chat control.
        /// <see cref="LocalIndicator"/> shows the state that Party has.
        /// </remarks>
        public bool IsMicrophoneMuted
        {
            [HotPath]
            get => _microphoneMuted;
        }

#pragma warning disable CS1591
        public PartyVoiceDeviceState VoiceInputDeviceState
        {
            [HotPath]
            get => ReadyChatControl() is null ? default : _owner.VoiceInputDeviceState;
        }

        public PartyVoiceDeviceState VoiceOutputDeviceState
        {
            [HotPath]
            get => ReadyChatControl() is null ? default : _owner.VoiceOutputDeviceState;
        }
#pragma warning restore CS1591

        /// <summary>
        /// Gets the voice state of the local player, for a talking indicator. Each read asks Party.
        /// </summary>
        public LocalChatIndicator LocalIndicator
        {
            [HotPath]
            get
            {
                PARTY_CHAT_CONTROL_HANDLE localChatControl = ReadyChatControl();
                if (localChatControl is null
                    || PartyCalls.GetLocalChatIndicator(
                        localChatControl,
                        out PARTY_LOCAL_CHAT_CONTROL_CHAT_INDICATOR indicator)
                        != PartyCalls.Success)
                {
                    return LocalChatIndicator.Unknown;
                }

                return ToLocalIndicator(indicator);
            }
        }

        /// <summary>
        /// Gets the number of Party networks to which Party reports that the local chat control is connected.
        /// </summary>
        public int ConnectedNetworkCount
        {
            [HotPath]
            get => _connectedNetworks;
        }

        /// <summary>
        /// Gets the number of remote players that the chat tracks. <see cref="GetRemotePlayer"/> reads each one.
        /// </summary>
        /// <remarks>
        /// The order of the players changes when a player leaves. <see cref="PartySettings.MaxRemoteChatPlayers"/>
        /// limits the number. Chat with a player who joins after that stays off.
        /// </remarks>
        public int RemotePlayerCount
        {
            [HotPath]
            get => _state.Current == PlayerChatState.ShutDown ? 0 : _owner.RemoteChatPlayerCount;
        }

        /// <summary>
        /// Creates the chat, and adds it to the runtime as a subsystem.
        /// </summary>
        /// <param name="runtime">The running runtime.</param>
        /// <param name="partyOwner">The Party owner.
        /// Add it to the runtime before the chat, because the chat uses it.</param>
        /// <param name="settings">The settings.</param>
        /// <param name="textCheck">The game's text check. The chat keeps it.
        /// In the Editor and in development builds, <c>DevelopmentChatTextCheck</c> can stand in for it.</param>
        /// <param name="chat">The chat, or null when the creation failed.</param>
        /// <returns>
        /// Success. <see cref="KitErrorCode.InvalidArgument"/> for a null argument.
        /// <see cref="KitErrorCode.ShutDown"/> after the shutdown of the runtime or of the Party owner has begun.
        /// <see cref="KitErrorCode.FeatureUnavailable"/> when the settings turn <see cref="KitFeatures.PartyChat"/>
        /// off. <see cref="KitErrorCode.AlreadyExists"/> when the Party owner has a chat already.
        /// <see cref="KitErrorCode.PoolFull"/> when the runtime has no room for another subsystem.
        /// </returns>
        /// <remarks>
        /// The chat allocates its tables and its ring of received texts here, so create it at start-up.
        /// The runtime shuts the chat down before the Party owner.
        /// </remarks>
        public static KitResult Create(
            KitRuntime runtime,
            PartyOwner partyOwner,
            PlayerChatSettings settings,
            IChatTextCheck textCheck,
            out PlayerChat chat)
        {
            chat = null;
            if (runtime is null || partyOwner is null || settings is null || textCheck is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (runtime.State != KitRuntimeState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (!runtime.Configuration.IsEnabled(KitFeatures.PartyChat))
            {
                runtime.Log.Write(LogLevel.Error, ChatOffMessage);
                return KitResult.Failure(KitErrorCode.FeatureUnavailable);
            }

            var created = new PlayerChat(runtime, partyOwner, settings, textCheck);
            KitResult attached = partyOwner.AttachChat(created._stateChanges);
            if (attached.Failed)
            {
                return attached;
            }

            KitResult added = runtime.AddSubsystem(created);
            if (added.Failed)
            {
                partyOwner.DetachChat(created._stateChanges);
                return added;
            }

            chat = created;
            return KitResult.Success;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// It follows the local chat control of the Party owner, applies the microphone and the caption options,
        /// ends the running send, and checks the received texts and gives them to the listeners.
        /// It does nothing while the chat calls the game's text check,
        /// because the check must not call the PlayFab adapter (<see cref="IChatTextCheck"/>).
        /// </remarks>
        [HotPath]
        public void Pump(MonotonicTime now)
        {
            if (_state.Current == PlayerChatState.ShutDown || _callingTextCheck)
            {
                return;
            }

            PumpMarker.Begin();
            try
            {
                _operations.ExpireDeadlines(now);
                FollowSession();
                ApplyMicrophone();
                _ = ApplyVoiceRenderVolume();
                ApplyCaptions();
                UpdateSend();
                UpdateReceivedTexts(now);
            }
            finally
            {
                PumpMarker.End();
            }
        }

        /// <inheritdoc/>
        /// <remarks>
        /// The chat stops reading Party's state changes, ends a running send with <see cref="KitErrorCode.ShutDown"/>,
        /// drops the received texts, releases the running text check and closes its listener registries.
        /// When the game's text check threw more than one exception, the chat logs the number of the
        /// exceptions after the first. It holds no native handle of its own, so it is shut down at once.
        /// The Party owner shuts down after it and ends the chat in Party. The runtime calls it,
        /// and it runs also while the chat calls the game's text check, because the shutdown must end.
        /// </remarks>
        public void BeginShutdown()
        {
            if (_state.Current == PlayerChatState.ShutDown)
            {
                return;
            }

            _owner.DetachChat(_stateChanges);
            _operations.Close();
            ClearSend();
            ReleaseCheck();
            _textCheck.ReportRepeatedThrows();
            _receivedTexts.Clear();
            _listeners.Close();
            _captions.Close();
            _sessionChatControl = null;
            _connectedNetworks = 0;
            MoveTo(PlayerChatState.ShutDown);
        }

        /// <inheritdoc/>
        /// <remarks>
        /// It does the same as <see cref="BeginShutdown"/>, which ends at once.
        /// </remarks>
        public void ForceShutdown() => BeginShutdown();

        // The job of the one text check that runs.
        private enum TextCheckJob
        {
            None = 0,
            Send = 1,
            ReceivedText = 2,
        }

        // Gives one received text to one listener, without boxing.
        private readonly struct TextReceivedEvent : IListenerEvent<IPlayerChatListener>
        {
            private readonly ChatText _text;

            internal TextReceivedEvent(in ChatText text)
            {
                _text = text;
            }

            [HotPath]
            public void DeliverTo(IPlayerChatListener listener) => listener.OnTextReceived(in _text);
        }

        // Gives Party's state changes from the Party owner to the chat, during the owner's pump.
        private sealed class StateChangeReader : IPartyStateChangeHandler
        {
            private readonly PlayerChat _chat;

            internal StateChangeReader(PlayerChat chat)
            {
                _chat = chat;
            }

            [HotPath]
            public void OnStateChange(PARTY_STATE_CHANGE stateChange) => _chat.OnStateChange(stateChange);

            // The chat sets no custom context in Party, so it has nothing to free.
            [HotPath]
            public void OnPartyCleaningUp()
            {
            }
        }
    }
}
