// The Practice side of the play flow: the local player against bots on this device, no network, and its match's start.
// Ported from Godot NetRumble lobby_screen.gd and net_manager.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core;
using NetRumble.Core.Net;
using NetRumble.Core.Tuning;
using NetRumble.Game.Profile;

namespace NetRumble.Screens.Flow
{
    /// <summary>The lobby of a Practice match: the local player against bots on this device, with no network.</summary>
    /// <remarks>
    /// <para>
    /// The bots are always ready, so the match starts as soon as the local player is ready. The
    /// player picks from no bots to <see cref="MatchPeers.MaxPracticeBots"/>. Each bot keeps its own name.
    /// </para>
    /// <para>
    /// The lobby starts from the player's settings: the ship style, the colour and the number of bots, as in Godot.
    /// The local player gets the look first, so each bot takes a colour that nobody has.
    /// A colour that another player has is not free, so the player can always tell which ship is theirs.
    /// Each choice goes back into the settings, and the play flow's runner saves them.
    /// </para>
    /// <para>
    /// The local player hosts Practice, so the player's power-up frequency rules its matches.
    /// </para>
    /// <para>
    /// Practice is offline, so its match freezes while the game is constrained, and it never ends by
    /// itself: only the player leaves it.
    /// </para>
    /// </remarks>
    internal sealed class PracticeSession : IPlaySession, IPlayBots
    {
        private readonly OfflineMatchNetwork _network;
        private readonly PlayerSettings _settings;
        private readonly List<PlayerState> _players = new List<PlayerState>();

        /// <param name="playerName">The signed-in player's name.</param>
        /// <param name="rules">The rules of the session's matches, which the start-up gives.</param>
        /// <param name="settings">The player's settings, which the lobby starts from and keeps the choices in.</param>
        public PracticeSession(string playerName, GameModeConfig rules, PlayerSettings settings)
        {
            if (string.IsNullOrWhiteSpace(playerName))
            {
                throw new ArgumentException("Practice needs the player's name.", nameof(playerName));
            }

            Rules = rules ?? throw new ArgumentNullException(nameof(rules));
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            Local = new PlayerState
            {
                DisplayName = playerName,
                ShipStyleId = settings.ShipStyle,
                ShipColorId = settings.ShipColour,
            };
            _network = new OfflineMatchNetwork(Local);
            _network.SyncPracticeBots(settings.PracticeOpponents);
            ReadPlayers();
        }

        // Practice changes only through the flow's own requests, so it raises no change of its own.
        event Action? IPlaySession.Changed
        {
            add
            {
            }

            remove
            {
            }
        }

        /// <summary>The rules of the session's matches.</summary>
        public GameModeConfig Rules { get; }

        /// <summary>The local player.</summary>
        public PlayerState Local { get; }

        /// <summary>The players in the order of the roster: the local player first, then the bots.</summary>
        public IReadOnlyList<PlayerState> Players => _players;

        /// <summary>The number of roster slots that the lobby shows: one for each player.</summary>
        public int Capacity => _players.Count;

        /// <summary>What the status line of the lobby says.</summary>
        public LobbyStatus Status => Local.IsReady ? LobbyStatus.StartingPractice : LobbyStatus.PressReady;

        /// <summary>
        /// The power-up frequency of the matches: the local player's setting, because the local player hosts.
        /// </summary>
        public float PowerUpFrequency => _settings.PowerUpFrequency;

        /// <summary>Practice takes no player by a code, so it shows none.</summary>
        public string JoinCode => string.Empty;

        /// <summary>The number of bots.</summary>
        public int Count => _network.BotCount;

        /// <summary>Practice is offline, so its match freezes while the game is constrained.</summary>
        public bool PausesWhenConstrained => true;

        /// <summary>Practice never ends by itself.</summary>
        public bool HasEnded => false;

        /// <summary>The bots: Practice picks their number.</summary>
        IPlayBots? IPlaySession.Bots => this;

        /// <summary>
        /// Sets the number of bots, from none to
        /// <see cref="MatchPeers.MaxPracticeBots"/>, and keeps it in the settings.
        /// </summary>
        public void SetCount(int count)
        {
            var bots = Math.Clamp(count, 0, MatchPeers.MaxPracticeBots);
            _network.SyncPracticeBots(bots);
            _settings.SetPracticeOpponents(bots);
            ReadPlayers();
        }

        /// <summary>Makes the local player ready, or not ready.</summary>
        public void ToggleReady() => _network.PublishLocalReady(!Local.IsReady);

        /// <summary>Gives the local player a ship style and a colour, and keeps them in the settings.</summary>
        public void ChooseLook(int colour, int style)
        {
            _network.PublishLocalAppearance(colour, style);
            _settings.SetShipColour(colour);
            _settings.SetShipStyle(style);
        }

        /// <summary>True when another player has the colour.</summary>
        public bool IsColourTakenByOther(int colour)
        {
            foreach (var player in _players)
            {
                if (!player.IsLocalPlayer && player.ShipColorId == colour)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The match starts as soon as the local player is ready, because the bots always are,
        /// on the network of Practice. A match of Practice has no gate of chosen players.
        /// </summary>
        public bool TryTakeMatchStart(out IMatchNetwork network, out IFirstMatchCohort? firstMatchCohort)
        {
            network = _network;
            firstMatchCohort = null;
            return Local.IsReady;
        }

        /// <summary>
        /// The match did not begin: the player is not ready again, so the next update does not try at once.
        /// </summary>
        public void MatchDidNotBegin() => ToggleReady();

        /// <summary>Clears the scores, and makes the local player not ready, for the next match.</summary>
        public void ReturnToLobby() => _network.ResetForNextMatch();

        /// <summary>Practice holds no service, so its leave has nothing to end.</summary>
        public void Leave()
        {
        }

        private void ReadPlayers()
        {
            _players.Clear();
            _players.AddRange(_network.SortedPlayers());
        }
    }
}
