// The start of an online match: the one rule for when a hosted match or a later round may start, and the start's value.
// Ported from Godot NetRumble lobby_screen.gd and net_manager.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core.Net;
using NetRumble.Core.Tuning;
using NetRumble.Platform.Networking;

namespace NetRumble.Core
{
    /// <summary>
    /// The start rule of an online match: enough players, not too many, and each one ready. Host Match
    /// and each later round of a Quick Match use it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The host starts a match as soon as the rule holds, with no Start button, as Godot's lobby does. A
    /// player still reading the results of the last match is not ready, so the rule also waits for each
    /// player to come back.
    /// </para>
    /// <para>
    /// The rule reads the roster of the match network, never the lobby's members: the host decides who
    /// plays at its door.
    /// </para>
    /// </remarks>
    public readonly struct StartRule
    {
        /// <summary>The fewest players that a hosted match starts with: a host alone does not start one.</summary>
        public const int HostMatchMinimum = 2;

        /// <param name="minimum">The fewest players that the match starts with. At least 1.</param>
        /// <param name="maximum">The most players that the match starts with.
        /// At least <paramref name="minimum"/>.</param>
        /// <exception cref="ArgumentOutOfRangeException">A limit is out of its range.</exception>
        public StartRule(int minimum, int maximum)
        {
            if (minimum < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(minimum), "A match starts with one player or more.");
            }

            if (maximum < minimum)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maximum),
                    "The most players of a match is at least its fewest.");
            }

            Minimum = minimum;
            Maximum = maximum;
        }

        /// <summary>The fewest players that the match starts with.</summary>
        public int Minimum { get; }

        /// <summary>The most players that the match starts with.</summary>
        public int Maximum { get; }

        /// <summary>
        /// The rule of a hosted match: from <see cref="HostMatchMinimum"/> players to the game mode's player count.
        /// </summary>
        /// <exception cref="ArgumentNullException">The game mode is null.</exception>
        public static StartRule ForHostMatch(GameModeConfig mode)
            => new StartRule(HostMatchMinimum, (mode ?? throw new ArgumentNullException(nameof(mode))).PlayerCount);

        /// <summary>
        /// The rule of a later round of a Quick Match: from the fewest players of a match to the group's capacity.
        /// </summary>
        /// <exception cref="ArgumentNullException">The tuning is null.</exception>
        public static StartRule ForQuickMatch(MatchmakingTuning tuning)
            => tuning is null
                ? throw new ArgumentNullException(nameof(tuning))
                : new StartRule(tuning.MinMatchSize, tuning.Capacity);

        /// <summary>
        /// True when the roster holds <see cref="Minimum"/> to
        /// <see cref="Maximum"/> players, and each one is ready. Allocates nothing.
        /// </summary>
        /// <exception cref="ArgumentNullException">The roster is null.</exception>
        public bool Allows(PlayerRoster players)
        {
            if (players is null)
            {
                throw new ArgumentNullException(nameof(players));
            }

            if (players.Count < Minimum || players.Count > Maximum)
            {
                return false;
            }

            foreach (var player in players)
            {
                if (!player.IsReady)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// A match that an online session committed to: the start path starts it now, on this network. The
    /// first match of a Quick Match carries, for its host, the gate of its chosen players.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Host Match and Quick Match raise one for each match that they start, on the host when it commits
    /// and on each other player when it follows the host's start. The start path makes the match from
    /// it, as for any other match. Only the host of a Quick Match's first match takes a gate: its
    /// <see cref="MatchDirector"/> starts that match with exactly the chosen players.
    /// </para>
    /// <para>
    /// The keys name players. Never write them to a log.
    /// </para>
    /// </remarks>
    public sealed class MatchStart
    {
        private readonly PlayerKey[] _players;

        internal MatchStart(int round, IMatchNetwork network, IFirstMatchCohort? firstMatchCohort, PlayerKey[] players)
        {
            Round = round;
            Network = network;
            FirstMatchCohort = firstMatchCohort;
            _players = (PlayerKey[])players.Clone();
        }

        /// <summary>The round of the session: 0 for the first match.</summary>
        public int Round { get; }

        /// <summary>The match network of the session.</summary>
        public IMatchNetwork Network { get; }

        /// <summary>
        /// The host's gate of a Quick Match's first match;
        /// null on every other player, for every later round, and for Host Match.
        /// </summary>
        public IFirstMatchCohort? FirstMatchCohort { get; }

        /// <summary>
        /// The players that a Quick Match's first match starts with;
        /// empty for every other match, whose players are the network's.
        /// </summary>
        public IReadOnlyList<PlayerKey> Players => _players;
    }
}
