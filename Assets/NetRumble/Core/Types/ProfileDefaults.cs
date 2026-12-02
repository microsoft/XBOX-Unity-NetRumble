// The settings that a new player profile starts with.
// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Types/NRConst.cs at ff49202 (MIT).
// Ported from Godot NetRumble player_profile.gd, and from MonoGame
// NetRumble PlayerProfile.cs.
#nullable enable

using NetRumble.Platform.Networking;

namespace NetRumble.Core
{
    /// <summary>
    /// The settings that a new player profile starts with.
    /// </summary>
    public static class ProfileDefaults
    {
        /// <summary>The Power-Up Frequency setting a new profile starts with.</summary>
        public const float DefaultPowerUpFrequency = 0.9f;

        /// <summary>The practice opponents a new profile starts with.</summary>
        public const int DefaultPracticeBots = 2;

        /// <summary>The music volume a new profile starts with, from 0 to 1 (Godot player_profile.gd:7).</summary>
        public const float DefaultMusicVolume = 0.25f;

        /// <summary>The master volume a new profile starts with, from 0 to 1.</summary>
        public const float DefaultMasterVolume = 1.0f;

        /// <summary>The volume of the sound effects that a new profile starts with, from 0 to 1.</summary>
        public const float DefaultEffectsVolume = 1.0f;

        /// <summary>The volume of the voice chat that a new profile starts with, from 0 to 1.</summary>
        public const float DefaultVoiceChatVolume = 1.0f;

        /// <summary>The ship style that a new profile starts with.</summary>
        public const int DefaultShipStyle = 0;

        /// <summary>The ship colour that a new profile starts with, as an index into the palette.</summary>
        public const int DefaultShipColour = 0;

        /// <summary>Whether a new profile plays in full screen: yes.</summary>
        public const bool DefaultFullscreen = true;

        /// <summary>Whether a new profile shows the roster over a match: yes.</summary>
        public const bool DefaultShowRosterOverlay = true;

        /// <summary>
        /// The captions of voice chat that a new profile asks for: the player's speech-to-text
        /// setting of the platform, as in MonoGame NetRumble. Godot NetRumble has no captions.
        /// </summary>
        public const CaptionMode DefaultCaptionMode = CaptionMode.PlatformSetting;
    }
}
