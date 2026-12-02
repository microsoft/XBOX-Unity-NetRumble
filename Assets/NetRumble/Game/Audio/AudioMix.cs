// The volume levels of the game's sound, and the gain of each sound: the effects and the music under the master level.
// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Game/Audio/AudioManager.cs at ff49202 (MIT).
// Ported from Godot NetRumble audio_manager.gd, default_bus_layout.tres
// and player_profile.gd.
#nullable enable

using System;
using NetRumble.Core;

namespace NetRumble.Game.Audio
{
    /// <summary>
    /// The volume levels of the game's sound, and the gain that each sound plays at.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A new mix starts with the levels of a new profile. The mix never sets Unity's audio listener, so a mute or a
    /// pause of the whole game through the listener, such as while the game is constrained, keeps the levels, and a
    /// level that changes meanwhile is not lost.
    /// </para>
    /// </remarks>
    public sealed class AudioMix : IAudioLevels
    {
        private float _master = ProfileDefaults.DefaultMasterVolume;
        private float _music = ProfileDefaults.DefaultMusicVolume;
        private float _effects = ProfileDefaults.DefaultEffectsVolume;

        /// <summary>A level changed. The sounds that play take the new gain.</summary>
        public event Action? Changed;

        public float Level(AudioBus bus) => bus switch
        {
            AudioBus.Master => _master,
            AudioBus.Music => _music,
            AudioBus.Effects => _effects,
            _ => throw new ArgumentOutOfRangeException(nameof(bus), bus, "The mix has no such level."),
        };

        public void SetLevel(AudioBus bus, float level)
        {
            var value = float.IsNaN(level) ? 0f : Math.Clamp(level, 0f, 1f);

            if (value == Level(bus))
            {
                return;
            }

            switch (bus)
            {
                case AudioBus.Master:
                    _master = value;
                    break;
                case AudioBus.Music:
                    _music = value;
                    break;
                case AudioBus.Effects:
                    _effects = value;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(bus), bus, "The mix has no such level.");
            }

            Changed?.Invoke();
        }

        public static float Loudness(float level)
        {
            var value = float.IsNaN(level) ? 0f : Math.Clamp(level, 0f, 1f);
            return value * value;
        }

        public float Gain(AudioBus bus) => bus == AudioBus.Master
            ? Loudness(_master)
            : Loudness(Level(bus)) * Loudness(_master);
    }
}
