// NetRumble's seam for recent players: the game adds the other players of each match to the player's list.
// Ported from Godot NetRumble activity_service.gd and platform_session.gd.
#nullable enable

using System;

namespace NetRumble.Platform.Social
{
    /// <summary>
    /// NetRumble's seam for the platform's list of players whom the signed-in player met in a match. The player
    /// finds them there later, also a player who left the match early.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter implements it over the recent players of XBOX services'
    /// multiplayer activity, through Unity's GDK package. Every match of the game is a free-for-all, so the adapter
    /// reports each meeting as an ordinary one, never as one with a team mate or an opponent.
    /// </para>
    /// <para>
    /// <b>A batch, then one send.</b> <see cref="Add"/> only adds a player to the adapter's batch, with no call of a
    /// service, so the game can add each player of a match at its start. <see cref="Flush"/> sends the batch with
    /// one call. XBOX services limit each of their calls, so a send has no deadline here.
    /// </para>
    /// <para>
    /// <b>Confirmed IDs only.</b> Add only an Xbox user ID that the services confirmed for the other player, never
    /// the ID that a player claims about itself. An Xbox user ID names a player, so never write it to a log.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread. The adapter raises <see cref="FlushCompleted"/>
    /// there, from its own update, and never while a call into the adapter runs.
    /// </para>
    /// </remarks>
    public interface IRecentPlayers
    {
        /// <summary>
        /// Adds another player of the match to the batch, by the Xbox user ID that the services confirmed, as a
        /// decimal number. Starts no call of a service.
        /// </summary>
        void Add(string confirmedXboxUserId);

        /// <summary>
        /// Sends the batch, and starts a new empty batch. Returns <see cref="RequestId.None"/>, and sends nothing,
        /// while the batch is empty. Else the adapter answers the request once, with <see cref="FlushCompleted"/>.
        /// </summary>
        RequestId Flush();

        /// <summary>
        /// A send ended, with its result. Raised once for each request that <see cref="Flush"/> returned.
        /// </summary>
        event Action<RequestId, PlatformResult>? FlushCompleted;
    }
}
