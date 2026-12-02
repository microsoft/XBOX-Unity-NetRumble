// NetRumble's seam for the player's friends: every friend, and which friends play a match of this game now.
// Ported from Godot NetRumble activity_service.gd, social_service.gd and nr_friend_list.gd,
// and from MonoGame NetRumble FriendList.cs and GameCoreSocialService.cs.
#nullable enable

using System;
using System.Collections.Generic;

namespace NetRumble.Platform.Social
{
    /// <summary>
    /// One friend of the signed-in player: the friend's name,
    /// and the Xbox user ID that opens the friend's profile card.
    /// </summary>
    /// <remarks>
    /// The gamertag and the Xbox user ID name a player, so never write either of them to a log.
    /// The screens show the gamertag only through the one function that makes every player name on screen,
    /// which masks it when a run masks identities, and they never show the ID. <see cref="ToString"/> shows neither.
    /// </remarks>
    public readonly struct Friend
    {
        private readonly string? _gamertag;
        private readonly string? _xboxUserId;

        /// <param name="gamertag">The friend's gamertag. Never write it to a log.</param>
        /// <param name="xboxUserId">
        /// The friend's Xbox user ID, as a decimal number,
        /// as XBOX services gave it with the player's friends. Never write it to a log.
        /// </param>
        /// <exception cref="ArgumentNullException"><paramref name="gamertag"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// <paramref name="xboxUserId"/> is not an Xbox user ID (<see cref="JoinRequest.IsXboxUserId"/>).
        /// </exception>
        public Friend(string gamertag, string xboxUserId)
        {
            _gamertag = gamertag ?? throw new ArgumentNullException(nameof(gamertag));
            if (!JoinRequest.IsXboxUserId(xboxUserId))
            {
                // The exception text names no value: the value can be an ID, which names a player.
                throw new ArgumentException("A friend's Xbox user ID is 1 to 20 decimal digits.", nameof(xboxUserId));
            }

            _xboxUserId = xboxUserId;
        }

        /// <summary>The friend's gamertag. Never write it to a log.</summary>
        public string Gamertag => _gamertag ?? string.Empty;

        /// <summary>
        /// The friend's Xbox user ID, as a decimal number, which XBOX services gave
        /// with the player's friends, so the friend's profile card can open with it.
        /// Empty for the default value. Never show it, and never write it to a log.
        /// </summary>
        public string XboxUserId => _xboxUserId ?? string.Empty;

        /// <summary>A text for a log line, without the name and the ID.</summary>
        public override string ToString() => "a friend";
    }

    /// <summary>
    /// One friend's activity in this game: the friend's name and Xbox user ID,
    /// the lobby to join, and how full the match is.
    /// </summary>
    /// <remarks>
    /// The gamertag and the Xbox user ID name a player, and the connection string lets its holder join the lobby,
    /// so never write any of them to a log. The screens show the gamertag only through the one function
    /// that makes every player name on screen, which masks it when a run masks identities, and they use the
    /// Xbox user ID only for the friend's gamer picture. <see cref="ToString"/> shows only the numbers.
    /// </remarks>
    public readonly struct FriendActivity
    {
        private readonly string? _gamertag;
        private readonly string? _xboxUserId;
        private readonly string? _connectionString;

        /// <param name="gamertag">The friend's gamertag. Never write it to a log.</param>
        /// <param name="xboxUserId">
        /// The friend's Xbox user ID as a decimal number, from the platform's friend list,
        /// or empty when the platform gave none. Never write it to a log.
        /// </param>
        /// <param name="connectionString">
        /// The connection string of the friend's lobby,
        /// or empty when the activity offers none. Never write it to a log.
        /// </param>
        /// <param name="currentPlayers">The players in the friend's match now.</param>
        /// <param name="maxPlayers">The most players of the friend's match,
        /// or 0 when the activity gives no number.</param>
        /// <exception cref="ArgumentNullException">A text is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="xboxUserId"/>
        /// holds a character that is not a decimal digit.</exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="currentPlayers"/>
        /// or <paramref name="maxPlayers"/> is less than 0.</exception>
        public FriendActivity(
            string gamertag,
            string xboxUserId,
            string connectionString,
            int currentPlayers,
            int maxPlayers)
        {
            _gamertag = gamertag ?? throw new ArgumentNullException(nameof(gamertag));
            _xboxUserId = xboxUserId ?? throw new ArgumentNullException(nameof(xboxUserId));
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));

            foreach (var character in xboxUserId)
            {
                if (character < '0' || character > '9')
                {
                    throw new ArgumentException("An Xbox user ID is empty or a decimal number.", nameof(xboxUserId));
                }
            }

            if (currentPlayers < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(currentPlayers), "A number of players is not negative.");
            }

            if (maxPlayers < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxPlayers), "A number of players is not negative.");
            }

            CurrentPlayers = currentPlayers;
            MaxPlayers = maxPlayers;
        }

        /// <summary>The friend's gamertag. Never write it to a log.</summary>
        public string Gamertag => _gamertag ?? string.Empty;

        /// <summary>The friend's Xbox user ID as a decimal number, or empty. Never write it to a log.</summary>
        public string XboxUserId => _xboxUserId ?? string.Empty;

        /// <summary>
        /// The connection string of the friend's lobby,
        /// or empty when the activity offers none. Never write it to a log.
        /// </summary>
        public string ConnectionString => _connectionString ?? string.Empty;

        /// <summary>The players in the friend's match now.</summary>
        public int CurrentPlayers { get; }

        /// <summary>The most players of the friend's match, or 0 when the activity gives no number.</summary>
        public int MaxPlayers { get; }

        /// <summary>
        /// True when the player can join the friend's match now: it has a connection string and a free place.
        /// </summary>
        public bool IsJoinable => CanJoin(ConnectionString, CurrentPlayers, MaxPlayers);

        /// <summary>
        /// True when a match with these values has a way in and room: a connection string,
        /// and fewer players than its most, or no most. The one rule of a joinable match,
        /// for the list of friends to join and for the read that names them.
        /// </summary>
        /// <param name="connectionString">The connection string of the match,
        /// or empty or null when it offers none.</param>
        /// <param name="currentPlayers">The players in the match now.</param>
        /// <param name="maxPlayers">The most players of the match, or 0 when it gives no number.</param>
        public static bool CanJoin(string? connectionString, int currentPlayers, int maxPlayers)
            => !string.IsNullOrWhiteSpace(connectionString) && (maxPlayers <= 0 || currentPlayers < maxPlayers);

        /// <summary>A text for a log line, without the name, the Xbox user ID and the connection string.</summary>
        public override string ToString()
            => "a friend's activity, " + CurrentPlayers + " of " + MaxPlayers + " players";
    }

    /// <summary>The answer to one read of the friends and their activities.</summary>
    public readonly struct FriendActivitiesResult
    {
        private readonly IReadOnlyList<Friend>? _friends;
        private readonly IReadOnlyList<FriendActivity>? _activities;

        /// <param name="outcome">How the read ended.</param>
        /// <param name="friends">
        /// The people whom the read named for a list: a new list for this answer,
        /// which nobody else holds. Empty after a failed read.
        /// </param>
        /// <param name="activities">The activities of those people:
        /// a new list for this answer, which nobody else holds. Empty after a failed read.</param>
        /// <exception cref="ArgumentNullException"><paramref name="friends"/>
        /// or <paramref name="activities"/> is null.</exception>
        public FriendActivitiesResult(
            PlatformResult outcome,
            IReadOnlyList<Friend> friends,
            IReadOnlyList<FriendActivity> activities)
        {
            Outcome = outcome;
            _friends = friends ?? throw new ArgumentNullException(nameof(friends));
            _activities = activities ?? throw new ArgumentNullException(nameof(activities));
        }

        /// <summary>How the read ended.</summary>
        public PlatformResult Outcome { get; }

        /// <summary>
        /// The people whom the read named for a list, each once: every friend whose relationship with
        /// the player goes both ways, with an activity in this game or not, and each person whom
        /// the player follows with a match that the player can join now. Empty after a failed read.
        /// </summary>
        public IReadOnlyList<Friend> Friends => _friends ?? Array.Empty<Friend>();

        /// <summary>The activities in this game of the people whom the read named. Empty after a failed read.</summary>
        public IReadOnlyList<FriendActivity> Activities => _activities ?? Array.Empty<FriendActivity>();

        /// <summary>
        /// A text for a log line: the result and the numbers of friends and of activities, never a name.
        /// </summary>
        public override string ToString()
            => Outcome + ", " + Friends.Count + " friends, " + Activities.Count + " activities";
    }

    /// <summary>
    /// NetRumble's seam for the signed-in player's friends and their activities: every friend, for the friends' profile
    /// cards, and which friends play a match of this game now, for the game's own list of friends to join.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter implements it over the friend list,
    /// the profiles and the multiplayer activities of XBOX services, through Unity's GDK package.
    /// The answer holds the people whom a list shows, as XBOX services name them, and each activity of
    /// those people in this game, as XBOX services give it. The game decides which of them it can join.
    /// </para>
    /// <para>
    /// <b>Nothing is stored.</b> The friend list belongs to the platform, and a game must not store it. The adapter
    /// may hold the platform's own friends group while the player is signed in, because the platform keeps that
    /// group current, but it writes nothing to disk. The list of each answer is new, and the adapter holds no
    /// reference to it. The game keeps it only while its list of friends shows.
    /// </para>
    /// <para>
    /// <b>Requests.</b> <see cref="ReadActivities"/> returns a <see cref="RequestId"/> at once, and starts no work
    /// of a service in the call. The adapter answers each request exactly once, with <see cref="Completed"/>. XBOX
    /// services limit each of their calls, so a request has no deadline here.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread. The adapter raises <see cref="Completed"/>
    /// there, from its own update, and never while a call into the adapter runs.
    /// </para>
    /// </remarks>
    public interface IFriendActivities
    {
        /// <summary>
        /// Reads the friends of the signed-in player, their names, and the activities of those friends in this game.
        /// </summary>
        RequestId ReadActivities();

        /// <summary>A read ended, with its answer. Raised once for each request.</summary>
        event Action<RequestId, FriendActivitiesResult>? Completed;
    }
}
