// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Game/Audio/AudioManager.cs at ff49202 (MIT).
// Ported from Godot NetRumble audio_manager.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core;
using NetRumble.Game.Content;
using NetRumble.Game.Fx;
using NetRumble.Game.Gameplay;
using UnityEngine;
using CoreVector2 = System.Numerics.Vector2;
using Random = System.Random;

namespace NetRumble.Game.Audio
{
    /// <summary>
    /// A fixed pool of one-shot voices for the gameplay sounds: MonoGame's
    /// <c>AudioManager</c> without the music.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>No music.</b> <see cref="GameMusic"/> plays the music, from the boot to the end of the game.
    /// </para>
    /// <para>
    /// <b>Positional sounds are 2D voices.</b> The distance falloff and the pan come from
    /// the view centre, as Godot's <c>AudioStreamPlayer2D</c> does with its default
    /// settings, so the position of Unity's audio listener does not matter.
    /// </para>
    /// <para>
    /// <b>24 voices.</b> When every voice plays, the next sound takes a voice in turn, so a
    /// burst of explosions never drops the newest sound. Godot made a new player for each
    /// positional sound, with no limit.
    /// </para>
    /// <para>
    /// <b>The levels of the mix.</b> Each sound plays at its own volume times the effects level and the
    /// master level of the <see cref="AudioMix"/>. A change of a level reaches the sounds that play at
    /// once, as a change of a Godot bus does.
    /// </para>
    /// <para>
    /// <b>Counts.</b> The sound effects count each play of each sound, and each play that took a busy
    /// voice. <see cref="ReportCounts"/> hands the counts to the evidence of a run, and starts again
    /// from zero. Counting allocates nothing.
    /// </para>
    /// </remarks>
    public sealed class SoundEffects : IDisposable
    {
        /// <summary>The number of voices: as many sounds as can play at once.</summary>
        public const int VoiceCount = 24;

        /// <summary><c>AudioStreamPlayer2D.max_distance</c> at its Godot default. A farther sound is silent.</summary>
        private const float MaxDistance = 2000.0f;

        /// <summary><c>AudioStreamPlayer2D.attenuation</c> at its Godot default: a linear falloff.</summary>
        private const float Attenuation = 1.0f;

        /// <summary>A sound at the edge of the design view pans fully to that side.</summary>
        private const float PanHalfWidth = DesignView.Width * 0.5f;

        private readonly AudioSource[] _voices = new AudioSource[VoiceCount];
        private readonly float[] _voiceVolumes = new float[VoiceCount];
        private readonly SoundCue[][] _cuesByEvent;
        private readonly CueCounts _counts;
        private readonly AudioMix _mix;
        private readonly GameObject _host;
        private readonly Random _random;
        private int _nextVoice;
        private CoreVector2 _listener;

        /// <param name="mix">The levels that every sound plays at.</param>
        public SoundEffects(GameContent content, Transform parent, Random random, AudioMix mix)
        {
            _random = random ?? throw new ArgumentNullException(nameof(random));
            _mix = mix ?? throw new ArgumentNullException(nameof(mix));
            _cuesByEvent = ResolveEventCues(content);
            _counts = new CueCounts(EveryCue(_cuesByEvent));

            _host = new GameObject("Sound Effects");
            _host.transform.SetParent(parent, false);

            for (var i = 0; i < _voices.Length; i++)
            {
                var voice = _host.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.loop = false;
                voice.spatialBlend = 0.0f;
                _voices[i] = voice;
            }

            // Unity plays nothing without a listener. The voices are 2D, so its place does
            // not matter, and a scene camera's listener serves as well.
            if (UnityEngine.Object.FindAnyObjectByType<AudioListener>() == null)
            {
                _host.AddComponent<AudioListener>();
            }

            _mix.Changed += ApplyGain;
        }

        /// <summary>Where positional sounds are heard from: the view centre, set once a frame.</summary>
        public void SetListener(CoreVector2 position) => _listener = position;

        /// <summary>Plays the sounds of an event at its position.</summary>
        public void PlayEvent(GameplayEventType eventType, CoreVector2 position)
        {
            var index = (int)eventType;

            if (index < 0 || index >= _cuesByEvent.Length)
            {
                return;
            }

            var cues = _cuesByEvent[index];

            for (var i = 0; i < cues.Length; i++)
            {
                PlayAt(cues[i], position);
            }
        }

        /// <summary>Plays a sound with the distance falloff and the pan of its position.</summary>
        public void PlayAt(SoundCue cue, CoreVector2 position)
        {
            var distance = CoreVector2.Distance(position, _listener);
            var falloff = MathF.Pow(Math.Clamp(1.0f - (distance / MaxDistance), 0.0f, 1.0f), Attenuation);

            if (falloff <= 0.0f)
            {
                return;
            }

            var pan = Math.Clamp((position.X - _listener.X) / PanHalfWidth, -1.0f, 1.0f);
            Play(cue, falloff, pan);
        }

        /// <summary>Plays a sound at a level from 0 to 1 and a pan from -1 (left) to 1 (right).</summary>
        public void Play(SoundCue cue, float volume, float pan)
        {
            var clip = cue.ClipAt(cue.ClipCount == 1 ? 0 : _random.Next(cue.ClipCount));
            var pitch = 1.0f;

            if (cue.RandomPitch > 1.0f)
            {
                // Godot's AudioStreamRandomizer takes the pitch scale evenly from
                // [1 / random_pitch, random_pitch]. Unity's pitch is the same kind of rate
                // scale. MonoGame drew an even exponent, for its octave pitch.
                var lowest = 1.0f / cue.RandomPitch;
                pitch = lowest + ((float)_random.NextDouble() * (cue.RandomPitch - lowest));
            }

            var index = AcquireVoice(out var tookBusyVoice);
            var voice = _voices[index];
            voice.Stop();
            voice.clip = clip;
            _voiceVolumes[index] = Mathf.Clamp01(volume);
            voice.volume = _voiceVolumes[index] * _mix.Gain(AudioBus.Effects);
            voice.panStereo = Mathf.Clamp(pan, -1.0f, 1.0f);
            voice.pitch = pitch;
            voice.Play();
            _counts.Count(cue, tookBusyVoice);
        }

        /// <summary>Reports how often each sound played since the last report, then counts again from zero.</summary>
        public void ReportCounts(IAudioEvidence evidence) => _counts.Report(evidence);

        /// <summary>Silences every voice.</summary>
        public void StopAll()
        {
            foreach (var voice in _voices)
            {
                if (voice != null)
                {
                    voice.Stop();
                }
            }
        }

        public void Dispose()
        {
            _mix.Changed -= ApplyGain;
            StopAll();

            if (_host != null)
            {
                UnityEngine.Object.Destroy(_host);
            }
        }

        private static SoundCue[][] ResolveEventCues(GameContent content)
        {
            var cues = new SoundCue[EffectLibrary.EventTypeCount][];

            for (var i = 0; i < cues.Length; i++)
            {
                var keys = EffectLibrary.SoundKeysFor((GameplayEventType)i);
                cues[i] = new SoundCue[keys.Count];

                for (var k = 0; k < keys.Count; k++)
                {
                    cues[i][k] = content.GetSound(keys[k]);
                }
            }

            return cues;
        }

        /// <summary>Every sound that an event plays, for the counts.</summary>
        private static IEnumerable<SoundCue> EveryCue(SoundCue[][] cuesByEvent)
        {
            foreach (var cues in cuesByEvent)
            {
                foreach (var cue in cues)
                {
                    yield return cue;
                }
            }
        }

        /// <summary>Gives each sound that plays the gain of the mix, after a level changed.</summary>
        private void ApplyGain()
        {
            var gain = _mix.Gain(AudioBus.Effects);

            for (var i = 0; i < _voices.Length; i++)
            {
                var voice = _voices[i];

                if (voice != null && voice.isPlaying)
                {
                    voice.volume = _voiceVolumes[i] * gain;
                }
            }
        }

        /// <summary>
        /// The index of the first idle voice, or of the next voice in turn when all of them play. Then
        /// <paramref name="tookBusyVoice"/> is true.
        /// </summary>
        private int AcquireVoice(out bool tookBusyVoice)
        {
            for (var i = 0; i < _voices.Length; i++)
            {
                if (!_voices[i].isPlaying)
                {
                    tookBusyVoice = false;
                    return i;
                }
            }

            var stolen = _nextVoice;
            _nextVoice = (_nextVoice + 1) % _voices.Length;
            tookBusyVoice = true;
            return stolen;
        }
    }
}
