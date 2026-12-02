// The payload of the save profile.json: Godot NetRumble's settings keys, plus keys for bindings and caption mode.
// Ported from Godot NetRumble player_profile.gd and MonoGame
// NetRumble PlayerProfile.cs.
#nullable enable

using System;
using System.Text;
using NetRumble.Platform.Networking;
using UnityEngine;

namespace NetRumble.Game.Profile
{
    /// <summary>The player's settings as the payload of the save <c>profile.json</c>.</summary>
    /// <remarks>
    /// <para>
    /// The payload is one JSON object with Godot NetRumble's keys, such as <c>masterVolume</c>
    /// and <c>selectedShip</c>, one Unity key, <c>controlBindings</c>, which holds the overrides
    /// of the control bindings as text, and MonoGame NetRumble's key of the caption mode,
    /// <c>voiceChatTranscriptionMode</c>, which holds MonoGame's number of the mode.
    /// </para>
    /// <para>
    /// A key that a payload does not hold keeps its default, and each value goes through the range of its setting,
    /// as Godot reads a profile. A number of the caption mode out of its range goes to the nearest mode,
    /// as MonoGame reads it. A payload that is not a JSON object of this form gives no settings,
    /// and neither does an empty payload or one with only white space.
    /// </para>
    /// </remarks>
    internal static class ProfilePayload
    {
        private const char ByteOrderMark = '\uFEFF';

        private static readonly UTF8Encoding StrictUtf8 =
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        /// <summary>The settings as UTF-8 JSON, with every key.</summary>
        public static byte[] Write(PlayerSettings settings)
        {
            if (settings is null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            return StrictUtf8.GetBytes(JsonUtility.ToJson(Keys.Of(settings)));
        }

        /// <summary>
        /// New settings with the values of <paramref name="payload"/>
        /// over the defaults, or null when the payload is empty or has another form.
        /// </summary>
        public static PlayerSettings? Read(ReadOnlySpan<byte> payload)
        {
            string text;

            try
            {
                text = StrictUtf8.GetString(payload);
            }
            catch (DecoderFallbackException)
            {
                return null;
            }

            if (text.Length > 0 && text[0] == ByteOrderMark)
            {
                text = text.Substring(1);
            }

            // Unity's JsonUtility leaves the object as it is for empty text, so empty text needs its own check.
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            var settings = new PlayerSettings();
            var keys = Keys.Of(settings);

            try
            {
                JsonUtility.FromJsonOverwrite(text, keys);
            }
            catch (ArgumentException)
            {
                return null;
            }

            keys.ApplyTo(settings);
            return settings;
        }

        /// <summary>The keys of the payload, which Unity's JSON reads and writes by their field names.</summary>
        [Serializable]
        private sealed class Keys
        {
            // The names are the keys of the save, so they keep Godot's spelling, and MonoGame's for the caption mode.
            public float masterVolume;
            public float musicVolume;
            public float sfxVolume;
            public float voiceChatVolume;
            public int selectedShip;
            public int selectedColor;
            public bool fullscreen;
            public bool showRosterOverlay;
            public int practiceOpponents;
            public float powerUpFrequency;
            public string controlBindings = string.Empty;
            public int voiceChatTranscriptionMode;

            public static Keys Of(PlayerSettings settings) => new Keys
            {
                masterVolume = settings.MasterVolume,
                musicVolume = settings.MusicVolume,
                sfxVolume = settings.EffectsVolume,
                voiceChatVolume = settings.VoiceChatVolume,
                selectedShip = settings.ShipStyle,
                selectedColor = settings.ShipColour,
                fullscreen = settings.Fullscreen,
                showRosterOverlay = settings.ShowRosterOverlay,
                practiceOpponents = settings.PracticeOpponents,
                powerUpFrequency = settings.PowerUpFrequency,
                controlBindings = settings.ControlBindings,
                voiceChatTranscriptionMode = (int)settings.CaptionMode,
            };

            public void ApplyTo(PlayerSettings settings)
            {
                settings.SetMasterVolume(masterVolume);
                settings.SetMusicVolume(musicVolume);
                settings.SetEffectsVolume(sfxVolume);
                settings.SetVoiceChatVolume(voiceChatVolume);
                settings.SetShipStyle(selectedShip);
                settings.SetShipColour(selectedColor);
                settings.SetFullscreen(fullscreen);
                settings.SetShowRosterOverlay(showRosterOverlay);
                settings.SetPracticeOpponents(practiceOpponents);
                settings.SetPowerUpFrequency(powerUpFrequency);
                settings.SetControlBindings(controlBindings);
                settings.SetCaptionMode(
                    (CaptionMode)Math.Clamp(
                        voiceChatTranscriptionMode,
                        (int)CaptionMode.PlatformSetting,
                        (int)CaptionMode.Off));
            }
        }
    }
}
