// NetRumble's seam for the connection string of the player's lobby: the text that lets an invited player join it.
// Ported from Godot NetRumble platform_session.gd and invite_router.gd.
#nullable enable

using System;

namespace NetRumble.Platform.Networking
{
    /// <summary>
    /// NetRumble's seam for the connection string of a lobby that the player is in. The player's activity offers
    /// it to friends, and the game compares it with an invitation that names the lobby that the player is in
    /// already.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter implements it over the PlayFab adapter's lobbies. A connection
    /// string lets its holder join the lobby, so give it only to players whom the player invites or who follow the
    /// player, and never write it to a log.
    /// </para>
    /// <para>
    /// <b>No allocation.</b> <see cref="TryCopy"/> copies into a buffer that the caller owns, so the game can
    /// compare a connection string in any frame without a new string. A buffer of <see cref="MaxLength"/>
    /// characters holds every connection string.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    public interface ILobbyConnectionStrings
    {
        /// <summary>The most characters of a connection string. A buffer of this length holds every one.</summary>
        int MaxLength { get; }

        /// <summary>
        /// Copies the connection string of a lobby that the player is in. False, with a length of 0, when the
        /// player is not in the lobby, when the lobby's view has not arrived yet, or when the buffer is too short.
        /// Allocates nothing.
        /// </summary>
        bool TryCopy(LobbyHandle lobby, Span<char> destination, out int length);
    }
}
