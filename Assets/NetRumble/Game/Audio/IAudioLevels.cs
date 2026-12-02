// The volume levels that the options read and set: the master level, the music and the effects, each from 0 to 1.
// Ported from Godot NetRumble audio_manager.gd.
#nullable enable

namespace NetRumble.Game.Audio
{
    /// <summary>
    /// The volume levels that the options read and set: the master level, the music and the effects, each from 0 to 1.
    /// </summary>
    public interface IAudioLevels
    {
        /// <summary>The level of <paramref name="bus"/>, from 0 to 1.</summary>
        float Level(AudioBus bus);

        /// <summary>
        /// Sets the level of <paramref name="bus"/>. A value under 0 counts as 0, a value over 1 counts as 1,
        /// and a value that is not a number counts as 0. The sounds that play take the new level at once.
        /// </summary>
        void SetLevel(AudioBus bus, float level);
    }
}
