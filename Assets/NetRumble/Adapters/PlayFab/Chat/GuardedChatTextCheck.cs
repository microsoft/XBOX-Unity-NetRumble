using System;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Chat
{
    // Calls the game's text check for the player's chat. The check is game code, so this is a boundary, as for the
    // listeners and the GDK completion dispatcher: an exception becomes fixed text with its HRESULT in the log,
    // and the check fails closed. A check that threw has its answer at once, TextCheckFailed, so the chat neither
    // sends nor shows the text, and the next text can still be checked. Use it on the main thread only. A check can
    // throw for each text, so the guard logs only the first exception and counts the others (FirstExceptionLog).
    // The chat writes their number at its shutdown, after it releases the running check (ReportRepeatedThrows).
    internal sealed class GuardedChatTextCheck : IChatTextCheck
    {
        private const string ThrewMessage =
            "The game's text check threw an exception. The PlayFab adapter does not send or show the text. "
                + "It logs the number of later exceptions at shutdown.";
        private const string ThrewAgainMessage = "The game's text check threw more exceptions. Their number:";

        private readonly IChatTextCheck _check;
        private readonly FirstExceptionLog _throws;

        // The failure of the running check after one of its calls threw, or success.
        private KitResult _fault;

        // check and log: not null. PlayerChat.Create checks the check, and the runtime gives the log.
        internal GuardedChatTextCheck(IChatTextCheck check, KitLog log)
        {
            _check = check;
            _throws = new FirstExceptionLog(log);
        }

        public bool IsFinished
        {
            [HotPath]
            get
            {
                if (_fault.Failed)
                {
                    return true;
                }

                try
                {
                    return _check.IsFinished;
                }
                catch (Exception exception)
                {
                    _fault = Report(exception);
                    return true;
                }
            }
        }

        // A start that throws gets a release, so that the game's check can start the next check.
        [HotPath]
        public KitResult Start(ReadOnlySpan<char> text)
        {
            _fault = KitResult.Success;
            try
            {
                return _check.Start(text);
            }
            catch (Exception exception)
            {
                KitResult failure = Report(exception);
                Release();
                return failure;
            }
        }

        [HotPath]
        public KitResult ReadVerdict(out bool acceptable)
        {
            acceptable = false;
            if (_fault.Failed)
            {
                return _fault;
            }

            try
            {
                return _check.ReadVerdict(out acceptable);
            }
            catch (Exception exception)
            {
                acceptable = false;
                return Report(exception);
            }
        }

        [HotPath]
        public void Release()
        {
            _fault = KitResult.Success;
            try
            {
                _check.Release();
            }
            catch (Exception exception)
            {
                _ = Report(exception);
            }
        }

        // Writes the number of the exceptions that the guard counted and did not log.
        // PlayerChat calls it at its shutdown.
        internal void ReportRepeatedThrows() => _throws.ReportRepeated(ThrewAgainMessage);

        [HotPath]
        private KitResult Report(Exception exception)
        {
            _throws.Report(ThrewMessage, exception);
            return KitResult.Failure(KitErrorCode.TextCheckFailed, exception.HResult, false);
        }
    }
}
