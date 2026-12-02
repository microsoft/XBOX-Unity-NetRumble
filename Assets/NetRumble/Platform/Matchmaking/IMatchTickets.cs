// NetRumble's seam for matchmaking: one ticket for a group, its search, its binding stop and its release.
// Ported from Godot NetRumble matchmaking_service.gd and matchmaking_flow.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Platform.Networking;

namespace NetRumble.Platform.Matchmaking
{
    /// <summary>
    /// NetRumble's seam for matchmaking tickets: one ticket for a group, its search, its binding stop
    /// and its release.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter will implement it over the PlayFab adapter's
    /// matchmaking. The adapter knows the queue, so NetRumble's rules never name it.
    /// </para>
    /// <para>
    /// <b>Handles, not request numbers.</b> <see cref="Create"/> and <see cref="Join"/> return the
    /// ticket's handle at once. The ticket's view tells the rest (<see cref="TryRead"/> and
    /// <see cref="TicketChanged"/>): the search, the service's clean-up after a stop, and a late
    /// match (<see cref="TicketView"/>). So the caller holds what it started from the first moment.
    /// </para>
    /// <para>
    /// <b>A stop is binding.</b> <see cref="RequestCancel"/>, <see cref="Release"/>, the search
    /// deadline and every failure stop the search. A stop by the caller counts from the call, before
    /// any update. After a stop, no view offers a match to join. When the service matches the ticket
    /// anyway, the view shows <see cref="TicketState.Stopped"/> with <see cref="TicketView.LateMatch"/>,
    /// which names no match and joins nothing. A view that showed <see cref="TicketState.Matched"/>
    /// before the stop stays so, and the caller decides not to join it.
    /// </para>
    /// <para>
    /// <b>Release.</b> <see cref="Release"/> is how the caller lets go of a ticket. It follows the
    /// same ownership rules as <see cref="IServiceRequests.Abandon"/>:
    /// </para>
    /// <list type="number">
    /// <item><description>
    /// The adapter owes the ticket at once, inside the call and before any update:
    /// <see cref="IServiceCleanup.OwesCleanup"/> is true, and <see cref="IsSettled"/> is false for
    /// the ticket, until the adapter has freed it.
    /// </description></item>
    /// <item><description>
    /// The call starts no native work. The adapter acts on it in its next update, so a caller can
    /// release a ticket from a callback in which no service work may start.
    /// </description></item>
    /// <item><description>
    /// A search that still runs stops, as with <see cref="RequestCancel"/>. A release never gives a
    /// match to join: a join through the ticket's <see cref="TicketView.ArrangedLobby"/> that starts
    /// after the release ends with Failed.
    /// </description></item>
    /// <item><description>
    /// The adapter frees this ticket and no other, exactly once. A second release does nothing, and
    /// so does a release of an unknown ticket or of <see cref="TicketHandle.None"/>. The caller never
    /// takes a released ticket back.
    /// </description></item>
    /// <item><description>
    /// The view stays readable, and <see cref="TicketChanged"/> keeps coming, until the ticket is
    /// settled. The adapter settles a released ticket only in an update after the one that raised
    /// <see cref="TicketChanged"/> for its final view. So the caller still sees the end of the
    /// clean-up, and a late match.
    /// </description></item>
    /// </list>
    /// <para>
    /// A ticket that the caller still holds is not debt, also while its clean-up runs: the caller
    /// waits for the end of the clean-up inside its own deadline.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread. No call starts native work
    /// itself: the adapter starts it in its next update. The adapter raises every event on the main
    /// thread, from its own update, and never while a call into the adapter runs.
    /// </para>
    /// </remarks>
    public interface IMatchTickets : IServiceCleanup
    {
        /// <summary>
        /// Makes one ticket for the group. The other members then join it with its ID
        /// (<see cref="Join"/>). The view starts as <see cref="TicketState.Creating"/>.
        /// </summary>
        /// <param name="groupLobby">
        /// The group's lobby, which holds every other member. <see cref="LobbyHandle.None"/> only for a
        /// player alone.
        /// </param>
        /// <param name="otherMembers">The other members of the group, each once, without the local player.</param>
        /// <param name="searchDeadline">
        /// When the search ends. If the service has found no match by then, the search stops with
        /// <see cref="TicketStopReason.TimedOut"/>.
        /// </param>
        /// <exception cref="ArgumentException">
        /// A member is named twice, the local player is named, or other members come without a group lobby.
        /// </exception>
        TicketHandle Create(LobbyHandle groupLobby, IReadOnlyList<PlayerKey> otherMembers, Deadline searchDeadline);

        /// <summary>
        /// Joins the group's ticket, which another member made. The view starts as
        /// <see cref="TicketState.Joining"/>.
        /// </summary>
        /// <param name="ticketId">The ticket's ID in the matchmaking
        /// service (<see cref="TicketView.TicketId"/>).</param>
        /// <param name="searchDeadline">When the search ends, as for <see cref="Create"/>.</param>
        TicketHandle Join(string ticketId, Deadline searchDeadline);

        /// <summary>
        /// Stops the search, and asks the service to cancel the ticket. The stop counts from the call.
        /// Unless the view already showed a final result, it then shows
        /// <see cref="TicketState.Stopped"/> with <see cref="TicketStopReason.Cancelled"/> and the
        /// clean-up. A second request does nothing more.
        /// </summary>
        void RequestCancel(TicketHandle ticket);

        /// <summary>Lets go of the ticket. The rules are in the remarks of this interface.</summary>
        void Release(TicketHandle ticket);

        /// <summary>
        /// Gets the latest view of the ticket. Returns false for a ticket that is settled, or that the
        /// adapter never had.
        /// </summary>
        bool TryRead(TicketHandle ticket, out TicketView view);

        /// <summary>
        /// True when the adapter holds nothing for the ticket any more: the caller released it, and the
        /// adapter freed it. True for a ticket that the adapter never had. A ticket that the caller
        /// still holds is not settled.
        /// </summary>
        bool IsSettled(TicketHandle ticket);

        /// <summary>The ticket changed, and <see cref="TryRead"/> shows the new view.</summary>
        event Action<TicketHandle>? TicketChanged;
    }
}
