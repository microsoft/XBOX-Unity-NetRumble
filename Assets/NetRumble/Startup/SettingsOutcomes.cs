// Writes the line of the player's settings: the option values at each load and at each change, in every build.
#nullable enable

using System;
using NetRumble.Game.Profile;
using NetRumble.Platform.Networking;

namespace NetRumble.Startup
{
    /// <summary>
    /// Writes the outcome line of the player's settings through <see cref="OutcomeLog"/> each time the settings change:
    /// at each load of the player's saved settings, and at each change of a value.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The line holds the values of the options: the volumes as whole percents, as the options show them,
    /// the power-up frequency as a whole percent with the same rounding, the roster over a match and Fullscreen as
    /// <c>on</c> or <c>off</c>, and the captions of the voice chat as <c>platform</c>, <c>on</c> or <c>off</c>.
    /// It holds no other value. A change of a value that the line does not hold, such as the ship of the
    /// Practice lobby or a binding of the controls, writes the line too, with the same values. A release build
    /// writes no audio line, so this line lets a run show from the log that the options stay after a restart.
    /// </para>
    /// <para>
    /// Every build writes it, also a release build, and only at a change of the settings, never in a frame.
    /// Follow the settings before their first load and after <c>SettingsEffects</c>, so that the line comes
    /// after the game applied the values.
    /// </para>
    /// </remarks>
    internal static class SettingsOutcomes
    {
        private const string Area = "settings";
        private const string On = "on";
        private const string Off = "off";
        private const string PlatformSetting = "platform";

        /// <summary>Writes the line of the settings each time <paramref name="settings"/> change.</summary>
        /// <exception cref="ArgumentNullException"><paramref name="settings"/> is null.</exception>
        public static void Follow(PlayerSettings settings)
        {
            if (settings is null)
            {
                throw new ArgumentNullException(nameof(settings));
            }

            settings.Changed += () => Write(settings);
        }

        public static void MusicDefaultMigrated(float oldLevel, float newLevel)
            => OutcomeLog.Write(Area, "music", "migrated", Percent("old", oldLevel), Percent("new", newLevel));

        private static void Write(PlayerSettings settings)
            => OutcomeLog.Write(
                Area,
                "values",
                "applied",
                Percent("master", settings.MasterVolume),
                Percent("music", settings.MusicVolume),
                Percent("effects", settings.EffectsVolume),
                Percent("voice-chat", settings.VoiceChatVolume),
                Percent("power-up", settings.PowerUpFrequency),
                Switch("roster", settings.ShowRosterOverlay),
                Switch("fullscreen", settings.Fullscreen),
                OutcomeFact.Word("captions", CaptionWord(settings.CaptionMode)));

        private static OutcomeFact Percent(string key, float level) => OutcomeFact.Count(key, LevelPercent.Of(level));

        private static OutcomeFact Switch(string key, bool on) => OutcomeFact.Word(key, on ? On : Off);

        private static string CaptionWord(CaptionMode mode) => mode switch
        {
            CaptionMode.On => On,
            CaptionMode.Off => Off,
            _ => PlatformSetting,
        };
    }
}
