// The chat commands: send a text, the volume, the microphone, the captions, and the mute of a player.

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Chat
{
    public sealed partial class PlayerChat
    {
        /// <summary>
        /// Sends a typed text to the remote players whom the chat rules allow text with.
        /// </summary>
        /// <param name="text">
        /// The text: 1 to <see cref="PlayerChatSettings.MaxTextLength"/>
        /// characters and at most <see cref="MaxTextUtf8Bytes"/> UTF-8 bytes,
        /// with a character other than white space. The chat keeps the string until the send ends.
        /// </param>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the send started. <see cref="KitErrorCode.NoTextRecipient"/> when no
        /// player may receive the text now. Nothing was sent, and a retry may help later.
        /// <see cref="KitErrorCode.InvalidArgument"/> for a null text. <see cref="KitErrorCode.InvalidText"/>
        /// for a text with only white space. <see cref="KitErrorCode.TextTooLong"/> for a text that is too long.
        /// <see cref="KitErrorCode.InvalidState"/> when the local player has no chat control, the game stopped chat,
        /// or the chat calls the game's text check (<see cref="IChatTextCheck"/>). <see cref="KitErrorCode.PoolFull"/>
        /// when a send runs already, or <see cref="PlayerChatSettings.OperationCapacity"/> handles are not released.
        /// <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun. <see cref="KitErrorCode.Canceled"/> when
        /// the local player lost its chat control, or got a new one, while the chat called the game's text check
        /// in this command, also when that call shut the Party owner down. Only a check that calls the PlayFab adapter,
        /// against the rule of <see cref="IChatTextCheck"/>, can cause that. Another failure comes from the start of
        /// the game's text check, for example <see cref="KitErrorCode.TextCheckFailed"/> when it threw an exception.
        /// </returns>
        /// <remarks>
        /// <para>
        /// First, the game's text check checks the text. Then the chat sends it to the players
        /// whom the rules allow at that time. Party has no permission for sending text,
        /// so the chat chooses the recipients itself (<c>Party.h</c>, lines 2206-2214). One send runs at a time.
        /// </para>
        /// <para>
        /// The operation ends with success when Party took the text. That does not prove that another player
        /// received it. It ends with <see cref="KitErrorCode.TextRefused"/> when the check refused the text,
        /// with the failure of the check when the check gave no answer, with <see cref="KitErrorCode.TextCheckFailed"/>
        /// when the check threw an exception, with <see cref="KitErrorCode.NoTextRecipient"/> when no player may
        /// receive the text after the check, and with <see cref="KitErrorCode.SdkError"/> and Party's error code
        /// when Party refused the send. <see cref="PlayerChatSettings.TextCheckTimeout"/> is its time limit.
        /// A cancel ends it at once with <see cref="KitErrorCode.Canceled"/>, and the text is not sent,
        /// also when the game releases the handle right after the cancel. When the local player loses its chat control
        /// or the game stops chat, it ends with <see cref="KitErrorCode.Canceled"/> too. A release without a cancel
        /// does not stop the send: the chat still sends the text when the check accepts it, and it drops the result.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult SendText(string text, out OperationHandle operation)
        {
            operation = default;
            KitResult allowed = CheckCanChat();
            if (allowed.Failed)
            {
                return allowed;
            }

            // The chat control of the send's session, as the Party owner has it now.
            // CheckCanChat found the local player ready, so it is not null.
            PARTY_CHAT_CONTROL_HANDLE session = ReadyChatControl();
            KitResult valid = CheckText(text);
            if (valid.Failed)
            {
                return valid;
            }

            // A send that has ended, for example by a cancel, frees its place at once,
            // not only at the next pump. The chat asks its own table,
            // because a handle that the game released reads Invalid (OperationTable.IsRunning).
            if (_sendText is not null && !_operations.IsRunning(_sendOperation))
            {
                ClearSend();
            }

            if (_sendText is not null)
            {
                return KitResult.Failure(KitErrorCode.PoolFull);
            }

            if (!_owner.HasTextRecipient)
            {
                return KitResult.Failure(KitErrorCode.NoTextRecipient);
            }

            MonotonicTime deadline = _clock.Now + _settings.TextCheckTimeout;
            KitResult started = _operations.Start(deadline, out operation);
            if (started.Failed)
            {
                return started;
            }

            // A send comes before the check of a received text.
            // That text waits at the front of its ring, and it is checked again later.
            ReleaseCheck();
            KitResult checking = StartTextCheck(text.AsSpan());
            if (checking.Succeeded)
            {
                _check = TextCheckJob.Send;

                // A check that calls the PlayFab adapter, against the rule of IChatTextCheck, can shut the chat down or
                // end its session in this command, for example during Start. The chat records the check and the send
                // only after Start. So that shutdown could not release the check, and the end of the session
                // (FollowSession, DropTextWork) could neither release the check nor end the send. The chat does both
                // here: the send ends with ShutDown or Canceled, as a running send does. It asks the Party owner for
                // the ready chat control now, not its own cache: a call such as PartyOwner.ForceShutdown or
                // RemoveLocalPlayer ends the session, and no Party state change tells the chat, so its cache still
                // shows the old session.
                if (_state.Current == PlayerChatState.ShutDown)
                {
                    ReleaseCheck();
                    checking = KitResult.Failure(KitErrorCode.ShutDown);
                }
                else if (!ReferenceEquals(ReadyChatControl(), session))
                {
                    ReleaseCheck();
                    checking = KitResult.Failure(KitErrorCode.Canceled);
                }
            }

            if (checking.Failed)
            {
                _ = _operations.Complete(operation, checking);
                _ = operation.Release();
                operation = default;
                return checking;
            }

            _checkDeadline = deadline;
            _sendText = text;
            _sendOperation = operation;
            return KitResult.Success;
        }

#pragma warning disable CS1591
        [HotPath]
        public KitResult SetVoiceRenderVolume(float volume)
        {
            KitResult allowed = CheckCommand();
            if (allowed.Failed)
            {
                return allowed;
            }

            if (float.IsNaN(volume) || volume < 0f || volume > 1f)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            FollowSession();
            _voiceRenderVolume = volume;
            return ApplyVoiceRenderVolume();
        }
#pragma warning restore CS1591

        /// <summary>
        /// Mutes the microphone of the local player, so Party captures no voice.
        /// </summary>
        /// <returns>
        /// Success, <see cref="KitErrorCode.InvalidState"/> while the chat calls the game's text check,
        /// <see cref="KitErrorCode.SdkError"/> with Party's error code when Party refused the change,
        /// or <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// </returns>
        /// <remarks>
        /// When the local player has no chat control, the chat keeps the value and gives it to Party when
        /// the chat control is ready. When Party refuses the change, the chat tries again in each frame.
        /// </remarks>
        [HotPath]
        public KitResult MuteMicrophone()
        {
            KitResult allowed = CheckCommand();
            if (allowed.Failed)
            {
                return allowed;
            }

            FollowSession();
            _microphoneMuted = true;
            return ApplyMicrophoneNow();
        }

        /// <summary>
        /// Unmutes the microphone of the local player, so Party captures the player's voice.
        /// </summary>
        /// <returns>
        /// Success, <see cref="KitErrorCode.InvalidState"/> while the game stops chat or the chat calls
        /// the game's text check, <see cref="KitErrorCode.SdkError"/> with Party's error code when Party
        /// refused the change, or <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// </returns>
        /// <remarks>
        /// The voice reaches only the players whom the chat rules allow voice with.
        /// A new chat control starts muted again.
        /// </remarks>
        [HotPath]
        public KitResult UnmuteMicrophone()
        {
            KitResult allowed = CheckCommand();
            if (allowed.Failed)
            {
                return allowed;
            }

            FollowSession();
            if (!_owner.IsChatAllowed)
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            _microphoneMuted = false;
            return ApplyMicrophoneNow();
        }

        /// <summary>
        /// Sets whether Party transcribes the voices of the other players for captions.
        /// </summary>
        /// <param name="mode">The mode, for example the player's choice from your game's settings.</param>
        /// <returns>
        /// Success. <see cref="KitErrorCode.InvalidArgument"/> for a value that <see cref="CaptionMode"/>
        /// does not name. <see cref="KitErrorCode.FeatureUnavailable"/> when the settings turn
        /// <see cref="KitFeatures.PartyAccessibility"/> off. <see cref="KitErrorCode.SdkError"/> with
        /// Party's error code when Party refused the options. The chat tries again in each frame.
        /// <see cref="KitErrorCode.InvalidState"/> while the chat calls the game's text check.
        /// <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// </returns>
        /// <remarks>
        /// <para>
        /// The chat gives each caption to the listeners of <see cref="CaptionListeners"/>,
        /// only from a remote player whom the local player may hear: the chat rules allow voice with the player,
        /// and the local player did not mute the player. Party masks profanity by default,
        /// and the chat never turns the masking off. A caption does not go through the game's text check.
        /// </para>
        /// <para>
        /// The mode stays when the local player changes. When the local player has no chat control, the chat keeps the
        /// mode, and it gives Party the options of the mode when the chat control is ready. Each new chat control gets
        /// them again. Party reports the end of the change later. When Party could not apply the options, the chat logs
        /// a warning, and it tries again when the game sets the mode again or the local player gets a new chat control.
        /// </para>
        /// <para>
        /// <see cref="CaptionMode.PlatformSetting"/> turns the captions on in this version,
        /// because the PlayFab adapter cannot read the player's speech-to-text setting of the platform yet.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult SetCaptionMode(CaptionMode mode)
        {
            KitResult allowed = CheckCommand();
            if (allowed.Failed)
            {
                return allowed;
            }

            FollowSession();
            return _captions.SetMode(mode, _state.Current == PlayerChatState.Ready ? _sessionChatControl : null);
        }

        /// <summary>
        /// Mutes the voice of a remote player for the local player.
        /// </summary>
        /// <param name="player">The PlayFab entity that Party authenticated
        /// for the player, from <see cref="ChatPlayer.Entity"/>.</param>
        /// <returns>
        /// Success, <see cref="KitErrorCode.InvalidArgument"/> for an empty entity,
        /// <see cref="KitErrorCode.NotFound"/> when the chat tracks no such player,
        /// <see cref="KitErrorCode.InvalidState"/> when the Party owner has no local player or the chat
        /// calls the game's text check, or <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// </returns>
        /// <remarks>
        /// The mute adds to the chat rules: unmuting never lifts what the rules stop,
        /// and a change of the rules never lifts the mute. It ends when the player leaves.
        /// Typed text with the player does not change. When Party keeps the player's voice on,
        /// the Party owner removes the local player after three tries, so that Party ends the chat.
        /// </remarks>
        [HotPath]
        public KitResult MutePlayer(in EntityId player) => SetPlayerMuted(player, true);

        /// <summary>
        /// Ends the mute that <see cref="MutePlayer"/> set for a remote player.
        /// </summary>
        /// <param name="player">The PlayFab entity that Party authenticated
        /// for the player, from <see cref="ChatPlayer.Entity"/>.</param>
        /// <returns>The same results as <see cref="MutePlayer"/>.</returns>
        /// <remarks>
        /// The player's voice comes back only when the chat rules allow voice with the player.
        /// </remarks>
        [HotPath]
        public KitResult UnmutePlayer(in EntityId player) => SetPlayerMuted(player, false);

        /// <summary>
        /// Reads what the chat knows now about one remote player.
        /// </summary>
        /// <param name="index">The index of the player, from 0 to <see cref="RemotePlayerCount"/> minus 1.</param>
        /// <param name="player">The player, or the default value when the call failed.</param>
        /// <returns>
        /// Success, <see cref="KitErrorCode.InvalidArgument"/> for an index out of range,
        /// or <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// </returns>
        /// <remarks>
        /// The voice state of the player comes from Party with each call.
        /// </remarks>
        [HotPath]
        public KitResult GetRemotePlayer(int index, out ChatPlayer player)
        {
            player = default;
            if (_state.Current == PlayerChatState.ShutDown)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (index < 0 || index >= _owner.RemoteChatPlayerCount)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            RemoteChatPlayer remote = _owner.RemoteChatPlayerAt(index);
            player = new ChatPlayer(remote, ReadIndicator(remote));
            return KitResult.Success;
        }

        /// <summary>
        /// Allows chat again after <see cref="DisallowChat"/>.
        /// </summary>
        /// <returns>
        /// Success, <see cref="KitErrorCode.InvalidState"/> while the chat calls the game's text check,
        /// or <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// </returns>
        /// <remarks>
        /// The chat rules decide again for each remote player. The chat connects the local chat control again to each
        /// Party network of the local device. When a connection fails, the chat logs a warning, and chat stays off in
        /// that network until the local player joins it again. The microphone stays muted until the game unmutes it.
        /// </remarks>
        [HotPath]
        public KitResult AllowChat()
        {
            KitResult allowed = CheckCommand();
            if (allowed.Failed)
            {
                return allowed;
            }

            if (_owner.IsChatAllowed)
            {
                return KitResult.Success;
            }

            _owner.SetChatAllowed(true);
            FollowSession();
            if (_state.Current == PlayerChatState.Ready)
            {
                ConnectToDeviceNetworks();
            }

            return KitResult.Success;
        }

        /// <summary>
        /// Stops chat, for example when the local player's communications privilege is denied.
        /// </summary>
        /// <returns>
        /// Success, <see cref="KitErrorCode.InvalidState"/> while the chat calls the game's text check,
        /// <see cref="KitErrorCode.SdkError"/> with Party's error code when Party could not
        /// disconnect the chat control from a network or could not mute the microphone,
        /// or <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// </returns>
        /// <remarks>
        /// <para>
        /// Every decision denies chat, and the Party owner takes the chat permissions back.
        /// The chat mutes the microphone, disconnects the local chat control from each network,
        /// ends a running send with <see cref="KitErrorCode.Canceled"/>, and drops the received
        /// texts that wait for the check. Until <see cref="AllowChat"/>, the chat sends nothing,
        /// gives no received text and no caption to the game, and connects to no network.
        /// </para>
        /// <para>
        /// So chat is absent, not only silent, as in Godot NetRumble. The setting stays when the local player changes.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult DisallowChat()
        {
            KitResult allowed = CheckCommand();
            if (allowed.Failed)
            {
                return allowed;
            }

            if (!_owner.IsChatAllowed)
            {
                return KitResult.Success;
            }

            _owner.SetChatAllowed(false);
            FollowSession();
            DropTextWork(KitErrorCode.Canceled);
            _microphoneMuted = true;
            if (_state.Current != PlayerChatState.Ready)
            {
                return KitResult.Success;
            }

            KitResult muted = PushMicrophone();
            KitResult disconnected = DisconnectFromNetworks();
            return disconnected.Failed ? disconnected : muted;
        }

        /// <summary>
        /// Runs the checks of every remote player again, because the account of the local player changed.
        /// </summary>
        /// <returns>
        /// Success, <see cref="KitErrorCode.InvalidState"/> when the Party owner has no local player or the chat
        /// calls the game's text check, or <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// </returns>
        /// <remarks>
        /// Call it when your game sees that the account of the local player changed, for example its privileges
        /// or its privacy settings. The Party owner forgets the answers of the session and checks each Xbox
        /// ID claim and its privacy again. Chat with each player stays off until the new checks answer.
        /// The checks also run again by themselves
        /// for each player who joins, and a check that got no answer runs again when the roster changes.
        /// </remarks>
        [HotPath]
        public KitResult CheckPlayersAgain()
        {
            KitResult allowed = CheckCommand();
            if (allowed.Failed)
            {
                return allowed;
            }

            return _owner.CheckRemotePlayersAgain();
        }
    }
}
