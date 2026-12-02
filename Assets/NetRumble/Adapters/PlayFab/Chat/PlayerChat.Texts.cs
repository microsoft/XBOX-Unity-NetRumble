// The text chat: each sent text, and the text check of each received text before the game shows it.

using System;
using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Chat
{
    public sealed partial class PlayerChat
    {
        // Ends the running send when its check answers. When the send has ended already, by a cancel or by its
        // deadline, the chat drops it and never sends the text. The chat asks its own table, because a handle that the
        // game released reads Invalid, both while the send runs and after it has ended (OperationTable.IsRunning).
        [HotPath]
        private void UpdateSend()
        {
            if (_sendText is null)
            {
                return;
            }

            if (!_operations.IsRunning(_sendOperation))
            {
                ClearSend();
                return;
            }

            // A check that calls the PlayFab adapter, against the rule of IChatTextCheck, can drop the send during the
            // call (DropTextWork). Then the check is released already, and the chat reads no answer from it.
            bool finished = IsTextCheckFinished();
            if (_check != TextCheckJob.Send || !finished)
            {
                return;
            }

            KitResult outcome = ReadVerdict();
            ReleaseCheck();

            // The game's check code (IsFinished, ReadVerdict, Release) can cancel the send,
            // so the chat asks its table again before it sends.
            if (!_operations.IsRunning(_sendOperation))
            {
                ClearSend();
                return;
            }

            if (outcome.Succeeded)
            {
                outcome = _owner.SendText(_sendText);
            }

            _ = _operations.Complete(_sendOperation, outcome);
            ClearSend();
        }

        // Checks the received texts one at a time, oldest first, while no send's check runs. Each pass of the loop ends
        // one text or returns, so the loop ends. While a received text is checked, it is the oldest text of the ring.
        // A check that calls the PlayFab adapter, against the rule of IChatTextCheck, can still end the text work
        // during the call: for example, a pump of the Party owner gives the chat a state change that drops the
        // texts (DropTextWork). So after each call into the check, the loop goes on only while the check of the
        // received text is still the current check, and it never takes a text out of a ring that the call emptied.
        [HotPath]
        private void UpdateReceivedTexts(MonotonicTime now)
        {
            while (_check != TextCheckJob.Send && _receivedTexts.Count > 0)
            {
                if (_check == TextCheckJob.None && !StartReceivedTextCheck(now))
                {
                    continue;
                }

                bool finished = IsTextCheckFinished();
                if (_check != TextCheckJob.ReceivedText)
                {
                    return;
                }

                if (finished)
                {
                    DeliverOldestText();
                }
                else if (now >= _checkDeadline)
                {
                    _receivedTexts.RemoveOldest();
                    ReleaseCheck();
                    _log.Write(LogLevel.Warning, CheckTimedOutMessage);
                }
                else
                {
                    return;
                }
            }
        }

        // Starts the check of the oldest text. False when it dropped that text instead: its sender left, the rules
        // stopped text with the sender while the text waited, or the check could not start. Also false when the call
        // into the check ended the text work or the chat, so the text is gone. Then the chat releases the check.
        [HotPath]
        private bool StartReceivedTextCheck(MonotonicTime now)
        {
            RemoteChatPlayer sender = _receivedTexts.OldestSender();
            if (sender is null || !sender.Decision.TextAllowed)
            {
                _receivedTexts.RemoveOldest();
                return false;
            }

            string text = _receivedTexts.OldestText();
            KitResult started = StartTextCheck(text.AsSpan());
            bool kept = _state.Current != PlayerChatState.ShutDown && _receivedTexts.IsOldest(text);
            if (started.Failed)
            {
                if (kept)
                {
                    _receivedTexts.RemoveOldest();
                }

                _log.Write(LogLevel.Warning, CheckNotStartedMessage, started);
                return false;
            }

            _check = TextCheckJob.ReceivedText;
            _checkDeadline = now + _settings.TextCheckTimeout;
            if (kept)
            {
                return true;
            }

            ReleaseCheck();
            return false;
        }

        // Reads the answer for the oldest text, releases the check, and takes the text out of the ring.
        // Then it gives the text to the listeners when the check accepted it, and the sender may still send text.
        // When a call into the check ended the text work, the text is gone, and the answer belongs to no text.
        [HotPath]
        private void DeliverOldestText()
        {
            KitResult verdict = ReadVerdict();
            if (_check != TextCheckJob.ReceivedText)
            {
                return;
            }

            string text = _receivedTexts.OldestText();
            ReleaseCheck();
            if (!_receivedTexts.IsOldest(text))
            {
                return;
            }

            RemoteChatPlayer sender = _receivedTexts.OldestSender();
            _receivedTexts.RemoveOldest();
            if (verdict.Failed)
            {
                if (verdict.Code == KitErrorCode.TextRefused)
                {
                    _log.Write(LogLevel.Info, TextRefusedMessage);
                }
                else
                {
                    _log.Write(LogLevel.Warning, CheckFailedMessage, verdict);
                }

                return;
            }

            // The sender can leave, the rules can stop text,
            // and the local player can lose its chat control while the check runs.
            if (sender is null
                || !sender.Decision.TextAllowed
                || !_owner.IsChatAllowed
                || _owner.State != PartyOwnerState.LocalPlayerReady)
            {
                return;
            }

            _ = sender.TryGetVerifiedXboxUserId(out XboxUserId senderXboxUserId);
            var received = new ChatText(sender.Entity, senderXboxUserId, text);
            _listeners.Raise(new TextReceivedEvent(received));
        }

        // Reads the answer of the finished check.
        // Success only when the check accepted the text. The caller releases the check.
        [HotPath]
        private KitResult ReadVerdict()
        {
            KitResult verdict;
            bool acceptable;
            bool calling = _callingTextCheck;
            _callingTextCheck = true;
            try
            {
                verdict = _textCheck.ReadVerdict(out acceptable);
            }
            finally
            {
                _callingTextCheck = calling;
            }

            if (verdict.Failed)
            {
                return verdict;
            }

            return acceptable ? KitResult.Success : KitResult.Failure(KitErrorCode.TextRefused);
        }

        // The check stops being current before the call into the game's Release. A check that calls the PlayFab
        // adapter, against the rule of IChatTextCheck, can reach ReleaseCheck again inside that call,
        // for example when it pumps the Party owner and the chat drops its text work (DropTextWork).
        // That nested call then does nothing, so the game's check gets one Release for each Start.
        [HotPath]
        private void ReleaseCheck()
        {
            if (_check == TextCheckJob.None)
            {
                return;
            }

            _check = TextCheckJob.None;
            bool calling = _callingTextCheck;
            _callingTextCheck = true;
            try
            {
                _textCheck.Release();
            }
            finally
            {
                _callingTextCheck = calling;
            }
        }

        // Each call into the game's text check sets _callingTextCheck.
        // The finally block gives the flag its earlier value back, also when the call throws past
        // the guard of the check, so a call that runs inside another call keeps the flag set.
        [HotPath]
        private KitResult StartTextCheck(ReadOnlySpan<char> text)
        {
            bool calling = _callingTextCheck;
            _callingTextCheck = true;
            try
            {
                return _textCheck.Start(text);
            }
            finally
            {
                _callingTextCheck = calling;
            }
        }

        [HotPath]
        private bool IsTextCheckFinished()
        {
            bool calling = _callingTextCheck;
            _callingTextCheck = true;
            try
            {
                return _textCheck.IsFinished;
            }
            finally
            {
                _callingTextCheck = calling;
            }
        }

        // Forgets the running send. The caller has ended its operation, or the operation has ended by itself.
        [HotPath]
        private void ClearSend()
        {
            if (_check == TextCheckJob.Send)
            {
                ReleaseCheck();
            }

            _sendText = null;
            _sendOperation = default;
        }

        // Ends the running send with the reason, and drops the received texts and their check.
        [HotPath]
        private void DropTextWork(KitErrorCode reason)
        {
            if (_sendText is not null)
            {
                _ = _operations.Complete(_sendOperation, KitResult.Failure(reason));
                ClearSend();
            }

            ReleaseCheck();
            _receivedTexts.Clear();
        }

        // Keeps the text for the check, when the chat rules allow text with its sender now.
        // The text's sender is the player of the chat control that Party gives, never a name that the text states.
        [HotPath]
        private void OnTextReceived(PARTY_CHAT_TEXT_RECEIVED_STATE_CHANGE received)
        {
            if (_state.Current != PlayerChatState.Ready || !_owner.IsChatAllowed)
            {
                return;
            }

            RemoteChatPlayer sender = _owner.FindRemoteChatPlayer(received.senderChatControl);
            if (sender is null)
            {
                _log.Write(LogLevel.Info, UnknownSenderMessage);
                return;
            }

            if (!sender.Decision.TextAllowed)
            {
                _log.Write(LogLevel.Info, TextNotAllowedMessage);
                return;
            }

            // CheckText also drops each blank text, and the ring of received texts needs that:
            // IsOldest tells its texts apart by their string objects. The SDK makes a new string
            // for each text that is not empty, but an empty text can be the shared empty string
            // (PlayFabAPI/PlayFabPartySDK/Source/Scripts/PartySDKCSharpSource/Helpers/Converters.cs,
            // lines 85-90, in the SDK).
            string text = received.chatText;
            if (CheckText(text).Failed)
            {
                _log.Write(LogLevel.Info, TextNotValidMessage);
                return;
            }

            if (!_receivedTexts.TryAdd(sender, text))
            {
                _log.Write(LogLevel.Warning, ReceivedTextsFullMessage);
            }
        }
    }
}
