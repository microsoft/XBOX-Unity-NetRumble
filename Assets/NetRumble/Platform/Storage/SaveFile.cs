// Ported from Godot NetRumble game_save_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NetRumble.Platform.Storage
{
    /// <summary>One of the player's saves.</summary>
    public enum SaveFile : byte
    {
        /// <summary>The settings, in <c>profile.json</c>.</summary>
        Profile = 1,

        /// <summary>The newest completed matches, in <c>history.json</c>.</summary>
        History = 2,

        /// <summary>The lifetime counters of the achievements, in <c>stats.json</c>.</summary>
        Stats = 3,

        ProfileMigration = 4,
    }

    /// <summary>The file names of the saves on disk. Every save service uses them.</summary>
    public static class SaveFiles
    {
        /// <summary>The file name of <paramref name="file"/>.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The value names no save.</exception>
        public static string FileName(SaveFile file) => file switch
        {
            SaveFile.Profile => "profile.json",
            SaveFile.History => "history.json",
            SaveFile.Stats => "stats.json",
            SaveFile.ProfileMigration => "profile-migration.json",
            _ => throw new ArgumentOutOfRangeException(nameof(file), file, "The value names no save."),
        };
    }

    public static class ProfileMigrationPayload
    {
        private const string VersionField = "musicDefaultMigrationVersion";
        private const int CurrentVersion = 1;
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        public static bool IsValid(object? value)
        {
            if (value is not IReadOnlyDictionary<string, object?> fields
                || fields.Count != 1
                || !fields.TryGetValue(VersionField, out var rawVersion)
                || !SaveJson.IsInteger(rawVersion)
                || rawVersion is not double version)
            {
                return false;
            }

            return version >= CurrentVersion;
        }

        public static bool IsComplete(ReadOnlySpan<byte> payload)
        {
            string text;

            try
            {
                text = StrictUtf8.GetString(payload);
            }
            catch (DecoderFallbackException)
            {
                return false;
            }

            return SaveJson.TryParse(text, out var value) && IsValid(value);
        }

        public static byte[] Write()
        {
            var builder = new StringBuilder(48);
            builder.Append("{\"").Append(VersionField).Append("\":")
                .Append(CurrentVersion.ToString(CultureInfo.InvariantCulture))
                .Append('}');
            return StrictUtf8.GetBytes(builder.ToString());
        }
    }
}
