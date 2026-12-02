// The cleanup that a multiplayer service still owes after its callers let go.
// Ported from Godot NetRumble matchmaking_flow.gd,
// matchmaking.md and platform-services.md.
#nullable enable

namespace NetRumble.Platform
{
    /// <summary>
    /// The cleanup that a multiplayer service still owes: work and objects that no caller waits
    /// for or holds any more, but that are not gone yet.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The lobby, Party network and match ticket services each report their own debt. The debt
    /// is any of these:
    /// </para>
    /// <list type="bullet">
    /// <item><description>
    /// A request that its caller abandoned, or that timed out, while its native work still runs,
    /// or while a lobby or a network that it made is not left yet.
    /// </description></item>
    /// <item><description>
    /// A lobby or a network whose leave failed, or timed out before the service answered.
    /// </description></item>
    /// <item><description>
    /// A released ticket that the service has not freed yet, for example because its cancel has no
    /// answer.
    /// </description></item>
    /// </list>
    /// <para>
    /// A failed answer does not prove that an object is gone, so a failed leave stays owed. Only
    /// two things end a debt: a leave or a release that the service confirmed, of an object that has
    /// settled; or a confirmed restart of the multiplayer services
    /// (<see cref="Networking.IMultiplayerRestart"/>), which ends every debt from before it.
    /// </para>
    /// <para>
    /// <b>When the debt changes.</b> A hand-over registers its debt at once: inside the call to
    /// <see cref="IServiceRequests.Abandon"/> or <c>IMatchTickets.Release</c>, before any update,
    /// <see cref="OwesCleanup"/> becomes true. So a check right after a hand-over sees the debt, for
    /// example the check of another online entry while a flow retires. The native work and every
    /// notice of its end wait for the service's own update. A debt ends only there, on one of the
    /// two confirmations above.
    /// </para>
    /// <para>
    /// The debt is a state, not an event, so read it whenever a decision needs it. Read it on the
    /// game's main thread.
    /// </para>
    /// </remarks>
    public interface IServiceCleanup
    {
        /// <summary>True while the service owes any cleanup.</summary>
        bool OwesCleanup { get; }
    }
}
