using NetRumble.Adapters.PlayFab.Lobby;
using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Matchmaking
{
    /// <summary>
    /// What <see cref="PlayerMatchmaking.CreateTicket"/> and
    /// <see cref="PlayerMatchmaking.JoinTicket"/> give PlayFab for a ticket.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The game makes it once, at start-up, and fills it again for each ticket. Filling it allocates nothing.
    /// The commands read it at once, so the game can change it after the call.
    /// </para>
    /// <para>
    /// A ticket for one player needs only the queue. A group's leader also names the group's
    /// lobby and each other member of the group: PlayFab finds no match until each of them
    /// has joined the leader's ticket with <see cref="PlayerMatchmaking.JoinTicket"/>.
    /// A member who joins the leader's ticket names no group. Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class MatchTicketOptions
    {
        /// <summary>
        /// The largest group of one ticket: the local player and up to three other members.
        /// </summary>
        public const int MaxGroupSize = 4;

        /// <summary>
        /// The longest queue name that PlayFab allows.
        /// </summary>
        public const int MaxQueueNameLength = 64;

        /// <summary>
        /// The default value of <see cref="TimeoutSeconds"/>: the default of the PlayFab SDK.
        /// </summary>
        public const int DefaultTimeoutSeconds = 120;

        /// <summary>
        /// The largest value of <see cref="TimeoutSeconds"/>: one hour.
        /// It is the PlayFab adapter's own limit, because PlayFab documents none.
        /// </summary>
        public const int MaxTimeoutSeconds = 3600;

        // The other members of a group ticket. A fixed array, so filling the options allocates nothing.
        private readonly EntityId[] _groupMembers = new EntityId[MaxGroupSize - 1];
        private int _groupMemberCount;

        /// <summary>
        /// Makes the options with their default values: no queue,
        /// <see cref="DefaultTimeoutSeconds"/>, no attributes and no group.
        /// </summary>
        public MatchTicketOptions()
        {
            Reset();
        }

        /// <summary>
        /// Gets or sets the name of the matchmaking queue, as the title's queue in Game Manager names it.
        /// </summary>
        /// <remarks>
        /// PlayFab's rule: 1 to <see cref="MaxQueueNameLength"/> letters, digits,
        /// underscores and hyphens, and the first character is a letter or a digit.
        /// The name is case sensitive. Every member of a group gives the same queue.
        /// </remarks>
        public string QueueName
        {
            [HotPath]
            get;
            [HotPath]
            set;
        }

        /// <summary>
        /// Gets or sets how long the search may take, in seconds: from 1 to <see cref="MaxTimeoutSeconds"/>.
        /// </summary>
        /// <remarks>
        /// It is the deadline of the ticket's operation. A ticket that the PlayFab adapter creates
        /// also gives it to PlayFab as the ticket's own time limit. When the deadline passes,
        /// the search stops, as after a cancel. Godot NetRumble searches for 600 seconds.
        /// </remarks>
        public int TimeoutSeconds
        {
            [HotPath]
            get;
            [HotPath]
            set;
        }

        /// <summary>
        /// Gets or sets the local player's attributes for the rules of the queue,
        /// as a JSON object, or null for no attributes.
        /// </summary>
        /// <remarks>
        /// For example <c>{"skill":12}</c>. The PlayFab adapter gives the text to
        /// PlayFab unchanged, and PlayFab checks it against the queue.
        /// </remarks>
        public string Attributes
        {
            [HotPath]
            get;
            [HotPath]
            set;
        }

        /// <summary>
        /// Gets or sets the lobby of the group, for a group ticket.
        /// Each other member that <see cref="AddGroupMember"/> names must be in it.
        /// </summary>
        /// <remarks>
        /// The PlayFab adapter takes the members' entity keys from its copy of this lobby,
        /// so a group ticket makes no new string. The local player must be a member
        /// of the lobby, and the lobby must be <see cref="LobbyState.Joined"/>.
        /// </remarks>
        public LobbyHandle GroupLobby
        {
            [HotPath]
            get;
            [HotPath]
            set;
        }

        /// <summary>
        /// Gets the number of other members of the group that the options name,
        /// from 0 to <see cref="MaxGroupSize"/> minus 1.
        /// </summary>
        public int GroupMemberCount
        {
            [HotPath]
            get => _groupMemberCount;
        }

        /// <summary>
        /// Names another member of the group. PlayFab finds no match until that member has joined the ticket.
        /// </summary>
        /// <param name="member">The entity ID of the member, for example from
        /// <see cref="PlayerLobbies.GetMember"/> of the group's lobby.</param>
        /// <returns>
        /// Success. <see cref="KitErrorCode.InvalidArgument"/> for the default ID.
        /// <see cref="KitErrorCode.AlreadyExists"/> when the options name the member already.
        /// <see cref="KitErrorCode.PoolFull"/> when the options
        /// name <see cref="MaxGroupSize"/> minus 1 members already.
        /// </returns>
        /// <remarks>Do not name the local player: the ticket has the local player already.</remarks>
        [HotPath]
        public KitResult AddGroupMember(in EntityId member)
        {
            if (member.IsEmpty)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            for (int index = 0; index < _groupMemberCount; index++)
            {
                if (_groupMembers[index] == member)
                {
                    return KitResult.Failure(KitErrorCode.AlreadyExists);
                }
            }

            if (_groupMemberCount == _groupMembers.Length)
            {
                return KitResult.Failure(KitErrorCode.PoolFull);
            }

            _groupMembers[_groupMemberCount] = member;
            _groupMemberCount++;
            return KitResult.Success;
        }

        /// <summary>
        /// Sets every option back to its default value, and removes the group.
        /// </summary>
        [HotPath]
        public void Reset()
        {
            QueueName = null;
            TimeoutSeconds = DefaultTimeoutSeconds;
            Attributes = null;
            GroupLobby = default;
            for (int index = 0; index < _groupMemberCount; index++)
            {
                _groupMembers[index] = default;
            }

            _groupMemberCount = 0;
        }

        [HotPath]
        internal EntityId GroupMemberAt(int index) => _groupMembers[index];

        // PlayFab's rule for a queue name, so that the PlayFab adapter refuses a wrong name before it calls PlayFab.
        [HotPath]
        internal bool HasValidQueueName()
        {
            string name = QueueName;
            if (string.IsNullOrEmpty(name) || name.Length > MaxQueueNameLength || !IsLetterOrDigit(name[0]))
            {
                return false;
            }

            for (int index = 1; index < name.Length; index++)
            {
                char character = name[index];
                if (!IsLetterOrDigit(character) && character != '_' && character != '-')
                {
                    return false;
                }
            }

            return true;
        }

        [HotPath]
        internal bool HasValidTimeout() => TimeoutSeconds >= 1 && TimeoutSeconds <= MaxTimeoutSeconds;

        [HotPath]
        private static bool IsLetterOrDigit(char character) =>
            (character >= 'A' && character <= 'Z')
                || (character >= 'a' && character <= 'z')
                || (character >= '0' && character <= '9');
    }
}
