// DEVELOPMENT ONLY. Writes the passing-lights line of development builds: the lights each match used and took.
#nullable enable

using NetRumble.Game.Rendering;
using NetRumble.Startup;

namespace NetRumble.Development.Startup
{
    /// <summary>
    /// DEVELOPMENT ONLY. Writes the line of the passing lights of development builds and the Editor,
    /// at the end of each match: the most lights that wanted to shine in one frame,
    /// the frames that had more lights than the lit body shader takes, and whether the device ran that shader.
    /// A log reader judges the lights of a test run from this line and the frames.
    /// </summary>
    /// <remarks>
    /// The line goes through <see cref="OutcomeLog"/>, as the other outcome lines do, and holds counts and a word only.
    /// A release build writes no such line: a match whose setup names no evidence reports to
    /// <see cref="NullRenderEvidence"/>.
    /// </remarks>
    internal sealed class RenderOutcomes : IRenderEvidence
    {
        public void LightsCounted(int peak, int cappedFrames, bool litBodies)
            => OutcomeLog.Write(
                "render",
                "lights",
                "peak",
                OutcomeFact.Count("count", peak),
                OutcomeFact.Count("capped", cappedFrames),
                OutcomeFact.Word("lit", litBodies ? "on" : "off"));
    }
}
