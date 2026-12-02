// How often each sound played, and took a busy voice, since the last report.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Game.Content;

namespace NetRumble.Game.Audio
{
    /// <summary>
    /// How often each sound played, and how often it took a voice that still played another sound, since the last
    /// report.
    /// </summary>
    /// <remarks>
    /// The counters are made once, for a fixed set of sounds, so a count allocates nothing. A sound that is not in the
    /// set is not counted.
    /// </remarks>
    internal sealed class CueCounts
    {
        private readonly SoundCue[] _cues;
        private readonly int[] _played;
        private readonly int[] _stolen;

        /// <param name="cues">The sounds to count. A sound that appears twice is counted once.</param>
        public CueCounts(IEnumerable<SoundCue> cues)
        {
            if (cues is null)
            {
                throw new ArgumentNullException(nameof(cues));
            }

            var distinct = new List<SoundCue>();

            foreach (var cue in cues)
            {
                if (cue != null && !distinct.Contains(cue))
                {
                    distinct.Add(cue);
                }
            }

            _cues = distinct.ToArray();
            _played = new int[_cues.Length];
            _stolen = new int[_cues.Length];
        }

        /// <summary>
        /// Counts one play of <paramref name="cue"/>,
        /// which took a busy voice when <paramref name="tookBusyVoice"/> is true.
        /// </summary>
        public void Count(SoundCue cue, bool tookBusyVoice)
        {
            var index = Array.IndexOf(_cues, cue);

            if (index < 0)
            {
                return;
            }

            _played[index]++;

            if (tookBusyVoice)
            {
                _stolen[index]++;
            }
        }

        /// <summary>Reports each sound that played since the last report, then counts again from zero.</summary>
        public void Report(IAudioEvidence evidence)
        {
            if (evidence is null)
            {
                throw new ArgumentNullException(nameof(evidence));
            }

            for (var index = 0; index < _cues.Length; index++)
            {
                if (_played[index] == 0)
                {
                    continue;
                }

                evidence.CuePlayed(_cues[index].Key, _played[index], _stolen[index]);
                _played[index] = 0;
                _stolen[index] = 0;
            }
        }
    }
}
