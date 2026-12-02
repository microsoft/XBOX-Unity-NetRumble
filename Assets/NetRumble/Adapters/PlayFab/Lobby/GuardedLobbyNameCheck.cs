using System;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    // Calls the game's lobby name check. It is the one holder of that check, so every call into it,
    // before a send and before a show, passes here. The check is game code, so this is a boundary,
    // as for the chat's text check (GuardedChatTextCheck): an exception becomes fixed text with its HRESULT in the log,
    // and the check fails closed with TextCheckFailed, so the PlayFab adapter neither sends nor shows the name.
    // Use it on the main thread only. A game can copy names out in each frame, so the guard logs
    // only the first exception and counts the others (FirstExceptionLog). PlayerLobbies writes their
    // number when its shutdown ends, after the last call into the check (ReportRepeatedThrows).
    internal sealed class GuardedLobbyNameCheck
    {
        private const string ThrewMessage =
            "The game's lobby name check threw an exception. The PlayFab adapter does not send or show the name. "
                + "It logs the number of later exceptions at shutdown.";
        private const string ThrewAgainMessage = "The game's lobby name check threw more exceptions. Their number:";

        private readonly ILobbyNameCheck _check;
        private readonly FirstExceptionLog _throws;

        // check and log: not null. PlayerLobbies makes it with the game's check and the runtime's log.
        internal GuardedLobbyNameCheck(ILobbyNameCheck check, KitLog log)
        {
            _check = check;
            _throws = new FirstExceptionLog(log);
        }

        // Success when the game allows the name. TextRefused when the game refused it, and with a retry hint when
        // the game has not checked it yet. TextCheckFailed with the HRESULT of the exception when the check threw.
        [HotPath]
        internal KitResult Check(ReadOnlySpan<char> name)
        {
            LobbyNameVerdict verdict;
            try
            {
                verdict = _check.Check(name);
            }
            catch (Exception exception)
            {
                _throws.Report(ThrewMessage, exception);
                return KitResult.Failure(KitErrorCode.TextCheckFailed, exception.HResult, false);
            }

            switch (verdict)
            {
                case LobbyNameVerdict.Allowed:
                    return KitResult.Success;
                case LobbyNameVerdict.NotChecked:
                    return KitResult.Failure(KitErrorCode.TextRefused, 0, retryMayHelp: true);
                default:
                    return KitResult.Failure(KitErrorCode.TextRefused);
            }
        }

        // Writes the number of the exceptions that Check counted and did not log.
        // PlayerLobbies calls it when its shutdown ends.
        [HotPath]
        internal void ReportRepeatedThrows() => _throws.ReportRepeated(ThrewAgainMessage);
    }
}
