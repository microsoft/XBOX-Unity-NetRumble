// Where a match reports how many passing lights it used, so that a development run can show it.
#nullable enable

namespace NetRumble.Game.Rendering
{
    /// <summary>
    /// Where a match reports how many passing lights it used, so that a log reader can check a development
    /// run from its log. A release build reports nowhere (<see cref="NullRenderEvidence"/>).
    /// </summary>
    /// <remarks>
    /// The game layer only counts. It reports at the end of each match, never in a frame.
    /// </remarks>
    public interface IRenderEvidence
    {
        /// <summary>
        /// The most lights that wanted to shine in one frame was <paramref name="peak"/>, and
        /// <paramref name="cappedFrames"/> frames had more lights than the shader takes, so the farthest ones were left
        /// out. <paramref name="litBodies"/> is true when the device ran the lit body shader, so the bodies took the
        /// lights. When it is false, the bodies kept Unity's default sprite material and took no light.
        /// </summary>
        void LightsCounted(int peak, int cappedFrames, bool litBodies);
    }
}
