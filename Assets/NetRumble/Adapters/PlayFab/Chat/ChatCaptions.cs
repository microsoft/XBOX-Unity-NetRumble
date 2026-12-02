using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Chat
{
    // The captions of the player's chat, from Party's voice chat transcription.
    // It gives Party the transcription options of the game's caption mode for the local chat control of each session,
    // and it gives each transcribed phrase to the game's caption listeners, only from a remote player
    // whom the local player may hear. PlayerChat owns it: PlayerChat follows the session, pumps it,
    // and gives it Party's state changes while the chat is ready. Use it on the main thread only.
    internal sealed class ChatCaptions
    {
        // The voices of the other chat controls, in the language of the local chat control and in other languages
        // (Party.h, lines 2533-2548). The options leave out the local player's own voice and translation.
        // They never hold DisableProfanityMasking, so Party keeps masking profanity (Party.h, lines 2592-2600).
        private const PARTY_VOICE_CHAT_TRANSCRIPTION_OPTIONS OptionsOn =
            PARTY_VOICE_CHAT_TRANSCRIPTION_OPTIONS
                .PARTY_VOICE_CHAT_TRANSCRIPTION_OPTIONS_TRANSCRIBE_OTHER_CHAT_CONTROLS_WITH_MATCHING_LANGUAGES
            | PARTY_VOICE_CHAT_TRANSCRIPTION_OPTIONS
                .PARTY_VOICE_CHAT_TRANSCRIPTION_OPTIONS_TRANSCRIBE_OTHER_CHAT_CONTROLS_WITH_NON_MATCHING_LANGUAGES;

        private const PARTY_VOICE_CHAT_TRANSCRIPTION_OPTIONS OptionsOff =
            PARTY_VOICE_CHAT_TRANSCRIPTION_OPTIONS.PARTY_VOICE_CHAT_TRANSCRIPTION_OPTIONS_NONE;

        private const string OptionsRefusedMessage =
            "Party refused the caption options of the local chat control. The PlayFab adapter tries again in each "
                + "frame.";
        private const string OptionsFailedMessage =
            "Party could not apply the caption options of the local chat control. "
                + "The PlayFab adapter tries again when the game sets the caption mode or the local player gets a new "
                + "chat control.";
        private const string TranscriptionFailedMessage =
            "Party could not transcribe a phrase of a player. The caption listeners get the failure. "
                + "The PlayFab adapter logs only the first failure of each session.";

        private readonly PartyOwner _owner;
        private readonly KitLog _log;
        private readonly ListenerRegistry<ICaptionListener> _listeners;
        private readonly bool _available;

        // What the game wants. It stays from session to session.
        private CaptionMode _mode = CaptionMode.Off;

        // The options that the chat gave Party for the local chat control of the session,
        // and whether Party reported later that it could not apply them.
        // A new chat control starts with Party's own options, so the chat gives the options again.
        private bool _optionsGiven;
        private PARTY_VOICE_CHAT_TRANSCRIPTION_OPTIONS _givenOptions;
        private bool _optionsFailed;

        // A refusal is logged once until the next success, because the pump tries again in each frame.
        // A failed phrase is logged once in each session, because Party can fail each phrase of a speaker.
        private bool _refusalLogged;
        private bool _transcriptionFailureLogged;

        // Allocates the listener registry here, at setup.
        // The settings of the runtime tell whether the game may use captions.
        internal ChatCaptions(PartyOwner owner, KitLog log, int listenerCapacity, KitConfiguration configuration)
        {
            _owner = owner;
            _log = log;
            _listeners = new ListenerRegistry<ICaptionListener>(listenerCapacity, log);
            _available = configuration.IsEnabled(KitFeatures.PartyAccessibility);
        }

        internal IListenerRegistry<ICaptionListener> Listeners => _listeners;

        internal bool IsAvailable
        {
            [HotPath]
            get => _available;
        }

        internal CaptionMode Mode
        {
            [HotPath]
            get => _mode;
        }

        // PlatformSetting turns the captions on, because the PlayFab adapter cannot
        // read the speech-to-text setting of the platform (CaptionMode).
        private PARTY_VOICE_CHAT_TRANSCRIPTION_OPTIONS WantedOptions
        {
            [HotPath]
            get => _mode == CaptionMode.Off ? OptionsOff : OptionsOn;
        }

        // The local player has a new chat control.
        [HotPath]
        internal void BeginSession()
        {
            _optionsGiven = false;
            _optionsFailed = false;
            _refusalLogged = false;
            _transcriptionFailureLogged = false;
        }

        // Keeps the mode, and gives Party its options at once when the chat control of the session is ready.
        // Otherwise the pump gives them later. A mode that the game sets again also
        // tries again after Party reported that it could not apply the options.
        [HotPath]
        internal KitResult SetMode(CaptionMode mode, PARTY_CHAT_CONTROL_HANDLE readyChatControl)
        {
            if (mode != CaptionMode.Off && mode != CaptionMode.On && mode != CaptionMode.PlatformSetting)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (!_available)
            {
                return KitResult.Failure(KitErrorCode.FeatureUnavailable);
            }

            _mode = mode;
            if (readyChatControl is null || (_optionsGiven && _givenOptions == WantedOptions && !_optionsFailed))
            {
                return KitResult.Success;
            }

            return GiveOptions(readyChatControl);
        }

        // Gives Party the options of the mode when the chat control of the session does not have them yet.
        [HotPath]
        internal void Apply(PARTY_CHAT_CONTROL_HANDLE readyChatControl)
        {
            if (_available && (!_optionsGiven || _givenOptions != WantedOptions))
            {
                _ = GiveOptions(readyChatControl);
            }
        }

        // Party's answer to a change of the options.
        // An answer for other options belongs to an older change that a newer change replaced.
        [HotPath]
        internal void OnOptionsSet(PARTY_SET_TRANSCRIPTION_OPTIONS_COMPLETED_STATE_CHANGE completed)
        {
            if (!_optionsGiven || completed.options != _givenOptions)
            {
                return;
            }

            _optionsFailed = completed.result != PARTY_STATE_CHANGE_RESULT.PARTY_STATE_CHANGE_RESULT_SUCCEEDED;
            if (_optionsFailed)
            {
                _log.Write(
                    LogLevel.Warning,
                    OptionsFailedMessage,
                    KitResult.PartyFailure(KitErrorCode.SdkError, completed.errorDetail, false));
            }
        }

        // Gives the phrase to the listeners while the mode asks for captions and the game allows chat,
        // and only when the local player may hear the speaker. The speaker is the player of the chat control
        // that Party gives, found through the custom context of the Party owner, because the SDK gives a
        // new wrapper of the chat control in each state change. The local chat control has no such player.
        // The chat drops a phrase without a log line, because Party sends many phrases each second.
        [HotPath]
        internal void OnTranscriptionReceived(PARTY_VOICE_CHAT_TRANSCRIPTION_RECEIVED_STATE_CHANGE received)
        {
            if (_mode == CaptionMode.Off || !_owner.IsChatAllowed)
            {
                return;
            }

            RemoteChatPlayer speaker = _owner.FindRemoteChatPlayer(received.senderChatControl);
            if (speaker is null || !speaker.MayBeHeard)
            {
                return;
            }

            if (received.result != PARTY_STATE_CHANGE_RESULT.PARTY_STATE_CHANGE_RESULT_SUCCEEDED)
            {
                ReportFailure(speaker, received.errorDetail);
                return;
            }

            string text = received.transcription;
            if (text is null || text.Length > VoiceCaption.MaxLength || ChatTextRules.IsBlank(text))
            {
                return;
            }

            _ = speaker.TryGetVerifiedXboxUserId(out XboxUserId speakerXboxUserId);
            bool isFinal = received.type
                == PARTY_VOICE_CHAT_TRANSCRIPTION_PHRASE_TYPE.PARTY_VOICE_CHAT_TRANSCRIPTION_PHRASE_TYPE_FINAL;
            var caption =
                new VoiceCaption(speaker.Entity, speakerXboxUserId, isFinal, ToSource(received.sourceType), text);
            _listeners.Raise(new CaptionReceivedEvent(caption));
        }

        // The shutdown of the chat. No caption reaches the game after it.
        internal void Close() => _listeners.Close();

        [HotPath]
        private static CaptionSource ToSource(PARTY_AUDIO_SOURCE_TYPE source)
        {
            switch (source)
            {
                case PARTY_AUDIO_SOURCE_TYPE.PARTY_AUDIO_SOURCE_TYPE_MICROPHONE:
                    return CaptionSource.Microphone;
                case PARTY_AUDIO_SOURCE_TYPE.PARTY_AUDIO_SOURCE_TYPE_TEXT_TO_SPEECH:
                    return CaptionSource.TextToSpeech;
                default:
                    return CaptionSource.Unknown;
            }
        }

        // Party reports the end of the change later,
        // with a SetTranscriptionOptionsCompleted state change (OnOptionsSet).
        [HotPath]
        private KitResult GiveOptions(PARTY_CHAT_CONTROL_HANDLE chatControl)
        {
            PARTY_VOICE_CHAT_TRANSCRIPTION_OPTIONS options = WantedOptions;
            uint error = PartyCalls.SetTranscriptionOptions(chatControl, options);
            if (error != PartyCalls.Success)
            {
                KitResult failure = KitResult.PartyFailure(KitErrorCode.SdkError, error, true);
                if (!_refusalLogged)
                {
                    _log.Write(LogLevel.Warning, OptionsRefusedMessage, failure);
                    _refusalLogged = true;
                }

                return failure;
            }

            _optionsGiven = true;
            _givenOptions = options;
            _optionsFailed = false;
            _refusalLogged = false;
            return KitResult.Success;
        }

        [HotPath]
        private void ReportFailure(RemoteChatPlayer speaker, uint errorDetail)
        {
            if (!_transcriptionFailureLogged)
            {
                _log.Write(
                    LogLevel.Warning,
                    TranscriptionFailedMessage,
                    KitResult.PartyFailure(KitErrorCode.SdkError, errorDetail, false));
                _transcriptionFailureLogged = true;
            }

            _listeners.Raise(new CaptionFailedEvent(speaker.Entity));
        }

        // Gives one caption to one listener, without boxing.
        private readonly struct CaptionReceivedEvent : IListenerEvent<ICaptionListener>
        {
            private readonly VoiceCaption _caption;

            internal CaptionReceivedEvent(in VoiceCaption caption)
            {
                _caption = caption;
            }

            [HotPath]
            public void DeliverTo(ICaptionListener listener) => listener.OnCaptionReceived(in _caption);
        }

        // Gives one failed phrase to one listener, without boxing.
        private readonly struct CaptionFailedEvent : IListenerEvent<ICaptionListener>
        {
            private readonly EntityId _speaker;

            internal CaptionFailedEvent(in EntityId speaker)
            {
                _speaker = speaker;
            }

            [HotPath]
            public void DeliverTo(ICaptionListener listener) => listener.OnCaptionFailed(in _speaker);
        }
    }
}
