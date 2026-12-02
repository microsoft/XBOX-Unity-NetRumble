// What Host Match and Join Match need from the start-up: the build, mode, player's row, match codes and diagnostics.
// Ported from Godot NetRumble net_manager.gd and party_service.gd.
#nullable enable

using System;
using NetRumble.Core.Diagnostics;
using NetRumble.Core.Net;
using NetRumble.Core.Tuning;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Online
{
    /// <summary>
    /// What Host Match and Join Match need from the start-up: this build, the game mode of a hosted
    /// match, the local player's row, the code of each new match, the diagnostics of the match
    /// networks and those of the checks of a hosted lobby.
    /// </summary>
    public sealed class OnlineSessionSetup
    {
        private readonly Func<PlayerState> _newLocalPlayer;
        private readonly Func<JoinCode> _newJoinCode;

        /// <param name="buildId">This build, for the search properties
        /// of a hosted lobby and the network's handshake.</param>
        /// <param name="gameMode">The game mode of a hosted match.
        /// Its player count is the size of the lobby and of the session.</param>
        /// <param name="newLocalPlayer">
        /// Makes a new row of the local player, with its name and the look of its ship, for each new match
        /// network. Each call returns a new row.
        /// </param>
        /// <param name="newJoinCode">
        /// Makes the code of each new hosted match, from random bytes (<see cref="JoinCode.FromRandomBytes"/>).
        /// Each call returns a new code.
        /// </param>
        /// <param name="diagnostics">Where the match networks leave their breadcrumbs.</param>
        /// <param name="lobbyDiagnostics">Where a hosted session
        /// tells what each check of its lobby read and found.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ArgumentException">The build ID is empty.</exception>
        public OnlineSessionSetup(
            BuildId buildId,
            GameModeConfig gameMode,
            Func<PlayerState> newLocalPlayer,
            Func<JoinCode> newJoinCode,
            IMatchDiagnostics diagnostics,
            IHostedSessionDiagnostics lobbyDiagnostics)
        {
            if (buildId.IsEmpty)
            {
                throw new ArgumentException("An online session needs this build's ID.", nameof(buildId));
            }

            BuildId = buildId;
            GameMode = gameMode ?? throw new ArgumentNullException(nameof(gameMode));
            _newLocalPlayer = newLocalPlayer ?? throw new ArgumentNullException(nameof(newLocalPlayer));
            _newJoinCode = newJoinCode ?? throw new ArgumentNullException(nameof(newJoinCode));
            Diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
            LobbyDiagnostics = lobbyDiagnostics ?? throw new ArgumentNullException(nameof(lobbyDiagnostics));
        }

        /// <summary>This build.</summary>
        public BuildId BuildId { get; }

        /// <summary>The game mode of a hosted match.</summary>
        public GameModeConfig GameMode { get; }

        /// <summary>Where the match networks leave their breadcrumbs.</summary>
        public IMatchDiagnostics Diagnostics { get; }

        /// <summary>Where a hosted session tells what each check of its lobby read and found.</summary>
        public IHostedSessionDiagnostics LobbyDiagnostics { get; }

        /// <summary>A new row of the local player, for a new match network.</summary>
        /// <exception cref="InvalidOperationException">The start-up's factory gave no row.</exception>
        internal PlayerState NewLocalPlayer()
            => _newLocalPlayer()
                ?? throw new InvalidOperationException("The start-up gave no row for the local player.");

        /// <summary>The code of a new hosted match.</summary>
        /// <exception cref="InvalidOperationException">The start-up's factory gave no code.</exception>
        internal JoinCode NewJoinCode()
        {
            var code = _newJoinCode();
            return code.IsEmpty ? throw new InvalidOperationException("The start-up gave no join code.") : code;
        }
    }

    /// <summary>
    /// What Host Match and Join Match use for every opening and session: the services, the clock, the
    /// device's connection and the setup.
    /// </summary>
    /// <remarks>The start-up makes one for each signed-in player, and gives it to <see cref="HostAndJoin"/>.</remarks>
    public sealed class OnlineContext
    {
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public OnlineContext(
            MultiplayerServices services,
            IMonotonicClock clock,
            IConnectivity connectivity,
            OnlineSessionSetup setup)
        {
            Services = services ?? throw new ArgumentNullException(nameof(services));
            Clock = clock ?? throw new ArgumentNullException(nameof(clock));
            Connectivity = connectivity ?? throw new ArgumentNullException(nameof(connectivity));
            Setup = setup ?? throw new ArgumentNullException(nameof(setup));
        }

        internal MultiplayerServices Services { get; }

        internal IMonotonicClock Clock { get; }

        internal IConnectivity Connectivity { get; }

        internal OnlineSessionSetup Setup { get; }
    }
}
