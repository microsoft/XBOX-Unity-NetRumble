// NetRumble's seam for the player's multiplayer activity: the platform's record of the match, so friends can join it.
// Ported from Godot NetRumble activity_service.gd and platform_session.gd.
#nullable enable

using System;

namespace NetRumble.Platform.Social
{
    /// <summary>Who may join the player's match through the player's activity.</summary>
    /// <remarks>Zero is not a restriction, so an unset value never reads as one.</remarks>
    public enum ActivityJoinRestriction : byte
    {
        /// <summary>The players who follow this player, while the match takes new players.</summary>
        Followers = 1,

        /// <summary>Only the players whom this player invites, while a play session gathers its next round.</summary>
        InvitedOnly = 2,
    }

    /// <summary>What the player's activity offers: a lobby to join, who may join it, and how full it is.</summary>
    /// <remarks>
    /// The connection string lets its holder join the lobby, so never write it to a log. <see cref="ToString"/>
    /// shows only the restriction and the numbers of players. The platform asks a game that offers joins to keep
    /// the numbers current while the activity stands, so a change of either number is a new content.
    /// </remarks>
    public readonly struct ActivityContent : IEquatable<ActivityContent>
    {
        /// <param name="connectionString">The connection string of the lobby to join. Never write it to a log.</param>
        /// <param name="joinRestriction">Who may join.</param>
        /// <param name="currentPlayers">The players in the match now.</param>
        /// <param name="maxPlayers">The most players that the match takes.</param>
        /// <exception cref="ArgumentException"><paramref name="connectionString"/>
        /// is null, empty or only white space.</exception>
        /// <exception cref="ArgumentOutOfRangeException">
        /// <paramref name="joinRestriction"/> is not a restriction, <paramref name="maxPlayers"/> is less than 1, or
        /// <paramref name="currentPlayers"/> is less than 0 or more than <paramref name="maxPlayers"/>.
        /// </exception>
        public ActivityContent(
            string connectionString,
            ActivityJoinRestriction joinRestriction,
            int currentPlayers,
            int maxPlayers)
        {
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new ArgumentException(
                    "An activity offers the connection string of a lobby.",
                    nameof(connectionString));
            }

            if (joinRestriction < ActivityJoinRestriction.Followers
                || joinRestriction > ActivityJoinRestriction.InvitedOnly)
            {
                throw new ArgumentOutOfRangeException(nameof(joinRestriction), "Not a restriction of an activity.");
            }

            if (maxPlayers < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(maxPlayers), "A match takes at least one player.");
            }

            if (currentPlayers < 0 || currentPlayers > maxPlayers)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(currentPlayers),
                    "The players now are between 0 and the most players.");
            }

            ConnectionString = connectionString;
            JoinRestriction = joinRestriction;
            CurrentPlayers = currentPlayers;
            MaxPlayers = maxPlayers;
        }

        /// <summary>The connection string of the lobby to join. Never write it to a log.</summary>
        public string ConnectionString { get; }

        /// <summary>Who may join.</summary>
        public ActivityJoinRestriction JoinRestriction { get; }

        /// <summary>The players in the match now.</summary>
        public int CurrentPlayers { get; }

        /// <summary>The most players that the match takes.</summary>
        public int MaxPlayers { get; }

        public static bool operator ==(ActivityContent left, ActivityContent right) => left.Equals(right);

        public static bool operator !=(ActivityContent left, ActivityContent right) => !left.Equals(right);

        public bool Equals(ActivityContent other)
            => string.Equals(ConnectionString, other.ConnectionString, StringComparison.Ordinal)
                && JoinRestriction == other.JoinRestriction
                && CurrentPlayers == other.CurrentPlayers
                && MaxPlayers == other.MaxPlayers;

        public override bool Equals(object? obj) => obj is ActivityContent other && Equals(other);

        public override int GetHashCode()
            => HashCode.Combine(ConnectionString, JoinRestriction, CurrentPlayers, MaxPlayers);

        /// <summary>A text for a log line, without the connection string.</summary>
        public override string ToString() => JoinRestriction + ", " + CurrentPlayers + " of " + MaxPlayers + " players";
    }

    /// <summary>
    /// NetRumble's seam for the signed-in player's multiplayer activity: the platform's record that offers the
    /// player's match to friends, in the platform's friends list, on the player's card and in its invitations.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter implements it over the multiplayer activity of XBOX services,
    /// through Unity's GDK package. The adapter lets a friend on another kind of device of the same game join too,
    /// because the game is one title on PC and on console. The game needs no session template for an activity.
    /// </para>
    /// <para>
    /// <b>Requests.</b> <see cref="Publish"/> and <see cref="Clear"/> return a <see cref="RequestId"/> at once, and
    /// start no work of a service in the call. The adapter answers each request exactly once, with
    /// <see cref="Completed"/>. A request while no XBOX user is signed in, or while the GDK does not run, ends with
    /// a failed <see cref="PlatformResult"/>.
    /// </para>
    /// <para>
    /// <b>No limit of its own.</b> XBOX services limit each of their calls, so a request has no deadline here. The
    /// game counts the requests that began and that ended, so a request that never ends shows in the log.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread. The adapter raises <see cref="Completed"/>
    /// there, from its own update, and never while a call into the adapter runs.
    /// </para>
    /// </remarks>
    public interface IActivityWriter
    {
        /// <summary>
        /// Publishes the player's activity with this content, in place of any earlier activity of the player.
        /// </summary>
        RequestId Publish(in ActivityContent content);

        /// <summary>Deletes the player's activity, so that the platform offers no join to the player's match.</summary>
        RequestId Clear();

        /// <summary>A request ended, with its result. Raised once for each request.</summary>
        event Action<RequestId, PlatformResult>? Completed;
    }
}
