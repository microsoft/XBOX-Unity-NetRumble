// NetRumble's seam for one player's activity: the match's connection string, for a join request that names the player.
// Ported from Godot NetRumble activity_service.gd and invite_router.gd.
#nullable enable

using System;

namespace NetRumble.Platform.Social
{
    /// <summary>
    /// The answer to one look-up of a player's activity: the connection string of the player's match, or none.
    /// </summary>
    /// <remarks>
    /// The connection string lets its holder join the lobby, so never write it to a log.
    /// <see cref="ToString"/> shows only whether the look-up found a match, and the status.
    /// </remarks>
    public readonly struct ActivityLookupResult
    {
        private readonly string? _connectionString;

        private ActivityLookupResult(PlatformResult outcome, string? connectionString)
        {
            Outcome = outcome;
            _connectionString = connectionString;
        }

        /// <summary>
        /// How the read ended. A read that worked and found no activity has <see cref="PlatformStatus.Ok"/>.
        /// </summary>
        public PlatformResult Outcome { get; }

        /// <summary>
        /// The connection string of the player's match, or empty when the look-up found none. Never write it to a log.
        /// </summary>
        public string ConnectionString => _connectionString ?? string.Empty;

        /// <summary>True when the read worked and the player's activity names a match that offers a join.</summary>
        public bool Found => Outcome.Succeeded && ConnectionString.Length > 0;

        /// <summary>
        /// The player's activity names a match: its connection string, exactly as the platform gave it.
        /// </summary>
        /// <exception cref="ArgumentException"><paramref name="connectionString"/>
        /// is null, empty or only white space.</exception>
        public static ActivityLookupResult Match(string connectionString)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new ArgumentException(
                    "A match that the look-up found has a connection string.",
                    nameof(connectionString));
            }

            return new ActivityLookupResult(PlatformResult.Ok(), connectionString);
        }

        /// <summary>
        /// The look-up found no match: with <see cref="PlatformResult.Ok"/>, the player has no activity in this game,
        /// or its activity offers no join; with a failure, the read failed, or the request named no valid player.
        /// </summary>
        public static ActivityLookupResult NoMatch(PlatformResult outcome) => new ActivityLookupResult(outcome, null);

        /// <summary>
        /// A text for a log line: whether the look-up found a match,
        /// and the status. Never the player or the connection string.
        /// </summary>
        public override string ToString() => (Found ? "found" : "none") + ", " + Outcome.Status;
    }

    /// <summary>
    /// NetRumble's seam for the look-up of one player's activity: when a request to join names only a player, the game
    /// reads that player's activity in this game for the connection string of the player's match.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter implements it over the multiplayer activities of XBOX services,
    /// through Unity's GDK package. The start-up looks a request up only when it carries no connection string, and
    /// before it ends the current play, so a look-up that finds nothing costs the player nothing.
    /// </para>
    /// <para>
    /// <b>No filter.</b> The answer gives the connection string of the player's activity also when the match is full:
    /// the join itself gives that answer, with its own words.
    /// </para>
    /// <para>
    /// <b>The player's ID.</b> The ID names a player. It never goes into a line, a <c>ToString</c>, an exception text,
    /// a report, a file or a screen. The look-up reads it only from the request, which checked it when it was made
    /// (<see cref="JoinRequest.IsXboxUserId"/>). A request that names no player gets the answer "none" with no read.
    /// </para>
    /// <para>
    /// <b>Requests.</b> <see cref="ReadActivity"/> returns a <see cref="RequestId"/> at once, and starts no work of a
    /// service in the call. The adapter answers each request exactly once, with <see cref="Completed"/>. XBOX services
    /// limit each of their calls, so a request has no deadline here, and the adapter does not try a failed read again.
    /// The game ignores the answer of a look-up that it no longer waits for.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread. The adapter raises <see cref="Completed"/> there,
    /// from its own update, and never while a call into the adapter runs.
    /// </para>
    /// </remarks>
    public interface IActivityLookup
    {
        /// <summary>Reads the activity, in this game, of the player that <paramref name="request"/> names.</summary>
        RequestId ReadActivity(JoinRequest request);

        /// <summary>A look-up ended, with its answer. Raised once for each request.</summary>
        event Action<RequestId, ActivityLookupResult>? Completed;
    }
}
