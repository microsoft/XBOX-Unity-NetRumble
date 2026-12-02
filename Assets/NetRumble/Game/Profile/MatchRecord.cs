// One completed match in the player's match history: when it ended, the game mode, and the player's score and place.
// Ported from Godot NetRumble services.gd and match_director.gd.
#nullable enable

using System;
using System.Globalization;
using NetRumble.Core.Net;

namespace NetRumble.Game.Profile
{
    /// <summary>
    /// One completed match as the player's match history keeps it: when it ended, the game mode, the player's score and
    /// place, and the number of players with a place.
    /// </summary>
    /// <remarks>
    /// The values are the fields of Godot NetRumble's history save, so the save keeps Godot's format. The date is the
    /// local date and time of the end, as text, and the game mode is the name of the mode, as the save holds them. Two
    /// records with the same five values are the same match, so a merge of two histories keeps it once.
    /// </remarks>
    public readonly struct MatchRecord : IEquatable<MatchRecord>
    {
        private const string DateFormat = "yyyy-MM-dd HH:mm:ss";

        private readonly string? _date;
        private readonly string? _gameMode;

        /// <param name="date">The local date and time when the match ended,
        /// such as 2026-10-16 18:21:04, or empty.</param>
        /// <param name="gameMode">The name of the game mode that the match played, or empty.</param>
        /// <param name="score">The player's final score.</param>
        /// <param name="placement">The player's place: 1 for the best score.</param>
        /// <param name="playerCount">The number of players with a place.</param>
        /// <exception cref="ArgumentNullException"><paramref name="date"/>
        /// or <paramref name="gameMode"/> is null.</exception>
        public MatchRecord(string date, string gameMode, long score, long placement, long playerCount)
        {
            _date = date ?? throw new ArgumentNullException(nameof(date));
            _gameMode = gameMode ?? throw new ArgumentNullException(nameof(gameMode));
            Score = score;
            Placement = placement;
            PlayerCount = playerCount;
        }

        /// <summary>The local date and time when the match ended, as the save holds it, or empty.</summary>
        public string Date => _date ?? string.Empty;

        /// <summary>The name of the game mode, as the save holds it, or empty.</summary>
        public string GameMode => _gameMode ?? string.Empty;

        /// <summary>The player's final score.</summary>
        public long Score { get; }

        /// <summary>The player's place: 1 for the best score.</summary>
        public long Placement { get; }

        /// <summary>The number of players with a place.</summary>
        public long PlayerCount { get; }

        public static bool operator ==(MatchRecord left, MatchRecord right) => left.Equals(right);

        public static bool operator !=(MatchRecord left, MatchRecord right) => !left.Equals(right);

        /// <summary>
        /// The record of the local player's result in a match that ended at <paramref name="endedAt"/>, in local time;
        /// or null when the results give the local player no place, so the history has nothing to keep.
        /// </summary>
        /// <param name="result">The results of the match.</param>
        /// <param name="localPeerId">The peer of the local player in the match.</param>
        /// <param name="endedAt">The local date and time when the match ended.</param>
        public static MatchRecord? Of(MatchResult result, int localPeerId, DateTime endedAt)
        {
            if (result is null)
            {
                throw new ArgumentNullException(nameof(result));
            }

            if (result.StandingFor(localPeerId) is not { } standing)
            {
                return null;
            }

            var date = endedAt.ToString(DateFormat, CultureInfo.InvariantCulture);
            return new MatchRecord(
                date,
                result.GameMode ?? string.Empty,
                standing.Score,
                standing.Placement,
                result.Standings.Count);
        }

        /// <summary>
        /// True when <paramref name="other"/> holds the same date, game mode, score, place and player count.
        /// </summary>
        public bool Equals(MatchRecord other)
            => string.Equals(Date, other.Date, StringComparison.Ordinal)
                && string.Equals(GameMode, other.GameMode, StringComparison.Ordinal)
                && Score == other.Score
                && Placement == other.Placement
                && PlayerCount == other.PlayerCount;

        public override bool Equals(object? obj) => obj is MatchRecord other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Date, GameMode, Score, Placement, PlayerCount);
    }
}
