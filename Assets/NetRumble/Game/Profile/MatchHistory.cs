// The player's match history: the newest completed matches, newest first, and the JSON of its save.
// Ported from Godot NetRumble services.gd and game_save_service.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NetRumble.Platform.Storage;

namespace NetRumble.Game.Profile
{
    /// <summary>The player's match history: at most <see cref="Limit"/> completed matches, newest first.</summary>
    /// <remarks>
    /// <para>
    /// Its save, <c>history.json</c>, keeps Godot NetRumble's format: a JSON list with one object for each match, with
    /// the text fields <c>date</c> and <c>game_mode</c>, and the whole numbers <c>score</c>, <c>placement</c> and
    /// <c>player_count</c>. The XBOX saves check a payload with the same rules before a read gives it to the game and
    /// before a write keeps it.
    /// </para>
    /// <para>
    /// A new match goes to the top, and the oldest match goes when the history holds more than <see cref="Limit"/>.
    /// </para>
    /// </remarks>
    public sealed class MatchHistory
    {
        /// <summary>The most matches that the history keeps.</summary>
        public const int Limit = 50;

        private const string DateField = "date";
        private const string GameModeField = "game_mode";
        private const string PlacementField = "placement";
        private const string PlayerCountField = "player_count";
        private const string ScoreField = "score";

        // Bytes that are not UTF-8 make the read fail, and the writer adds no byte order mark.
        private static readonly Encoding Utf8 =
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

        private readonly List<MatchRecord> _matches;

        private MatchHistory(List<MatchRecord> matches) => _matches = matches;

        /// <summary>The matches, newest first.</summary>
        public IReadOnlyList<MatchRecord> Matches => _matches;

        /// <summary>A history with no match, as before the first match or when the save does not exist yet.</summary>
        public static MatchHistory Empty() => new MatchHistory(new List<MatchRecord>());

        /// <summary>
        /// Reads the payload of the history save. Each match must have its five fields, each with its type.
        /// A payload with more than <see cref="Limit"/> matches keeps the first ones, which are the newest.
        /// </summary>
        /// <returns>False, with an empty history, when the payload is not such a list.</returns>
        public static bool TryRead(ReadOnlySpan<byte> payload, out MatchHistory history)
        {
            history = Empty();
            string text;

            try
            {
                text = Utf8.GetString(payload);
            }
            catch (DecoderFallbackException)
            {
                return false;
            }

            if (!SaveJson.TryParse(text, out var value) || value is not IReadOnlyList<object?> items)
            {
                return false;
            }

            var matches = new List<MatchRecord>(Math.Min(items.Count, Limit));

            foreach (var item in items)
            {
                if (!TryReadMatch(item, out var match))
                {
                    return false;
                }

                if (matches.Count < Limit)
                {
                    matches.Add(match);
                }
            }

            history = new MatchHistory(matches);
            return true;
        }

        /// <summary>
        /// Puts <paramref name="match"/> at the top, and lets the oldest
        /// match go when the history then holds more than the limit.
        /// </summary>
        public void AddNewest(MatchRecord match)
        {
            _matches.Insert(0, match);

            if (_matches.Count > Limit)
            {
                _matches.RemoveRange(Limit, _matches.Count - Limit);
            }
        }

        /// <summary>
        /// Adds each match of <paramref name="other"/> that this history does not hold, in the order of the dates,
        /// newest first, and keeps the newest <see cref="Limit"/> matches. A match that holds the same date,
        /// game mode, score, place and player count as a match of this history is that match.
        /// </summary>
        /// <returns>True when the history changed.</returns>
        public bool MergeFrom(MatchHistory other)
        {
            if (other is null)
            {
                throw new ArgumentNullException(nameof(other));
            }

            var changed = false;

            foreach (var match in other._matches)
            {
                var place = PlaceOf(match);

                // A match older than the newest matches that the history keeps would go again at once.
                if (place >= Limit || _matches.Contains(match))
                {
                    continue;
                }

                _matches.Insert(place, match);
                changed = true;

                if (_matches.Count > Limit)
                {
                    _matches.RemoveRange(Limit, _matches.Count - Limit);
                }
            }

            return changed;
        }

        /// <summary>
        /// The payload of the history save: the matches, newest first, as JSON in UTF-8, written as Godot
        /// NetRumble writes it: indented with tabs, with the names of each object in their sorted order.
        /// </summary>
        public byte[] ToPayload() => Payload(_matches.Count);

        /// <summary>
        /// The payload of the newest matches that fit in <paramref name="maxBytes"/> bytes,
        /// in the format of <see cref="ToPayload"/>: the cloud copy of the history,
        /// which holds fewer matches than the save. A history whose newest match does not fit gives an empty list.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxBytes"/>
        /// is less than the size of an empty list.</exception>
        public byte[] NewestPayload(int maxBytes)
        {
            var payload = Payload(0);

            if (payload.Length > maxBytes)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxBytes),
                    maxBytes,
                    "The payload of an empty history must fit.");
            }

            for (var count = 1; count <= _matches.Count; count++)
            {
                var longer = Payload(count);

                if (longer.Length > maxBytes)
                {
                    break;
                }

                payload = longer;
            }

            return payload;
        }

        /// <summary>
        /// The payload of the newest <paramref name="count"/> matches, in the format of <see cref="ToPayload"/>.
        /// </summary>
        private byte[] Payload(int count)
        {
            if (count == 0)
            {
                return Utf8.GetBytes("[]");
            }

            var json = new StringBuilder();
            json.Append("[\n");

            for (var i = 0; i < count; i++)
            {
                var match = _matches[i];
                json.Append("\t{\n");
                AppendName(json, DateField);
                SaveJson.AppendString(json, match.Date);
                json.Append(",\n");
                AppendName(json, GameModeField);
                SaveJson.AppendString(json, match.GameMode);
                json.Append(",\n");
                AppendName(json, PlacementField);
                AppendWholeNumber(json, match.Placement);
                json.Append(",\n");
                AppendName(json, PlayerCountField);
                AppendWholeNumber(json, match.PlayerCount);
                json.Append(",\n");
                AppendName(json, ScoreField);
                AppendWholeNumber(json, match.Score);
                json.Append('\n');
                json.Append(i < count - 1 ? "\t},\n" : "\t}\n");
            }

            json.Append(']');
            return Utf8.GetBytes(json.ToString());
        }

        // The place of a match among the matches, newest first: before the first match that ended earlier. Each date
        // is a local time as the text yyyy-MM-dd HH:mm:ss, so the order of the texts is the order of the times.
        private int PlaceOf(MatchRecord match)
        {
            for (var index = 0; index < _matches.Count; index++)
            {
                if (string.CompareOrdinal(_matches[index].Date, match.Date) < 0)
                {
                    return index;
                }
            }

            return _matches.Count;
        }

        private static bool TryReadMatch(object? item, out MatchRecord match)
        {
            match = default;

            if (item is not IReadOnlyDictionary<string, object?> fields
                || Field(fields, DateField) is not string date
                || Field(fields, GameModeField) is not string gameMode
                || !TryReadWholeNumber(Field(fields, ScoreField), out var score)
                || !TryReadWholeNumber(Field(fields, PlacementField), out var placement)
                || !TryReadWholeNumber(Field(fields, PlayerCountField), out var playerCount))
            {
                return false;
            }

            match = new MatchRecord(date, gameMode, score, placement, playerCount);
            return true;
        }

        private static object? Field(IReadOnlyDictionary<string, object?> fields, string name)
            => fields.TryGetValue(name, out var value) ? value : null;

        // A whole number of the save is a double without a fraction, below 2^63 in size, so it fits a long.
        private static bool TryReadWholeNumber(object? value, out long number)
        {
            if (SaveJson.IsInteger(value) && value is double whole)
            {
                number = (long)whole;
                return true;
            }

            number = 0;
            return false;
        }

        private static void AppendName(StringBuilder json, string name)
        {
            json.Append("\t\t");
            SaveJson.AppendString(json, name);
            json.Append(": ");
        }

        private static void AppendWholeNumber(StringBuilder json, long value)
            => json.Append(value.ToString(CultureInfo.InvariantCulture));
    }
}
