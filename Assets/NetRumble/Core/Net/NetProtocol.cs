// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Platform/Networking/NRProtocol.cs at ff49202 (MIT).
// Ported from Godot NetRumble nr_protocol.gd.
#nullable enable

using System;
using System.Globalization;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Net
{
    /// <summary>
    /// The version of the network protocol that this build speaks, and the limits of its
    /// messages.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble for Unity does not play with Godot NetRumble or MonoGame NetRumble.
    /// It has its own message format and its own version numbers,
    /// and it keeps Godot NetRumble's version rules: a missing version is a mismatch, and a
    /// mismatch blocks the join with a reason that the player can read.
    /// </para>
    /// <para>
    /// Every message header carries <see cref="WireVersion"/>. The lobby's search
    /// properties carry <see cref="VersionString"/>, <see cref="GameId"/> and the build ID
    /// (<see cref="LobbySearch"/>). The identity handshake carries the version in its header
    /// and the build ID in its first field.
    /// </para>
    /// </remarks>
    public static class NetProtocol
    {
        /// <summary>The protocol revision.</summary>
        /// <remarks>
        /// Raise it when the layout or the meaning of any message changes. Version 1 is the
        /// first NetRumble for Unity protocol.
        /// </remarks>
        public const ushort WireVersion = 3;

        /// <summary>
        /// The game's name in lobby search, so that a search never finds a lobby of another
        /// NetRumble variant on a shared PlayFab title.
        /// </summary>
        public const string GameId = "netrumble-unity";

        /// <summary>The largest message, header included.</summary>
        public const int MaxMessageBytes = MatchTransport.MaxMessageBytes;

        /// <summary>The longest display name on the wire, in UTF-8 bytes.</summary>
        /// <remarks>An XBOX modern gamertag with its suffix fits with room to spare.</remarks>
        public const int MaxDisplayNameBytes = 64;

        /// <summary>
        /// The most players that any message can list. A session holds at most the game
        /// mode's player count, 4 for Deathmatch.
        /// </summary>
        public const int MaxPlayers = 8;

        /// <summary>The version as the lobby publishes it and a joiner compares it.</summary>
        public static string VersionString { get; } = WireVersion.ToString(CultureInfo.InvariantCulture);

        /// <summary>
        /// Whether a version token from a lobby or a peer can play with this build. An empty
        /// token never can: a build with no version check publishes nothing, so a missing
        /// version is a mismatch.
        /// </summary>
        public static bool IsCompatible(string? other)
            => !string.IsNullOrEmpty(other) && string.Equals(other, VersionString, StringComparison.Ordinal);
    }
}
