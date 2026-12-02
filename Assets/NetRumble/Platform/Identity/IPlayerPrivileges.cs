// NetRumble's seam for the player's XBOX privileges: a direct check, and the system's window that can fix a denial.
// Ported from Godot NetRumble privilege_service.gd.
#nullable enable

using System;

namespace NetRumble.Platform.Identity
{
    /// <summary>
    /// NetRumble's seam for the XBOX privileges of the signed-in player: a direct check, and the
    /// platform's window that can fix a denial.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter will implement it over Unity's GDK package.
    /// </para>
    /// <para>
    /// <b>The check.</b> <see cref="Check"/> asks the platform at once, and the adapter keeps no
    /// answer. So each online entry asks again, and a privilege that the player changed in the system's
    /// settings counts at once. A check that cannot run, with no XBOX platform or user, answers
    /// <see cref="PrivilegeOutcome.NotChecked"/>, and the game lets the player go on. A check whose call
    /// failed answers <see cref="PrivilegeOutcome.CheckFailed"/>, which the game treats as a denial.
    /// </para>
    /// <para>
    /// <b>The system's window.</b> <see cref="Resolve"/> shows the platform's window that can fix a
    /// denial, for example with a subscription or with the settings of a family group. The game cannot
    /// close that window, so the caller owns the deadline of its wait. When the caller stops waiting, it
    /// gives the request back with <see cref="Abandon"/>: the adapter then drops the answer, and it keeps
    /// what the window still uses until the window closes. A window that the player closed is not a
    /// failure of the game.
    /// </para>
    /// <para>
    /// <b>Requests.</b> <see cref="Resolve"/> returns a <see cref="RequestId"/> at once, and the window
    /// opens in the adapter's next update. The adapter answers each request exactly once with
    /// <see cref="ResolveCompleted"/>, from its own update, unless the caller abandoned it. An Ok answer
    /// means that the window reports the problem as fixed; <see cref="PlatformStatus.Canceled"/> means
    /// that the player closed it. In both cases, only a new <see cref="Check"/> tells whether the player
    /// has the privilege.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread. The adapter raises
    /// <see cref="ResolveCompleted"/> there, from its own update, and never while a call into the
    /// adapter runs.
    /// </para>
    /// </remarks>
    public interface IPlayerPrivileges
    {
        /// <summary>
        /// Checks one privilege of the signed-in player now. A check that cannot run, for example with
        /// no XBOX user or no platform, gives <see cref="PrivilegeOutcome.NotChecked"/>; a call that failed
        /// gives <see cref="PrivilegeOutcome.CheckFailed"/>. Neither throws.
        /// </summary>
        PrivilegeCheck Check(PlayerPrivilege privilege);

        /// <summary>
        /// Shows the platform's window that can fix a denial of <paramref name="privilege"/>. The answer
        /// comes through <see cref="ResolveCompleted"/>. Call it only after a check that
        /// <see cref="PrivilegeCheck.CanResolve"/>.
        /// </summary>
        RequestId Resolve(PlayerPrivilege privilege);

        /// <summary>
        /// Gives back a request of <see cref="Resolve"/> whose answer the caller no longer waits for. The
        /// window stays open until the player closes it, and the adapter drops its answer. The call starts
        /// no work. A second abandon of the same request does nothing, and so does an abandon of a request
        /// that has its answer, of an unknown request and of <see cref="RequestId.None"/>.
        /// </summary>
        void Abandon(RequestId request);

        /// <summary>
        /// A request of <see cref="Resolve"/> ended. Raised once for each request that was not abandoned.
        /// </summary>
        event Action<RequestId, PlatformResult>? ResolveCompleted;
    }
}
