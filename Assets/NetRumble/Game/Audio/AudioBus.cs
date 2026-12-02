// The three volume levels of the game's sound: the master level, and the music and the effects under it.
// Ported from Godot NetRumble default_bus_layout.tres and audio_manager.gd.
#nullable enable

namespace NetRumble.Game.Audio
{
    /// <summary>
    /// The three volume levels of the game's sound. The music and the effects each play under the master level, as
    /// Godot's Music and SFX buses send to its Master bus.
    /// </summary>
    public enum AudioBus : byte
    {
        /// <summary>The level of every sound.</summary>
        Master,

        /// <summary>The level of the music, under the master level.</summary>
        Music,

        /// <summary>The level of the sound effects, under the master level.</summary>
        Effects,
    }
}
