// The achievement counters as the payload of the save stats.json: Godot NetRumble's keys.
// Ported from Godot NetRumble achievement_tracker.gd.
#nullable enable

using System;
using System.Text;
using UnityEngine;

namespace NetRumble.Game.Profile
{
    /// <summary>The achievement counters as the payload of the save <c>stats.json</c>.</summary>
    /// <remarks>
    /// <para>
    /// The payload is one JSON object with Godot NetRumble's 9 keys, such as <c>matches_completed</c>
    /// and <c>weapons_fired</c>, each with a whole number. The XBOX saves check this form
    /// before a read gives the payload to the game (<c>SavePayloads</c> of the XBOX adapter).
    /// </para>
    /// <para>
    /// A key that a payload does not hold is 0, as Godot reads it.
    /// A payload that is not a JSON object gives no counters. The tracker keeps no negative
    /// count and no bit outside its enumeration (<see cref="AchievementTracker.Load"/>).
    /// </para>
    /// </remarks>
    internal static class StatsPayload
    {
        private const char ByteOrderMark = '\uFEFF';

        private static readonly UTF8Encoding StrictUtf8 =
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        /// <summary>The counters as UTF-8 JSON, with every key.</summary>
        public static byte[] Write(AchievementCounters counters)
            => StrictUtf8.GetBytes(JsonUtility.ToJson(Keys.Of(counters)));

        /// <summary>The counters of <paramref name="payload"/>, or null when the payload has another form.</summary>
        public static AchievementCounters? Read(ReadOnlySpan<byte> payload)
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

            var keys = new Keys();

            try
            {
                JsonUtility.FromJsonOverwrite(text, keys);
            }
            catch (ArgumentException)
            {
                return null;
            }

            return keys.ToCounters();
        }

        /// <summary>The keys of the payload, which Unity's JSON reads and writes by their field names.</summary>
        [Serializable]
        private sealed class Keys
        {
            // The names are the keys of the save, so they keep Godot's spelling.
            public long matches_completed;
            public long wins;
            public long flawless_wins;
            public long kills;
            public long deaths;
            public long asteroids_destroyed;
            public long weapons_fired;
            public long buffs_collected;
            public long modes_completed;

            public static Keys Of(AchievementCounters counters) => new Keys
            {
                matches_completed = counters.MatchesCompleted,
                wins = counters.Wins,
                flawless_wins = counters.FlawlessWins,
                kills = counters.Kills,
                deaths = counters.Deaths,
                asteroids_destroyed = counters.AsteroidsDestroyed,
                weapons_fired = counters.WeaponsFired,
                buffs_collected = counters.BuffsCollected,
                modes_completed = counters.ModesCompleted,
            };

            public AchievementCounters ToCounters() => new AchievementCounters
            {
                MatchesCompleted = matches_completed,
                Wins = wins,
                FlawlessWins = flawless_wins,
                Kills = kills,
                Deaths = deaths,
                AsteroidsDestroyed = asteroids_destroyed,
                WeaponsFired = weapons_fired,
                BuffsCollected = buffs_collected,
                ModesCompleted = modes_completed,
            };
        }
    }
}
