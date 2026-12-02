// Ported from Godot NetRumble net_manager.gd, party_service.gd and matchmaking_flow.gd.
#nullable enable

namespace NetRumble.Core.Net
{
    /// <summary>
    /// Why a host turned a joining player away. The wire carries the reason, and the joining
    /// player's game words it from its string table.
    /// </summary>
    /// <remarks>
    /// The values are wire values, and they are frozen: a peer on another protocol version
    /// reads them. A new reason takes a new value. Zero is not a reason.
    /// </remarks>
    public enum JoinRefusalReason : byte
    {
        /// <summary>The match is closed to newcomers because it has started.</summary>
        MatchInProgress = 1,

        /// <summary>The joiner speaks another protocol version.</summary>
        ProtocolMismatch = 2,

        /// <summary>The session already holds the game mode's player count.</summary>
        SessionFull = 3,

        /// <summary>The matchmaking group has started its search.</summary>
        GroupSearching = 4,

        /// <summary>The arranged or private match is starting or under way.</summary>
        MatchAlreadyStarted = 5,
    }

    /// <summary>
    /// A host's refusal of this player, as values: the reason, the host's protocol version and
    /// the host's build. The game words the refusal for the player.
    /// </summary>
    public readonly struct JoinRefusal
    {
        private readonly string? _hostVersion;

        /// <param name="reason">Why the host refused.</param>
        /// <param name="hostVersion">The protocol version of the host, as a lobby publishes a version.</param>
        /// <param name="hostBuild">The host's build.</param>
        public JoinRefusal(JoinRefusalReason reason, string hostVersion, BuildId hostBuild)
        {
            Reason = reason;
            _hostVersion = hostVersion;
            HostBuild = hostBuild;
        }

        /// <summary>Why the host refused.</summary>
        public JoinRefusalReason Reason { get; }

        /// <summary>The protocol version of the host that refused.</summary>
        public string HostVersion => _hostVersion ?? string.Empty;

        /// <summary>The host's build, so that a player can report a version refusal. It can be empty.</summary>
        public BuildId HostBuild { get; }
    }
}
