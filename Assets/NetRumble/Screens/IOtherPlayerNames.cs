// The names of the other players of an online session, for the one function that makes every player name on screen.
#nullable enable

using System.Diagnostics.CodeAnalysis;
using NetRumble.Core;

namespace NetRumble.Screens
{
    /// <summary>
    /// The names of the other players of the online session that runs,
    /// for <see cref="ScreenText.PlayerName(PlayerState)"/>: the gamertag of a player whose Xbox ID XBOX services
    /// confirmed, and the number of the neutral label of every other player of the session. Also the confirmed Xbox
    /// ID behind a gamertag that shows, for the player's gamer picture beside it (<see cref="PlayerPictures"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A name that a player's game claims is never a name here. A screen gets no name from this interface: it calls
    /// <see cref="ScreenText.PlayerName(PlayerState)"/>, which masks a gamertag in a run that masks identities.
    /// </para>
    /// <para>
    /// A gamertag and an Xbox ID name a player: never write them to a log.
    /// Call the members on the game's main thread. They allocate nothing.
    /// </para>
    /// </remarks>
    public interface IOtherPlayerNames
    {
        /// <summary>
        /// Gets the confirmed gamertag of another player of the session. False while XBOX services have not
        /// confirmed the player, while the gamertag has not arrived, and for a player of no online session.
        /// </summary>
        bool TryGetGamertag(PlayerState player, [MaybeNullWhen(false)] out string gamertag);

        /// <summary>
        /// Gets the number of the neutral label of another player of the session: the player's place among the
        /// people of the session in the order of its roster, from 1. False for a player of no online session.
        /// </summary>
        bool TryGetLabelNumber(PlayerState player, out int number);

        /// <summary>
        /// Gets the confirmed Xbox ID of another player of the session, as a decimal number,
        /// only while the player's confirmed gamertag shows: for the gamer picture beside that name, so a picture
        /// never shows beside a neutral label. False in each case in which <see cref="TryGetGamertag"/> is false.
        /// </summary>
        bool TryGetXboxUserId(PlayerState player, [MaybeNullWhen(false)] out string xboxUserId);
    }

    /// <summary>The names of a game with no online play: no other player has a name or a label.</summary>
    public sealed class NoOtherPlayerNames : IOtherPlayerNames
    {
        private NoOtherPlayerNames()
        {
        }

        /// <summary>The one instance.</summary>
        public static NoOtherPlayerNames Instance { get; } = new NoOtherPlayerNames();

        /// <inheritdoc />
        public bool TryGetGamertag(PlayerState player, [MaybeNullWhen(false)] out string gamertag)
        {
            gamertag = null;
            return false;
        }

        /// <inheritdoc />
        public bool TryGetLabelNumber(PlayerState player, out int number)
        {
            number = 0;
            return false;
        }

        /// <inheritdoc />
        public bool TryGetXboxUserId(PlayerState player, [MaybeNullWhen(false)] out string xboxUserId)
        {
            xboxUserId = null;
            return false;
        }
    }
}
