// The session that a play flow runs: Practice on this device, or the online Host Match, Join Match or Quick Match.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using NetRumble.Core;
using NetRumble.Core.Net;
using NetRumble.Core.Tuning;

namespace NetRumble.Screens.Flow
{
    /// <summary>
    /// The session that a play flow runs: the lobby's facts, the player's requests,
    /// and the start and the end of each match. <see cref="PracticeSession"/> runs Practice on this device;
    /// the online sessions run Host Match and Join Match, or Quick Match.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The play flow is the one state machine of the screens: the lobby, a match,
    /// its results, and the lobby again. The session gives it the facts that differ:
    /// who plays, what the status line says, when a match starts, and whether the session ended by itself.
    /// The flow reads them only in its update, so a session changes no screen during the command of another screen.
    /// </para>
    /// <para>
    /// Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    internal interface IPlaySession
    {
        /// <summary>
        /// Something that the lobby shows changed outside the flow's own requests, such as another player's Ready.
        /// </summary>
        event Action? Changed;

        /// <summary>The rules of the matches.</summary>
        GameModeConfig Rules { get; }

        /// <summary>The power-up frequency of the matches: the setting of the player who hosts them.</summary>
        float PowerUpFrequency { get; }

        /// <summary>The players in the order of the roster.</summary>
        IReadOnlyList<PlayerState> Players { get; }

        /// <summary>The number of roster slots that the lobby shows.</summary>
        int Capacity { get; }

        /// <summary>What the status line of the lobby says.</summary>
        LobbyStatus Status { get; }

        /// <summary>The join code that the lobby shows, or empty when the session shows none.</summary>
        string JoinCode { get; }

        /// <summary>The local player's row, for the look of the ship.</summary>
        PlayerState Local { get; }

        /// <summary>The bots of the session, or null when the session has none: only Practice has bots.</summary>
        IPlayBots? Bots { get; }

        /// <summary>
        /// True when the match freezes while the game is constrained:
        /// Practice is offline, so its match can wait. An online match goes on for every player.
        /// </summary>
        bool PausesWhenConstrained { get; }

        /// <summary>
        /// True once the session ended by itself, for example when the host left.
        /// The flow then ends, and the main menu shows again. Practice never ends by itself.
        /// </summary>
        bool HasEnded { get; }

        /// <summary>True when another player has the colour, so the local player cannot take it.</summary>
        bool IsColourTakenByOther(int colour);

        /// <summary>Gives the local player a ship colour and a style.</summary>
        void ChooseLook(int colour, int style);

        /// <summary>Makes the local player ready, or not ready.</summary>
        void ToggleReady();

        /// <summary>
        /// Takes the start of a match, once: true when the session starts a match now,
        /// with the network of the match and, for the host of a Quick Match's first match only,
        /// the gate of its chosen players (else null). The flow asks only in its lobby.
        /// </summary>
        bool TryTakeMatchStart(
            [MaybeNullWhen(false)] out IMatchNetwork network,
            out IFirstMatchCohort? firstMatchCohort);

        /// <summary>The match of a start did not begin on this device, because it could not be made.</summary>
        void MatchDidNotBegin();

        /// <summary>
        /// The player is back in the lobby after the results: the next match needs its players to be ready again.
        /// </summary>
        void ReturnToLobby();

        /// <summary>The player leaves the session for the main menu.</summary>
        void Leave();
    }

    /// <summary>The bots of a session: only Practice has them.</summary>
    internal interface IPlayBots
    {
        /// <summary>The number of bots.</summary>
        int Count { get; }

        /// <summary>Sets the number of bots, from none to the most that the session takes.</summary>
        void SetCount(int count);
    }
}
