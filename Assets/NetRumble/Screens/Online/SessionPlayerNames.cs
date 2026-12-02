// The names of the other players of an online session: confirmed gamertags with their Xbox IDs, or numbered labels.
#nullable enable

using System;
using System.Diagnostics.CodeAnalysis;
using NetRumble.Core;
using NetRumble.Core.Online;
using NetRumble.Platform.Identity;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The names of the other players of the online session that runs, Host Match and Join Match or Quick Match,
    /// for the one function that makes every player name on screen (<see cref="ScreenText.PlayerName(PlayerState)"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// A row of the session's roster is a player of its match network.
    /// The session knows the key of each row from the player's authenticated Party endpoint,
    /// and <see cref="IPlayerNames"/> gives the gamertag of a key once XBOX services confirmed the player.
    /// Until then, the player has a neutral label with a number: the player's place among the people of the
    /// session in the order of its roster, which puts the host first and the others by their network's peer ID.
    /// Every device orders the same roster the same way, so the label is the same on each screen that shows the player.
    /// </para>
    /// <para>
    /// A name that a player's game claims is never a name here, because only an Xbox ID that XBOX services confirmed
    /// proves who the player is. The confirmed Xbox ID of a player comes out only while the player's gamertag shows,
    /// for the gamer picture beside it. A gamertag and an Xbox ID name a player: never write them to a log.
    /// </para>
    /// <para>
    /// The parts of online play make it once, with the online sessions of the player. Only one runs at a time,
    /// so it asks the session whose network holds the player. It reads that session when a screen asks,
    /// so it keeps nothing of a session that ended. Call it on the game's main thread. It allocates nothing.
    /// </para>
    /// </remarks>
    internal sealed class SessionPlayerNames : IOtherPlayerNames
    {
        private readonly IOnlineRoster[] _sessions;
        private readonly IPlayerNames _names;

        /// <param name="sessions">The online sessions of the player,
        /// whose session that runs gives each row its key.</param>
        /// <param name="names">The gamertags of the confirmed players.</param>
        public SessionPlayerNames(IOnlineRoster[] sessions, IPlayerNames names)
        {
            _sessions = (IOnlineRoster[])(sessions ?? throw new ArgumentNullException(nameof(sessions))).Clone();
            _names = names ?? throw new ArgumentNullException(nameof(names));

            foreach (var session in _sessions)
            {
                if (session is null)
                {
                    throw new ArgumentException("Each online session is set.", nameof(sessions));
                }
            }
        }

        /// <inheritdoc />
        public bool TryGetGamertag(PlayerState player, [MaybeNullWhen(false)] out string gamertag)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            if (SessionOf(player) is { } session
                && session.TryGetPlayerKey(player.PeerId, out var key)
                && _names.TryGetGamertag(key, out var confirmed))
            {
                gamertag = confirmed;
                return true;
            }

            gamertag = null;
            return false;
        }

        /// <inheritdoc />
        public bool TryGetLabelNumber(PlayerState player, out int number)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            number = 0;

            if (SessionOf(player)?.Network is not { } network)
            {
                return false;
            }

            // The place in the roster's order: the people of the session
            // by their peer ID, so the host, peer 1, comes first.
            number = 1;

            foreach (var other in network.Players)
            {
                if (!other.IsBot && other.PeerId < player.PeerId)
                {
                    number++;
                }
            }

            return true;
        }

        /// <inheritdoc />
        public bool TryGetXboxUserId(PlayerState player, [MaybeNullWhen(false)] out string xboxUserId)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            // The same key as the gamertag's, so the picture belongs to the name that shows.
            if (SessionOf(player) is { } session
                && session.TryGetPlayerKey(player.PeerId, out var key)
                && _names.TryGetGamertag(key, out _)
                && _names.TryGetXboxUserId(key, out var confirmed))
            {
                xboxUserId = confirmed;
                return true;
            }

            xboxUserId = null;
            return false;
        }

        // The session that runs and whose network holds the player, or null.
        private IOnlineRoster? SessionOf(PlayerState player)
        {
            foreach (var session in _sessions)
            {
                if (session.Network is { } network && network.Players.Contains(player.PeerId))
                {
                    return session;
                }
            }

            return null;
        }
    }
}
