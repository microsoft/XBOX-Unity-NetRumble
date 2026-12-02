// A render evidence that drops every report: the evidence of a release build.
#nullable enable

namespace NetRumble.Game.Rendering
{
    /// <summary>An <see cref="IRenderEvidence"/> that drops every report.</summary>
    public sealed class NullRenderEvidence : IRenderEvidence
    {
        /// <summary>The shared instance. It holds no state.</summary>
        public static NullRenderEvidence Instance { get; } = new NullRenderEvidence();

        private NullRenderEvidence()
        {
        }

        public void LightsCounted(int peak, int cappedFrames, bool litBodies)
        {
        }
    }
}
