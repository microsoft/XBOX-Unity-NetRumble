// A request to join a match from outside Host Match and Join Match: an invitation, a platform join, or a chosen friend.
// Ported from Godot NetRumble activity_service.gd and invite_router.gd.
#nullable enable

using System;

namespace NetRumble.Platform.Social
{
    /// <summary>Where a request to join came from.</summary>
    /// <remarks>Zero is not a kind, so an unset value never reads as one.</remarks>
    public enum JoinRequestKind : byte
    {
        /// <summary>
        /// The player accepted a game invitation, in the platform's
        /// notification or window, or the game accepted a pending one.
        /// </summary>
        AcceptedInvitation = 1,

        /// <summary>
        /// The platform started the game, or brought it to the front, with an address that asks for a join, for
        /// example after the player chose to join a friend's game on the friend's card.
        /// </summary>
        ProtocolActivation = 2,

        /// <summary>
        /// The player chose a friend in the game's own list of friends who play a match that the player can join.
        /// </summary>
        FriendList = 3,
    }

    /// <summary>
    /// One request to join another player's match. It carries either the connection string of the match's
    /// lobby, or the Xbox user ID of the friend whose published activity names the match.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Both values are a way into a match: the connection string lets its holder join the lobby, and the Xbox
    /// user ID names a player. Never write either one to a log, an exception text, a report, a file or a screen.
    /// <see cref="ToString"/> shows only the kind and which of the two the request carries. The ID lives only in
    /// the request: the game forgets it when it forgets the request.
    /// </para>
    /// <para>
    /// The adapter that reads the platform's event makes the request, and it passes the connection string on
    /// exactly as the platform gave it, decoded once. The lobby service checks the connection string again
    /// before it joins. The default value is no request (<see cref="IsEmpty"/>).
    /// </para>
    /// </remarks>
    public readonly struct JoinRequest
    {
        /// <summary>The most decimal digits of an Xbox user ID: the largest 64-bit number has 20.</summary>
        public const int MaxXboxUserIdDigits = 20;

        private readonly string? _connectionString;
        private readonly string? _friendXboxUserId;

        private JoinRequest(JoinRequestKind kind, string? connectionString, string? friendXboxUserId)
        {
            Kind = kind;
            _connectionString = connectionString;
            _friendXboxUserId = friendXboxUserId;
        }

        /// <summary>Where the request came from. Zero for the default value, which is no request.</summary>
        public JoinRequestKind Kind { get; }

        /// <summary>True for the default value, which is no request.</summary>
        public bool IsEmpty => Kind == default;

        /// <summary>
        /// True when the request names a friend, whose activity the game must read to find the match.
        /// </summary>
        public bool NamesFriend => _friendXboxUserId is not null;

        /// <summary>
        /// The connection string of the match's lobby, or empty when the request names a friend. It lets its
        /// holder join the lobby, so never write it to a log.
        /// </summary>
        public string ConnectionString => _connectionString ?? string.Empty;

        /// <summary>
        /// The Xbox user ID of the friend whose activity names the match, as a decimal number, or empty when the
        /// request carries a connection string. It names a player, so never write it to a log.
        /// </summary>
        public string FriendXboxUserId => _friendXboxUserId ?? string.Empty;

        /// <summary>A request that carries the connection string of the match's lobby.</summary>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a kind.</exception>
        /// <exception cref="ArgumentException"><paramref name="connectionString"/>
        /// is null, empty or only white space.</exception>
        public static JoinRequest WithConnectionString(JoinRequestKind kind, string connectionString)
        {
            CheckKind(kind);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new ArgumentException("A request to join carries a connection string.", nameof(connectionString));
            }

            return new JoinRequest(kind, connectionString, null);
        }

        /// <summary>
        /// A request that names the friend whose activity names the match.
        /// The adapter names only the player whose match the event points at,
        /// never the local player, and it checks the value with <see cref="IsXboxUserId"/> first.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a kind.</exception>
        /// <exception cref="ArgumentException"><paramref name="friendXboxUserId"/>
        /// is not an Xbox user ID (<see cref="IsXboxUserId"/>).</exception>
        public static JoinRequest ForFriend(JoinRequestKind kind, string friendXboxUserId)
        {
            CheckKind(kind);
            if (!IsXboxUserId(friendXboxUserId))
            {
                // The exception text names no value: the value can be an ID, which names a player.
                throw new ArgumentException(
                    "A request to join a friend names the friend by 1 to 20 decimal digits.",
                    nameof(friendXboxUserId));
            }

            return new JoinRequest(kind, null, friendXboxUserId);
        }

        /// <summary>
        /// True when <paramref name="text"/> can be an Xbox user ID:
        /// 1 to <see cref="MaxXboxUserIdDigits"/> decimal digits, and nothing else.
        /// An adapter checks each value with it before it makes a request, and it names no value when it refuses one.
        /// </summary>
        public static bool IsXboxUserId(string? text)
        {
            if (text is null || text.Length == 0 || text.Length > MaxXboxUserIdDigits)
            {
                return false;
            }

            foreach (var character in text)
            {
                if (character < '0' || character > '9')
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// A text for a log line: the kind, and which of the two values the request carries, never the value.
        /// </summary>
        public override string ToString()
        {
            if (IsEmpty)
            {
                return "no request to join";
            }

            return Kind + (NamesFriend ? " that names a friend" : " with a connection string");
        }

        private static void CheckKind(JoinRequestKind kind)
        {
            if (kind < JoinRequestKind.AcceptedInvitation || kind > JoinRequestKind.FriendList)
            {
                throw new ArgumentOutOfRangeException(nameof(kind), "Not a kind of request to join.");
            }
        }
    }
}
