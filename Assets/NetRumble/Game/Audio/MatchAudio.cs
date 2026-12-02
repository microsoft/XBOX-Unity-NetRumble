// The audio that a match stage needs: the levels of the mix, and where the sound effects report their counts.
#nullable enable

using System;

namespace NetRumble.Game.Audio
{
    /// <summary>
    /// The audio that a match stage needs: the levels of the mix,
    /// and where the sound effects report how often each sound played.
    /// </summary>
    /// <remarks>
    /// The start-up owns both, so they outlive each stage and each match. Only development builds and the Editor write
    /// audio lines, so elsewhere the evidence is <see cref="NullAudioEvidence"/>.
    /// </remarks>
    public sealed class MatchAudio
    {
        /// <param name="mix">The levels that every sound plays at.</param>
        /// <param name="evidence">Where the sound effects report how often each sound played.</param>
        public MatchAudio(AudioMix mix, IAudioEvidence evidence)
        {
            Mix = mix ?? throw new ArgumentNullException(nameof(mix));
            Evidence = evidence ?? throw new ArgumentNullException(nameof(evidence));
        }

        /// <summary>The levels that every sound plays at.</summary>
        public AudioMix Mix { get; }

        /// <summary>Where the sound effects report how often each sound played.</summary>
        public IAudioEvidence Evidence { get; }
    }
}
