// The game's music: one track that loops on the music level from the boot to the end of the game.
// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Game/Audio/AudioManager.cs at ff49202 (MIT):
// PlayMusic (269-276), EffectiveMusic (312) and ApplyVolumes (350).
#nullable enable

using System;
using UnityEngine;

namespace NetRumble.Game.Audio
{
    /// <summary>
    /// Plays the music track in a loop, at the gain of the music level under the master level.
    /// </summary>
    /// <remarks>
    /// <para>
    /// MonoGame starts the music once at the boot, after it loads the profile, so the first note
    /// plays at the saved level (NetRumbleGame.cs:251). The first play here waits for
    /// <c>Start</c>, after the boot applies the saved levels in the same frame. A change of a
    /// level changes the volume of the music that plays (AudioManager.cs:350).
    /// </para>
    /// <para>
    /// The music is not spatial. A stop of every sound stops the music too, and
    /// <see cref="Play"/> starts it again from the beginning, as MonoGame does at a resume
    /// (LifecycleCoordinator.cs:256).
    /// </para>
    /// </remarks>
    public sealed class GameMusic : MonoBehaviour
    {
        private AudioMix? _mix;
        private AudioSource? _source;

        /// <summary>Makes the music under <paramref name="parent"/>. It starts to play at its first frame.</summary>
        /// <param name="parent">The object that owns the music. The music goes when it goes.</param>
        /// <param name="mix">The game's audio levels.</param>
        /// <param name="clip">The music track.</param>
        public static GameMusic Create(Transform parent, AudioMix mix, AudioClip clip)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            if (mix == null)
            {
                throw new ArgumentNullException(nameof(mix));
            }

            if (clip == null)
            {
                throw new ArgumentNullException(nameof(clip));
            }

            var host = new GameObject("Music");
            host.transform.SetParent(parent, false);

            var source = host.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = true;
            source.spatialBlend = 0f;
            source.clip = clip;

            var music = host.AddComponent<GameMusic>();
            music._mix = mix;
            music._source = source;
            mix.Changed += music.ApplyGain;
            return music;
        }

        /// <summary>Starts the music from the beginning, at the gain of the music level.</summary>
        public void Play()
        {
            if (_source == null)
            {
                return;
            }

            ApplyGain();
            _source.Play();
        }

        private void Start() => Play();

        private void OnDestroy()
        {
            if (_mix != null)
            {
                _mix.Changed -= ApplyGain;
            }
        }

        private void ApplyGain()
        {
            if (_source != null && _mix != null)
            {
                _source.volume = _mix.Gain(AudioBus.Music);
            }
        }
    }
}
