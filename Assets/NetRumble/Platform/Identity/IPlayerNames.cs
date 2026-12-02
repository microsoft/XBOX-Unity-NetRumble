// NetRumble's seam for the names of the other players in an online session: the gamertag of each confirmed Xbox ID.
// Ported from Godot NetRumble profile_service.gd.
#nullable enable

using System;
using System.Diagnostics.CodeAnalysis;
using NetRumble.Platform.Networking;

namespace NetRumble.Platform.Identity
{
    /// <summary>
    /// NetRumble's seam for the names of the other players in an online session: the gamertag of each
    /// player whose Xbox ID the services confirmed.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter will implement it over the PlayFab adapter's Party owner,
    /// which confirms the Xbox ID of each player, and over the profiles of XBOX services, which give
    /// the gamertag of a confirmed ID.
    /// </para>
    /// <para>
    /// <b>Confirmed IDs only.</b> The Xbox ID that a player sends about itself is a claim. The claim
    /// holds only when the PlayFab account that owns the Xbox ID is the entity that Party authenticated
    /// for the player. The seam gives an Xbox ID and a gamertag only for a confirmed ID. So a name that
    /// a player made up never shows as a gamertag, and a report or a profile never names the wrong
    /// player.
    /// </para>
    /// <para>
    /// <b>Reads.</b> The adapter reads the gamertags of new confirmed IDs in one batch, once for each
    /// ID, and keeps them for the session. So the screens can read a name in each frame, and no call to
    /// XBOX services runs in each frame. <see cref="NamesChanged"/> tells when a name arrived
    /// or went. A player's name goes when the player leaves the session.
    /// </para>
    /// <para>
    /// <b>Privacy.</b> An Xbox ID and a gamertag name a player. Never write them to a log.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread. The adapter raises
    /// <see cref="NamesChanged"/> there, from its own update, and never while a call into the adapter
    /// runs.
    /// </para>
    /// </remarks>
    public interface IPlayerNames
    {
        /// <summary>
        /// Gets the gamertag of another player in the session. False while the player's Xbox ID is not
        /// confirmed, while its gamertag has not arrived, and for a player who is not in the session.
        /// Allocates nothing.
        /// </summary>
        bool TryGetGamertag(PlayerKey player, [MaybeNullWhen(false)] out string gamertag);

        /// <summary>
        /// Gets the confirmed Xbox ID of another player in the session, as a decimal number, for a
        /// report or for the system's profile card. False while the ID is not confirmed, and for a player
        /// who is not in the session. Allocates nothing.
        /// </summary>
        bool TryGetXboxUserId(PlayerKey player, [MaybeNullWhen(false)] out string xboxUserId);

        /// <summary>A gamertag or a confirmed Xbox ID arrived or went. Read the names again.</summary>
        event Action? NamesChanged;
    }
}
