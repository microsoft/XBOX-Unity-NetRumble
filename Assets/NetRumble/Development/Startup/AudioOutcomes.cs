// DEVELOPMENT ONLY. Writes the audio lines of development builds: whether audio runs, the mix levels, and sound counts.
#nullable enable

using System;
using NetRumble.Game.Audio;
using NetRumble.Startup;

namespace NetRumble.Development.Startup
{
    /// <summary>
    /// DEVELOPMENT ONLY. Writes the audio lines of development builds and the Editor: whether Unity's audio runs, the
    /// levels of the mix, and how often each sound played. Nobody listens to a test run, so a log reader judges
    /// the sound from these lines.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The lines go through <see cref="OutcomeLog"/>, as the other outcome lines do, and hold names and counts only.
    /// A release build writes none of them: its sound effects report to <see cref="NullAudioEvidence"/>.
    /// The line of Unity's output comes from <see cref="AudioOutputOutcomes"/>,
    /// which also writes each change of the output, in every build.
    /// </para>
    /// <para>
    /// The sound effects only count, with no allocation in a frame. They report their counts at the end of
    /// each match and when their stage goes, and this class writes one line for each sound that played.
    /// </para>
    /// </remarks>
    internal sealed class AudioOutcomes : IAudioEvidence, IDisposable
    {
        private const string Area = AudioOutputOutcomes.Area;

        private readonly AudioMix _mix;

        /// <param name="mix">The levels of the sound. Each change of a level writes a line.</param>
        public AudioOutcomes(AudioMix mix)
        {
            _mix = mix ?? throw new ArgumentNullException(nameof(mix));
            _mix.Changed += WriteMix;
        }

        /// <summary>
        /// Writes the line of Unity's audio and the first line of the levels. Call it once, at the start.
        /// </summary>
        public void WriteStart()
        {
            AudioOutputOutcomes.WriteStart(SoundEffects.VoiceCount);
            WriteMix();
        }

        public void CuePlayed(string cue, int played, int stolen)
            => OutcomeLog.Write(
                Area,
                "cue",
                "played",
                OutcomeFact.Name("name", cue),
                OutcomeFact.Count("count", played),
                OutcomeFact.Count("stolen", stolen));

        public void Dispose() => _mix.Changed -= WriteMix;

        /// <summary>The levels as whole percents.</summary>
        private void WriteMix()
            => OutcomeLog.Write(
                Area,
                "mix",
                "set",
                Percent("master", AudioBus.Master),
                Percent("music", AudioBus.Music),
                Percent("effects", AudioBus.Effects));

        private OutcomeFact Percent(string key, AudioBus bus)
            => OutcomeFact.Count(key, (int)MathF.Round(_mix.Level(bus) * 100.0f));
    }
}
