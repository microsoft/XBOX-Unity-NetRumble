// The outcome line of one XBOX adapter call's end: worked with its time, or failed with its status, HRESULT and time.
#nullable enable

using NetRumble.Adapters.Xbox;

namespace NetRumble.Startup
{
    /// <summary>
    /// Writes the outcome line of the end of one call of an XBOX adapter, under the area and the step of its owner:
    /// <c>worked ms=&lt;n&gt;</c>, or <c>failed status=&lt;Status&gt; code=0x... ms=&lt;n&gt;</c>. An end that
    /// no GDK call gave, such as a deadline, has no code. The line holds no Xbox ID, no name and no address.
    /// </summary>
    internal static class XboxCallOutcome
    {
        /// <summary>
        /// Writes the line of one end, such as <c>report send worked
        /// ms=1250</c> or <c>report send failed status=TimedOut ms=30000</c>.
        /// </summary>
        public static void Write(string area, string step, XboxCallEnd end)
        {
            var time = OutcomeFact.Milliseconds(end.Duration);

            if (end.Result.Succeeded)
            {
                OutcomeLog.Write(area, step, "worked", time);
                return;
            }

            // An end without a call of the GDK has no HRESULT, such as a deadline, so its line has no code.
            if (end.Code == 0)
            {
                OutcomeLog.Write(area, step, "failed", OutcomeFact.Status(end.Result.Status), time);
                return;
            }

            OutcomeLog.Write(
                area,
                step,
                "failed",
                OutcomeFact.Status(end.Result.Status),
                OutcomeFact.Code(end.Code),
                time);
        }
    }
}
