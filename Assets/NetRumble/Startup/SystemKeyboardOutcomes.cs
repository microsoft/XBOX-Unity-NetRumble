// The outcome line of the system keyboard: the end of each window, with no text.
#nullable enable

using NetRumble.Adapters.Xbox;

namespace NetRumble.Startup
{
    /// <summary>
    /// Writes the outcome line of each window of the system keyboard: how it ended,
    /// its HRESULT, its time, the kind of its text, and whether the game still took its answer.
    /// A line never holds the text, its length or the title of the window.
    /// </summary>
    internal static class SystemKeyboardOutcomes
    {
        private const string Area = "system-keyboard";
        private const string Step = "show";

        /// <summary>
        /// A window ended, such as <c>system-keyboard show worked ms=8200 scope=Alphanumeric answer=taken</c>, or
        /// <c>system-keyboard show canceled code=0x80004004 ms=3100 scope=Chat answer=dropped</c>.
        /// </summary>
        public static void WindowEnded(SystemKeyboardEnd end)
        {
            var call = end.Call;
            var time = OutcomeFact.Milliseconds(call.Duration);
            var scope = OutcomeFact.Name("scope", end.Scope.ToString());
            var answer = OutcomeFact.Word("answer", end.AnswerTaken ? "taken" : "dropped");

            if (call.Result.Succeeded)
            {
                OutcomeLog.Write(Area, Step, "worked", time, scope, answer);
                return;
            }

            // The player's close of the window is not a failure, and its code says which cancel the platform gave.
            if (call.Result.WasCanceled)
            {
                OutcomeLog.Write(Area, Step, "canceled", OutcomeFact.Code(call.Code), time, scope, answer);
                return;
            }

            // An end without a call of the GDK has no HRESULT,
            // such as a build without the GDK, so its line has no code.
            if (call.Code == 0)
            {
                OutcomeLog.Write(Area, Step, "failed", OutcomeFact.Status(call.Result.Status), time, scope, answer);
                return;
            }

            OutcomeLog.Write(
                Area,
                Step,
                "failed",
                OutcomeFact.Status(call.Result.Status),
                OutcomeFact.Code(call.Code),
                time,
                scope,
                answer);
        }
    }
}
