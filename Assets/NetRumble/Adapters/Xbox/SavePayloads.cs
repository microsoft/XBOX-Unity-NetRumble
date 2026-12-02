// Checks each save's payload with Godot NetRumble's save rules, before a read gives it and before a write keeps it.
// The rules follow Godot NetRumble game_save_service.gd.
#nullable enable

using System.Collections.Generic;
using NetRumble.Platform.Storage;

namespace NetRumble.Adapters.Xbox
{
    /// <summary>The rules for the payload of each save: the same rules as in Godot NetRumble.</summary>
    /// <remarks>
    /// <para>
    /// The rules check the shape and the types of a payload, which <see cref="SaveJson"/> has
    /// read. The profile holds only known settings, each with its type: Godot's settings, the
    /// setting that NetRumble for Unity adds, the overrides of the control bindings as text, and
    /// MonoGame NetRumble's caption mode as a whole number. The history is a list of matches, each
    /// with its fields. The statistics hold only known counters, each a whole number of zero or more.
    /// </para>
    /// <para>
    /// The rules do not check the ranges of the settings, such as a volume. The game code that
    /// applies a profile checks them.
    /// </para>
    /// </remarks>
    internal static class SavePayloads
    {
        /// <summary>True when <paramref name="value"/> is a valid payload of <paramref name="file"/>.</summary>
        public static bool IsValid(SaveFile file, object? value) => file switch
        {
            SaveFile.Profile => IsProfile(value),
            SaveFile.History => IsHistory(value),
            SaveFile.Stats => IsStats(value),
            SaveFile.ProfileMigration => ProfileMigrationPayload.IsValid(value),
            _ => false,
        };

        /// <summary>
        /// The settings: each name is a known setting, with a number,
        /// a whole number, a bool or, for the control bindings, text.
        /// </summary>
        private static bool IsProfile(object? value)
        {
            if (value is not IReadOnlyDictionary<string, object?> settings)
            {
                return false;
            }

            foreach (var setting in settings)
            {
                var valid = setting.Key switch
                {
                    "masterVolume" or "musicVolume" or "sfxVolume" or "voiceChatVolume" or "powerUpFrequency"
                        => SaveJson.IsNumber(setting.Value),
                    "selectedShip" or "selectedColor" or "practiceOpponents" or "voiceChatTranscriptionMode"
                        => SaveJson.IsInteger(setting.Value),
                    "fullscreen" or "showRosterOverlay" => setting.Value is bool,
                    "controlBindings" => setting.Value is string,
                    _ => false,
                };

                if (!valid)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// The matches: a list of objects, each with a date and a game mode as text,
        /// and a score, a placement and a player count as whole numbers.
        /// </summary>
        private static bool IsHistory(object? value)
        {
            if (value is not IReadOnlyList<object?> matches)
            {
                return false;
            }

            foreach (var match in matches)
            {
                if (match is not IReadOnlyDictionary<string, object?> fields)
                {
                    return false;
                }

                if (Field(fields, "date") is not string || Field(fields, "game_mode") is not string)
                {
                    return false;
                }

                if (!SaveJson.IsInteger(Field(fields, "score"))
                    || !SaveJson.IsInteger(Field(fields, "placement"))
                    || !SaveJson.IsInteger(Field(fields, "player_count")))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>The counters: each name is a known counter, with a whole number of zero or more.</summary>
        private static bool IsStats(object? value)
        {
            if (value is not IReadOnlyDictionary<string, object?> counters)
            {
                return false;
            }

            foreach (var counter in counters)
            {
                if (!IsCounter(counter.Key) || !SaveJson.IsInteger(counter.Value))
                {
                    return false;
                }

                if (counter.Value is double count && count < 0)
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsCounter(string name) => name switch
        {
            "matches_completed" or "wins" or "flawless_wins" or "kills" or "deaths" or "asteroids_destroyed"
                or "weapons_fired" or "buffs_collected" or "modes_completed" => true,
            _ => false,
        };

        private static object? Field(IReadOnlyDictionary<string, object?> fields, string name)
            => fields.TryGetValue(name, out var value) ? value : null;
    }
}
