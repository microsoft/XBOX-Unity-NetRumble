// NetRumble's seam for a report of another player: the player gives a reason, and the platform takes the report.
// Ported from Godot NetRumble moderation_service.gd.
#nullable enable

using System;

namespace NetRumble.Platform.Social
{
    /// <summary>
    /// NetRumble's seam for a report of another player: the player gives a reason, and the platform takes the report.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter implements it over the reputation feedback of XBOX services.
    /// </para>
    /// <para>
    /// <b>Confirmed IDs only.</b> Report only an Xbox user ID that the services confirmed
    /// for the other player (<see cref="Identity.IPlayerNames.TryGetXboxUserId"/>),
    /// never the ID that a player claims about itself, so that a report never names the wrong player.
    /// </para>
    /// <para>
    /// <b>Requests.</b> <see cref="Send"/> returns a <see cref="RequestId"/> at once, and starts no call
    /// of a service in the call. The adapter answers each request exactly once, with <see cref="Sent"/>,
    /// also when the report could not start. Each report has a deadline: a report that the service has not taken
    /// in time ends with <see cref="PlatformStatus.TimedOut"/>, and the adapter owns its call from then on.
    /// </para>
    /// <para>
    /// <b>Without the platform's report.</b> When the platform's call for reports is missing, the answer is
    /// <see cref="PlatformStatus.Unavailable"/>, and <see cref="IsAvailable"/> is false from then on. Then send the
    /// player to the profile card of the other player (<see cref="IProfileCards"/>), which has a report of its own.
    /// </para>
    /// <para>
    /// <b>Privacy.</b> An Xbox user ID names a player, and a reason tells about one: never write either to a log.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread. The adapter raises
    /// <see cref="Sent"/> there, from its own update, and never while a call into the adapter runs.
    /// </para>
    /// </remarks>
    public interface IPlayerReports
    {
        /// <summary>
        /// False when no report can go to the platform: in a build without the platform's services, and after the
        /// platform's call for reports turned out to be missing. The profile card takes the report then.
        /// </summary>
        bool IsAvailable { get; }

        /// <summary>
        /// Starts a report of another player, by the Xbox user ID that the services confirmed, as a decimal number.
        /// </summary>
        /// <exception cref="ArgumentException">
        /// <paramref name="confirmedXboxUserId"/> is not an Xbox user ID: digits only, not 0, and at most the largest
        /// unsigned 64-bit number.
        /// </exception>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="reason"/>
        /// is not a reason of <see cref="ReportReason"/>.</exception>
        RequestId Send(string confirmedXboxUserId, ReportReason reason);

        /// <summary>
        /// A report ended, with its result. Raised once for each request that <see cref="Send"/> returned.
        /// </summary>
        event Action<RequestId, PlatformResult>? Sent;
    }
}
