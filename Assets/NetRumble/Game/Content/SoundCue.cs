// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Game/Content/AssetRegistry.cs at ff49202 (MIT).
#nullable enable

using System;
using UnityEngine;

namespace NetRumble.Game.Content
{
    /// <summary>
    /// One sound: a single clip, or a randomised set like Godot's <c>AudioStreamRandomizer</c>.
    /// </summary>
    public sealed class SoundCue
    {
        private readonly AudioClip[] _clips;

        /// <param name="key">The content key of the sound, such as LaserFire. Reports name the sound by it.</param>
        /// <param name="clips">The clips to pick from, with equal weight.</param>
        /// <param name="randomPitch">
        /// Godot's <c>random_pitch</c>: each play takes a pitch scale from
        /// <c>[1 / randomPitch, randomPitch]</c>. A value of 1 means no change.
        /// </param>
        public SoundCue(string key, AudioClip[] clips, float randomPitch)
        {
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentException("A sound needs its content key.", nameof(key));
            }

            if (clips is null || clips.Length == 0)
            {
                throw new ArgumentException("A sound needs at least one clip.", nameof(clips));
            }

            Key = key;
            _clips = (AudioClip[])clips.Clone();
            RandomPitch = Math.Max(randomPitch, 1.0f);
        }

        /// <summary>The content key of the sound, such as LaserFire.</summary>
        public string Key { get; }

        public int ClipCount => _clips.Length;

        public float RandomPitch { get; }

        public AudioClip ClipAt(int index) => _clips[index];
    }
}
