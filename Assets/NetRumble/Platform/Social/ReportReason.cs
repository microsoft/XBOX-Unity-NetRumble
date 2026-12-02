// The reasons that a player can give for a report of another player, in the order that the player sees them.
// Ported from Godot NetRumble moderation_service.gd.
#nullable enable

namespace NetRumble.Platform.Social
{
    /// <summary>
    /// The reasons that a player can give for a report of another player, in the order that the player sees them.
    /// </summary>
    /// <remarks>
    /// Each reason is a kind of reputation feedback of XBOX services, which the adapter of <see cref="IPlayerReports"/>
    /// gives the service. A reason tells about another player, so never write it to a log.
    /// </remarks>
    public enum ReportReason
    {
        /// <summary>The player's voice chat was abusive.</summary>
        AbusiveVoice = 0,

        /// <summary>
        /// The player's typed messages, the content that players make in the game, were inappropriate.
        /// </summary>
        InappropriateMessages = 1,

        /// <summary>The player's behavior was unsporting.</summary>
        UnsportingBehavior = 2,

        /// <summary>The player cheated.</summary>
        Cheating = 3,
    }
}
