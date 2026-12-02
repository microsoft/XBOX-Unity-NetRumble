// An audio evidence that drops every report: the evidence of a release build.
#nullable enable

namespace NetRumble.Game.Audio
{
    /// <summary>An <see cref="IAudioEvidence"/> that drops every report.</summary>
    public sealed class NullAudioEvidence : IAudioEvidence
    {
        /// <summary>The shared instance. It holds no state.</summary>
        public static NullAudioEvidence Instance { get; } = new NullAudioEvidence();

        private NullAudioEvidence()
        {
        }

        public void CuePlayed(string cue, int played, int stolen)
        {
        }
    }
}
