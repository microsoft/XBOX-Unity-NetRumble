// NetRumble's captions over the PlayFab adapter's Party chat captions: other players' transcribed phrases that XBOX
// verified. Ported from MonoGame NetRumble GameCorePartyService.cs,
// GameCoreModerationService.cs and PlayerProfile.cs.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Chat;
using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform;
using NetRumble.Platform.Networking;
using CaptionMode = NetRumble.Platform.Networking.CaptionMode;
using IMonotonicClock = NetRumble.Platform.IMonotonicClock;
using KitCaptionMode = NetRumble.Adapters.PlayFab.Chat.CaptionMode;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// The settings of the captions of the chat, which the start-up gives from NetRumble's own values.
    /// </summary>
    public sealed class PlayFabCaptionSettings
    {
        /// <param name="maxPendingPhrases">
        /// The most phrases that wait for their text check.
        /// A new phrase beyond them drops the oldest phrase that waits.
        /// </param>
        /// <param name="checkTimeLimit">The time limit of the text check of one phrase.</param>
        /// <exception cref="ArgumentOutOfRangeException">The count or the time limit is not positive.</exception>
        public PlayFabCaptionSettings(int maxPendingPhrases, TimeSpan checkTimeLimit)
        {
            MaxPendingPhrases = maxPendingPhrases > 0
                ? maxPendingPhrases
                : throw new ArgumentOutOfRangeException(
                    nameof(maxPendingPhrases),
                    maxPendingPhrases,
                    "At least one phrase can wait.");
            CheckTimeLimit = checkTimeLimit > TimeSpan.Zero
                ? checkTimeLimit
                : throw new ArgumentOutOfRangeException(
                    nameof(checkTimeLimit),
                    checkTimeLimit,
                    "The limit is positive.");
        }

        /// <summary>The most phrases that wait for their text check.</summary>
        public int MaxPendingPhrases { get; }

        /// <summary>The time limit of the text check of one phrase.</summary>
        public TimeSpan CheckTimeLimit { get; }
    }

    /// <summary>
    /// Why a whole phrase of the captions did not reach the game. It never names the phrase or the speaker.
    /// </summary>
    public enum CaptionDrop
    {
        /// <summary>
        /// The string verification of XBOX services refused the phrase: it is offensive, or too long to judge.
        /// </summary>
        Refused = 0,

        /// <summary>The text check gave no answer: it could not start, or its call failed.</summary>
        Failed = 1,

        /// <summary>The text check had no answer within its time limit.</summary>
        TimedOut = 2,

        /// <summary>
        /// More phrases than the bound waited for their check, so the oldest phrase that waited went.
        /// </summary>
        Overflow = 3,
    }

    /// <summary>
    /// NetRumble's captions (<see cref="ICaptionSource"/>) over the PlayFab adapter's captions of Party chat
    /// (<see cref="PlayerChat.CaptionListeners"/>), each phrase after the string verification of XBOX services.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Who.</b> The PlayFab adapter asks Party to transcribe the voices of the other players, and it gives a
    /// phrase only from a player whom the local player may hear: the XBOX rules allow voice with the player,
    /// and the local player did not mute the player. Party masks profanity, and the PlayFab adapter never
    /// turns the masking off. The adapter names each speaker by the entity that Party authenticated.
    /// </para>
    /// <para>
    /// <b>Whole phrases.</b> The adapter checks and gives only final phrases.
    /// Party's header says that a final phrase has the profanity mask, and it does not say
    /// so for a hypothesis. MonoGame NetRumble also shows each phrase once, as one line.
    /// </para>
    /// <para>
    /// <b>The text check.</b> Each phrase passes the same check as a typed text before the game gets it:
    /// the PlayFab adapter's <see cref="IChatTextCheck"/>, which NetRumble gives as the string verification of XBOX
    /// services, as MonoGame NetRumble checks each phrase. The captions have an instance of the check of their own, so
    /// a phrase never waits for the check of a typed text. One check runs at a time, the oldest phrase first, within
    /// its time limit. A phrase that the check refuses, and a phrase whose check cannot start, fails or has no answer
    /// in time, drops with no word to the player, as MonoGame drops it: the check fails closed. When a phrase arrives,
    /// the game checks again that the local player may still hear its speaker, as MonoGame does after its check.
    /// </para>
    /// <para>
    /// <b>The waiting phrases.</b> At most <see cref="PlayFabCaptionSettings.MaxPendingPhrases"/>
    /// phrases wait for their check. A new phrase beyond them drops the oldest phrase that waits:
    /// the captions show only their newest rows, so the newer phrases would push it out at once.
    /// MonoGame starts the check of each phrase at once instead, with no bound.
    /// </para>
    /// <para>
    /// <b>The mode.</b> <see cref="SetMode"/> gives the player's setting to the PlayFab adapter,
    /// which needs <c>KitFeatures.PartyAccessibility</c> in NetRumble's settings asset.
    /// The PlayFab adapter turns captions on for <see cref="CaptionMode.PlatformSetting"/>,
    /// because it cannot read the speech-to-text setting of the platform yet, as MonoGame NetRumble does.
    /// The PlayFab adapter keeps the mode for each chat control of the local player, and it tries again in each frame
    /// when Party refuses the options at once. With the captions off, the phrases that wait and the check that runs go.
    /// </para>
    /// <para>
    /// <b>Life.</b> The multiplayer side makes one with the PlayFab adapter's chat, and calls <see cref="Update"/> once
    /// a frame, after the PlayFab adapter's pump. Use it on the main thread only. It writes no log line, and never a
    /// phrase.
    /// </para>
    /// </remarks>
    public sealed class PlayFabCaptions : ICaptionSource
    {
        private readonly PlayerChat _kit;
        private readonly IChatTextCheck _check;
        private readonly IMonotonicClock _clock;
        private readonly TimeSpan _checkTimeLimit;
        private readonly MainThreadCheck _thread = MainThreadCheck.Capture();
        private readonly PlayerTextQueue _pending;

        // Each speaker once: the game shows one notice for a failure in a match.
        private readonly EntityId[] _failures = new EntityId[PartyNetworkSettings.MaxPlayersLimit];
        private int _failureCount;
        private int _overflows;
        private bool _checking;
        private CaptionLine _checked;
        private Deadline _checkEnds;
        private CaptionMode _mode = CaptionMode.Off;
        private bool _updating;

        /// <param name="kit">The PlayFab adapter's chat of the local player.</param>
        /// <param name="check">
        /// The text check of the phrases: the chat's kind of check,
        /// in an instance of its own, which no other code uses.
        /// </param>
        /// <param name="clock">The clock of the time limit of a check.</param>
        /// <param name="settings">How many phrases may wait for their check, and the time limit of a check.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="InvalidOperationException">The PlayFab adapter refused the adapter's listener.</exception>
        public PlayFabCaptions(
            PlayerChat kit,
            IChatTextCheck check,
            IMonotonicClock clock,
            PlayFabCaptionSettings settings)
        {
            _kit = kit ?? throw new ArgumentNullException(nameof(kit));
            _check = check ?? throw new ArgumentNullException(nameof(check));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
            _ = settings ?? throw new ArgumentNullException(nameof(settings));
            _checkTimeLimit = settings.CheckTimeLimit;
            _pending = new PlayerTextQueue(settings.MaxPendingPhrases, VoiceCaption.MaxLength);

            var added = _kit.CaptionListeners.Add(new Listener(this));

            if (added.Failed)
            {
                throw new InvalidOperationException(KitCallText.Describe("PlayerChat.CaptionListeners.Add", added));
            }
        }

        /// <inheritdoc />
        public event Action<CaptionLine>? LineReceived;

        /// <inheritdoc />
        public event Action<PlayerKey>? LineFailed;

        /// <summary>
        /// A whole phrase did not reach the game, and why: the text check refused it or gave no answer,
        /// or newer phrases pushed it out while it waited. Raised from <see cref="Update"/>,
        /// once for each such phrase. It never gives the phrase or the speaker.
        /// </summary>
        public event Action<CaptionDrop>? PhraseDropped;

        /// <inheritdoc />
        /// <remarks>False when NetRumble's settings asset turns <c>KitFeatures.PartyAccessibility</c> off.</remarks>
        public bool IsAvailable
        {
            get
            {
                _thread.Verify();
                return _kit.AreCaptionsAvailable;
            }
        }

        /// <inheritdoc />
        public CaptionMode Mode
        {
            get
            {
                _thread.Verify();
                return _mode;
            }
        }

        /// <inheritdoc />
        public void SetMode(CaptionMode mode)
        {
            _thread.Verify();
            _mode = mode;
            var kitMode = ToKit(mode);

            // Without the PlayFab adapter's captions, the call refuses with FeatureUnavailable
            // and changes nothing, and the options say that captions are not available.
            // The PlayFab adapter tries again by itself when Party refuses the options at once.
            _ = _kit.SetCaptionMode(kitMode);

            if (kitMode == KitCaptionMode.Off)
            {
                ForgetPhrases();
            }
        }

        /// <summary>
        /// Gives the failed phrases that the PlayFab adapter gave in its pump, moves the text checks of the phrases
        /// forward, and gives each phrase that its check accepted. Call it once a frame, after the PlayFab adapter's
        /// pump.
        /// </summary>
        /// <exception cref="InvalidOperationException">A handler of the captions' events called it.</exception>
        public void Update()
        {
            _thread.Verify();

            if (_updating)
            {
                throw new InvalidOperationException("A handler of the captions called their update.");
            }

            _updating = true;

            try
            {
                RaiseFailures();
                RaiseOverflows();
                CheckPhrases();
            }
            finally
            {
                _updating = false;
            }
        }

        // An unknown mode asks for no captions, so the game never turns on what the player did not choose.
        private static KitCaptionMode ToKit(CaptionMode mode) => mode switch
        {
            CaptionMode.PlatformSetting => KitCaptionMode.PlatformSetting,
            CaptionMode.On => KitCaptionMode.On,
            _ => KitCaptionMode.Off,
        };

        private void RaiseFailures()
        {
            for (var index = 0; index < _failureCount; index++)
            {
                var speaker = PlayFabKeys.Of(_failures[index]);

                if (!speaker.IsNone)
                {
                    LineFailed?.Invoke(speaker);
                }
            }

            Array.Clear(_failures, 0, _failureCount);
            _failureCount = 0;
        }

        private void RaiseOverflows()
        {
            while (_overflows > 0)
            {
                _overflows--;
                PhraseDropped?.Invoke(CaptionDrop.Overflow);
            }
        }

        // One check at a time, the oldest phrase first, as the PlayFab adapter checks the received texts of the chat.
        // A check that finishes in its start answers in the same frame,
        // so the loop goes on until a check waits or no phrase waits. Each step changes the state
        // before it raises an event, so a handler that turns the captions off ends the loop.
        private void CheckPhrases()
        {
            while (true)
            {
                if (_checking)
                {
                    if (!TryEndCheck())
                    {
                        return;
                    }
                }
                else if (_pending.Count > 0)
                {
                    StartOldestCheck();
                }
                else
                {
                    return;
                }
            }
        }

        // The update makes the strings of the phrase and of its speaker's key, never the PlayFab adapter's pump.
        private void StartOldestCheck()
        {
            var speaker = PlayFabKeys.Of(_pending.OldestSender);

            if (speaker.IsNone)
            {
                _pending.RemoveOldest();
                return;
            }

            var line = new CaptionLine(speaker, _pending.OldestText.ToString());
            _pending.RemoveOldest();
            StartCheck(line);
        }

        private void StartCheck(CaptionLine line)
        {
            // After a start that failed, no check runs, as the rules of the text check say.
            if (_check.Start(line.Text.AsSpan()).Failed)
            {
                PhraseDropped?.Invoke(CaptionDrop.Failed);
                return;
            }

            _checking = true;
            _checked = line;
            _checkEnds = Deadline.After(_clock, _checkTimeLimit);
        }

        // Ends the check that runs when it has an answer or its time is up,
        // and gives the phrase only when the check accepted it. False while the check waits.
        private bool TryEndCheck()
        {
            if (_check.IsFinished)
            {
                var answered = _check.ReadVerdict(out var acceptable);
                var line = _checked;
                EndCheck();

                if (answered.Failed)
                {
                    PhraseDropped?.Invoke(CaptionDrop.Failed);
                }
                else if (!acceptable)
                {
                    PhraseDropped?.Invoke(CaptionDrop.Refused);
                }
                else
                {
                    LineReceived?.Invoke(line);
                }

                return true;
            }

            if (_checkEnds.HasPassed(_clock))
            {
                EndCheck();
                PhraseDropped?.Invoke(CaptionDrop.TimedOut);
                return true;
            }

            return false;
        }

        // A check that has not finished goes on in the text check, and its answer is dropped.
        private void EndCheck()
        {
            if (!_checking)
            {
                return;
            }

            _checking = false;
            _checked = default;
            _check.Release();
        }

        // The phrases that wait, and the check that runs, go with no answer and no event.
        private void ForgetPhrases()
        {
            _pending.Clear();
            _overflows = 0;
            EndCheck();
        }

        // A phrase that the PlayFab adapter gave. The PlayFab adapter calls it during its pump, so it must not throw. A
        // new phrase beyond the bound drops the oldest phrase that waits. The phrase whose check runs does not wait, so
        // it stays.
        private void OnCaptionReceived(in VoiceCaption caption)
        {
            if (!caption.IsFinal)
            {
                return;
            }

            if (caption.Speaker.IsEmpty || caption.Length > VoiceCaption.MaxLength)
            {
                return;
            }

            if (_pending.IsFull)
            {
                _overflows++;
            }

            if (caption.CopyTo(_pending.NextSlot(), out var written).Failed)
            {
                return;
            }

            _pending.Add(caption.Speaker, written);
        }

        // A phrase that Party could not transcribe. The PlayFab adapter calls it during its pump, so it must not throw.
        private void OnCaptionFailed(in EntityId speaker)
        {
            if (speaker.IsEmpty || _failureCount == _failures.Length)
            {
                return;
            }

            for (var index = 0; index < _failureCount; index++)
            {
                if (_failures[index] == speaker)
                {
                    return;
                }
            }

            _failures[_failureCount++] = speaker;
        }

        /// <summary>
        /// The PlayFab adapter's listener of the captions. It runs during the PlayFab adapter's pump. It must not
        /// throw.
        /// </summary>
        private sealed class Listener : ICaptionListener
        {
            private readonly PlayFabCaptions _owner;

            public Listener(PlayFabCaptions owner) => _owner = owner;

            public void OnCaptionReceived(in VoiceCaption caption) => _owner.OnCaptionReceived(caption);

            public void OnCaptionFailed(in EntityId speaker) => _owner.OnCaptionFailed(speaker);
        }
    }
}
