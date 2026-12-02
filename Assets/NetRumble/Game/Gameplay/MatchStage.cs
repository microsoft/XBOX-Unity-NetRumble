#nullable enable

using System;
using NetRumble.Game.Audio;
using NetRumble.Game.Content;
using UnityEngine;
using Random = System.Random;

namespace NetRumble.Game.Gameplay
{
    /// <summary>
    /// The parts of the presentation that outlive one match: the content, the sound voices,
    /// and the parent of each match's objects.
    /// </summary>
    /// <remarks>
    /// <para>
    /// MonoGame passed its audio manager and asset registry into each match for the same
    /// reason: they outlive any single match.
    /// </para>
    /// <para>
    /// The sound effects play at the levels of the mix, and they report how often each sound
    /// played to the evidence of the run: at the end of each match, and at the end of the stage.
    /// </para>
    /// </remarks>
    public sealed class MatchStage : IDisposable
    {
        private readonly IAudioEvidence _audioEvidence;

        private MatchStage(
            Transform root,
            GameContent content,
            SoundEffects sounds,
            Random random,
            IAudioEvidence audioEvidence)
        {
            Root = root;
            Content = content;
            Sounds = sounds;
            Random = random;
            _audioEvidence = audioEvidence;
        }

        /// <summary>The parent of the sound voices and of each match's objects.</summary>
        public Transform Root { get; }

        public GameContent Content { get; }

        public SoundEffects Sounds { get; }

        /// <summary>The random source of the effects. The simulation has its own.</summary>
        internal Random Random { get; }

        /// <summary>Loads the content, and makes the sound voices under <paramref name="root"/>.</summary>
        /// <param name="randomSeed">The seed of the effects' random source: particles, sounds, barrier caps.</param>
        /// <param name="audio">The levels that the sound effects play at,
        /// and where they report how often each sound played.</param>
        /// <exception cref="InvalidOperationException">Content is missing or wrongly imported.</exception>
        public static MatchStage Create(Transform root, int randomSeed, MatchAudio audio)
        {
            if (root == null)
            {
                throw new ArgumentNullException(nameof(root));
            }

            if (audio is null)
            {
                throw new ArgumentNullException(nameof(audio));
            }

            var content = GameContent.Load();
            var random = new Random(randomSeed);
            return new MatchStage(
                root,
                content,
                new SoundEffects(content, root, random, audio.Mix),
                random,
                audio.Evidence);
        }

        /// <summary>Reports how often each sound played since the last report. A match calls it when it ends.</summary>
        public void ReportSoundCounts() => Sounds.ReportCounts(_audioEvidence);

        public void Dispose()
        {
            ReportSoundCounts();
            Sounds.Dispose();
            Content.Dispose();
        }
    }
}
