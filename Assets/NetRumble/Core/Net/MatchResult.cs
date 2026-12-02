// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Core/Net/MatchResult.cs at ff49202 (MIT).
#nullable enable

using System;
using System.Collections.Generic;

namespace NetRumble.Core.Net
{
    /// <summary>
    /// Why a match ended. Replaces the bare reason strings the GDScript put in the
    /// <c>match_completed</c> payload dictionary.
    /// </summary>
    public enum MatchEndReason
    {
        /// <summary>The mode's time limit elapsed.</summary>
        TimeLimit,

        /// <summary>A player reached the mode's target score.</summary>
        ScoreLimit,

        /// <summary>Everyone but one player left, so there was nobody left to play against.</summary>
        LastPlayerStanding,

        /// <summary>
        /// The host left, so the match lost the peer that was running it. Clients reach this
        /// without the authority having said anything.
        /// </summary>
        HostLeft,
    }

    /// <summary>One player's final placing, ported from the standings dictionaries.</summary>
    public readonly struct MatchStanding : IEquatable<MatchStanding>
    {
        /// <param name="peerId">Network peer the entry belongs to.</param>
        /// <param name="displayName">Name shown on the results screen.</param>
        /// <param name="score">Final score.</param>
        /// <param name="placement">One-based finishing position, best first.</param>
        public MatchStanding(int peerId, string displayName, int score, int placement)
        {
            PeerId = peerId;
            DisplayName = displayName;
            Score = score;
            Placement = placement;
        }

        public int PeerId { get; }

        public string DisplayName { get; }

        public int Score { get; }

        public int Placement { get; }

        public static bool operator ==(MatchStanding left, MatchStanding right) => left.Equals(right);

        public static bool operator !=(MatchStanding left, MatchStanding right) => !left.Equals(right);

        public bool Equals(MatchStanding other)
            => PeerId == other.PeerId
                && string.Equals(DisplayName, other.DisplayName, StringComparison.Ordinal)
                && Score == other.Score
                && Placement == other.Placement;

        public override bool Equals(object? obj) => obj is MatchStanding other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(PeerId, DisplayName, Score, Placement);
    }

    /// <summary>
    /// The completed-match payload. In the GDScript this was an untyped <c>Dictionary</c>; a
    /// record means the results screen and the stats write cannot disagree about key names.
    /// </summary>
    /// <param name="Reason">Why the match ended.</param>
    /// <param name="GameMode">Display name of the mode that was played.</param>
    /// <param name="Elapsed">Match duration in seconds.</param>
    /// <param name="Standings">Every player, already ordered best-placed first.</param>
    public sealed record MatchResult(
        MatchEndReason Reason,
        string GameMode,
        float Elapsed,
        IReadOnlyList<MatchStanding> Standings)
    {
        /// <summary>
        /// Finds the standing for a peer, or <c>null</c> if that peer did not finish the
        /// match. Used for the per-player stats write.
        /// </summary>
        public MatchStanding? StandingFor(int peerId)
        {
            for (var i = 0; i < Standings.Count; i++)
            {
                if (Standings[i].PeerId == peerId)
                {
                    return Standings[i];
                }
            }

            return null;
        }
    }
}
