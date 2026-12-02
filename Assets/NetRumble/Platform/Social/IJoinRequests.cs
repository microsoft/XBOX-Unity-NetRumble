// NetRumble's seam for joins from outside the menus: accepted invitations, platform joins and pending invitations.
// Ported from Godot NetRumble activity_service.gd and invite_router.gd.
#nullable enable

using System;

namespace NetRumble.Platform.Social
{
    /// <summary>
    /// NetRumble's seam for the requests to join that come from outside the game's menus: an invitation that the player
    /// accepted, a join that the platform starts, also one that starts the game, and a pending invitation to answer.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter implements it over the GDK's events of invitations
    /// and activations. The adapter only reads each event and makes a <see cref="JoinRequest"/>,
    /// or a <see cref="PendingInvitation"/> that the game answers. It decides nothing:
    /// whether and when the game acts on a request or answers an invitation is the game's choice,
    /// and a request can arrive at any moment, also before the player signed in.
    /// </para>
    /// <para>
    /// <b>No request is lost.</b> The adapter registers for the events before the first screen, so a request that
    /// started the game reaches the game too, once the adapter runs.
    /// </para>
    /// <para>
    /// <b>Threads.</b> The platform can call the adapter from any thread. The adapter keeps each event until its
    /// own update, and it raises <see cref="Requested"/> and <see cref="PendingReceived"/> there, on the game's main
    /// thread, never while a call into the adapter runs.
    /// </para>
    /// </remarks>
    public interface IJoinRequests
    {
        /// <summary>A request to join arrived. Raised once for each request, in the order of arrival.</summary>
        event Action<JoinRequest>? Requested;

        /// <summary>
        /// A pending invitation arrived: one that the player has not accepted in the platform's window.
        /// The game answers it once. Raised once for each invitation,
        /// in the order of arrival, from the same update as <see cref="Requested"/>.
        /// </summary>
        event Action<PendingInvitation>? PendingReceived;
    }
}
