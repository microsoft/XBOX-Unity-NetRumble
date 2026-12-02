// NetRumble's seam for the platform's invitation window: the player picks friends, and the platform invites them.
// Ported from Godot NetRumble activity_service.gd and lobby_screen.gd.
#nullable enable

using System;

namespace NetRumble.Platform.Social
{
    /// <summary>
    /// NetRumble's seam for the platform's window that sends game invitations. The player picks friends in the
    /// window, and the platform sends each one an invitation to the player's match.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter implements it over the invitation window of Unity's GDK
    /// package. The platform owns the picker and the sending. It takes the way into the match from the player's
    /// published activity, so the game gives the window nothing but the signed-in player: publish the activity
    /// first (<see cref="IActivityWriter"/>).
    /// </para>
    /// <para>
    /// <b>Requests.</b> <see cref="Show"/> returns a <see cref="RequestId"/> at once, and opens no window in the
    /// call. The adapter answers each request exactly once, with <see cref="Closed"/>, after the player closes the
    /// window, or when the window could not open. The player answers the window, so it has no deadline.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread. The adapter raises <see cref="Closed"/> there,
    /// from its own update, and never while a call into the adapter runs.
    /// </para>
    /// </remarks>
    public interface IInviteWindow
    {
        /// <summary>Opens the platform's window that sends game invitations, for the signed-in player.</summary>
        RequestId Show();

        /// <summary>
        /// The window closed, or it could not open. Raised once for each request. A player who closes the window
        /// without an invitation gives <see cref="PlatformStatus.Canceled"/>, which is not an error.
        /// </summary>
        event Action<RequestId, PlatformResult>? Closed;
    }
}
