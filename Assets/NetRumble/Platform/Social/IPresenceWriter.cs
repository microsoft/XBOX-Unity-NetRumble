// NetRumble's seam for the player's rich presence: the line that tells friends what the player does in the game.
// Ported from Godot NetRumble services.gd, activity_service.gd,
// platform_session.gd and net_manager.gd.
#nullable enable

using System;

namespace NetRumble.Platform.Social
{
    /// <summary>
    /// What the player does in the game, as the player's presence tells it: the presence states of Godot NetRumble.
    /// </summary>
    /// <remarks>
    /// Each state names one text that Godot NetRumble sends. The adapter of a platform chooses what
    /// the platform shows for each state. Zero is not a state, so an unset value never reads as one.
    /// </remarks>
    public enum PresenceState : byte
    {
        /// <summary>The player is in the menus, with no session. Godot's text: "In the menus".</summary>
        InMenus = 1,

        /// <summary>
        /// The player plays Practice, and no match of it has run yet. Godot's text: "Practice match".
        /// </summary>
        PracticeMatch = 2,

        /// <summary>
        /// The player hosts a match of Host Match, and no match of
        /// the session has run yet. Godot's text: "Hosting a match".
        /// </summary>
        HostingMatch = 3,

        /// <summary>
        /// The player joined a hosted match, or a later round of a Quick Match,
        /// and no match of the session has run yet. Godot's text: "In a match".
        /// </summary>
        InMatch = 4,

        /// <summary>
        /// The player is in a matchmaking group of Quick Match,
        /// and no match of it has run yet. Godot's text: "In a matchmaking group".
        /// </summary>
        InMatchmakingGroup = 5,

        /// <summary>
        /// A match of the player's session runs or has run, until the session ends.
        /// Godot's text: "Playing", then the name of the game mode, such as "Playing Deathmatch".
        /// </summary>
        PlayingMatch = 6,
    }

    /// <summary>The one check of the values of <see cref="PresenceState"/>.</summary>
    public static class PresenceStates
    {
        /// <summary>True when <paramref name="state"/> is one of the states of <see cref="PresenceState"/>.</summary>
        public static bool IsState(PresenceState state)
            => state >= PresenceState.InMenus && state <= PresenceState.PlayingMatch;
    }

    /// <summary>
    /// NetRumble's seam for the signed-in player's rich presence: the line that the platform shows to the
    /// player's friends, in the friends list and on the player's card, about what the player does in the game.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter implements it over
    /// the rich presence of XBOX services, through Unity's GDK package.
    /// </para>
    /// <para>
    /// <b>Requests.</b> <see cref="Set"/> returns a <see cref="RequestId"/> at once,
    /// and starts no work of a service in the call. The writer answers each request exactly once,
    /// with <see cref="Completed"/>. The XBOX adapter ends a request with a failed
    /// <see cref="PlatformResult"/> while no XBOX user is signed in, or while the GDK does not run.
    /// </para>
    /// <para>
    /// <b>No limit of its own.</b> XBOX services limit each of their calls, and they try a call again within their own
    /// limits, so a request has no deadline here, and the writer tries no request again.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread. The writer raises
    /// <see cref="Completed"/> there, from its own update, and never while a call into the writer runs.
    /// </para>
    /// </remarks>
    public interface IPresenceWriter
    {
        /// <summary>Sets the player's presence to the line of this state, in place of the line before it.</summary>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="state"/> is not a state.</exception>
        RequestId Set(PresenceState state);

        /// <summary>A request ended, with its result. Raised once for each request.</summary>
        event Action<RequestId, PlatformResult>? Completed;
    }
}
