// The control that the owner of a play lobby publishes: the round, the phase and the first match's players.
// Ported from Godot NetRumble party_service.gd and matchmaking.md.
#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using NetRumble.Core.Net;
using NetRumble.Core.Tuning;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    /// <summary>
    /// The control of a matched lobby: the lobby of a match that the matchmaking service arranged.
    /// Its owner publishes it in one checked update of lobby properties.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Three shapes are valid, and each factory makes one of them:
    /// </para>
    /// <list type="bullet">
    /// <item>round 0 and <see cref="SessionPhase.Bootstrap"/>: the players arrive, and nobody is chosen yet;</item>
    /// <item>round 0 and <see cref="SessionPhase.Starting"/>: the first match starts with the chosen
    /// players, from the smallest match to a full group (<see cref="MatchmakingTuning"/>), under a start
    /// generation of 1 or more;</item>
    /// <item>round 1 or more and <see cref="SessionPhase.RematchGathering"/> or <see cref="SessionPhase.Gameplay"/>:
    /// a later round, with nobody chosen.</item>
    /// </list>
    /// <para>
    /// The reader refuses every other shape. The match ID and the keys name the match and its
    /// players. Never write them to a log: <see cref="ToString"/> shows only the round, the phase
    /// and the number of chosen players.
    /// </para>
    /// </remarks>
    public sealed class ArrangedControl
    {
        private readonly RoundFields _round;

        private ArrangedControl(string matchId, RoundFields round)
        {
            MatchId = matchId;
            _round = round;
        }

        /// <summary>The ID of the match. Never write it to a log.</summary>
        public string MatchId { get; }

        /// <summary>The round: 0 for the first match, then one more at each return to the lobby.</summary>
        public int Round => _round.Round;

        /// <summary>The lobby's phase.</summary>
        public SessionPhase Phase => _round.Phase;

        /// <summary>The start generation of the first match: 1 or more once its players are chosen, else 0.</summary>
        public int StartGeneration => _round.StartGeneration;

        /// <summary>
        /// The players that the first match starts with, in the order of <see cref="PlayerKey.CompareTo"/>.
        /// </summary>
        public ReadOnlySpan<PlayerKey> StartMembers => _round.StartMembers;

        /// <summary>Round 0, while the players arrive.</summary>
        /// <exception cref="ArgumentException">The match ID is empty.</exception>
        public static ArrangedControl Bootstrap(string matchId)
            => new ArrangedControl(
                LobbyControls.RequireMatchId(matchId),
                RoundFields.Unchosen(0, SessionPhase.Bootstrap));

        /// <summary>Round 0, when the first match starts with <paramref name="startMembers"/>.</summary>
        /// <exception cref="ArgumentNullException"><paramref name="tuning"/>
        /// or <paramref name="startMembers"/> is null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The start generation is below 1.</exception>
        /// <exception cref="ArgumentException">
        /// The match ID is empty, an entry is not a player, a player appears twice, or the number of
        /// players is outside the match sizes of <paramref name="tuning"/>.
        /// </exception>
        public static ArrangedControl Starting(
            string matchId,
            int startGeneration,
            IReadOnlyList<PlayerKey> startMembers,
            MatchmakingTuning tuning)
        {
            if (tuning is null)
            {
                throw new ArgumentNullException(nameof(tuning));
            }

            if (startGeneration < 1)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(startGeneration),
                    startGeneration,
                    "A chosen start has a generation of 1 or more.");
            }

            var members = CanonicalText.SortedKeys(startMembers, tuning.Capacity, nameof(startMembers));
            if (members.Length < tuning.MinMatchSize)
            {
                throw new ArgumentException("A match starts with enough players.", nameof(startMembers));
            }

            return new ArrangedControl(
                LobbyControls.RequireMatchId(matchId),
                new RoundFields(0, SessionPhase.Starting, startGeneration, members));
        }

        /// <summary>
        /// A later round: <see cref="SessionPhase.RematchGathering"/> while the lobby gathers players,
        /// or <see cref="SessionPhase.Gameplay"/> while its match runs.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">The round is below 1,
        /// or the phase is not a phase of a later round.</exception>
        /// <exception cref="ArgumentException">The match ID is empty.</exception>
        public static ArrangedControl LaterRound(string matchId, int round, SessionPhase phase)
            => new ArrangedControl(LobbyControls.RequireMatchId(matchId), RoundFields.LaterRound(round, phase));

        /// <summary>
        /// Reads the control from the lobby properties of <paramref name="lobby"/>. False when a
        /// property is missing, is not in its exact form, or the shape is not valid.
        /// </summary>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public static bool TryRead(
            LobbySetup lobby,
            MatchmakingTuning tuning,
            [NotNullWhen(true)] out ArrangedControl? control)
        {
            control = null;
            if (lobby is null)
            {
                throw new ArgumentNullException(nameof(lobby));
            }

            if (tuning is null)
            {
                throw new ArgumentNullException(nameof(tuning));
            }

            if (!lobby.TryGetProperty(LobbyControls.MatchIdKey, out var matchId)
                || matchId.Length == 0
                || !RoundFields.TryRead(lobby, tuning, out var round))
            {
                return false;
            }

            var shaped = round.Round == 0 && round.Phase == SessionPhase.Bootstrap
                ? round.StartGeneration == 0 && round.StartMembers.Length == 0
                : round.Round == 0 && round.Phase == SessionPhase.Starting
                    ? round.StartGeneration >= 1 && round.StartMembers.Length >= tuning.MinMatchSize
                    : round.IsLaterRound;
            if (!shaped)
            {
                return false;
            }

            control = new ArrangedControl(matchId, round);
            return true;
        }

        /// <summary>The lobby properties of the control, for one checked update.</summary>
        public IReadOnlyList<LobbyEntry> Entries()
        {
            var entries = new List<LobbyEntry>(5) { new LobbyEntry(LobbyControls.MatchIdKey, MatchId) };
            _round.AddEntries(entries);
            return entries;
        }

        /// <summary>The control for a log line: no match ID and no key.</summary>
        public override string ToString() => "arranged control (" + _round + ")";
    }

    /// <summary>
    /// The control of a private match: the group's own lobby after a group of four started a match
    /// in it, with no search. Its owner publishes it in one checked update of lobby properties.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Two shapes are valid, and each factory makes one of them:
    /// </para>
    /// <list type="bullet">
    /// <item>round 0 and <see cref="SessionPhase.Starting"/>: the first match starts with the whole
    /// group, under start generation 1;</item>
    /// <item>round 1 or more and <see cref="SessionPhase.RematchGathering"/> or <see cref="SessionPhase.Gameplay"/>:
    /// a later round, with nobody chosen. Its players follow the rules of a hosted match.</item>
    /// </list>
    /// <para>
    /// The reader refuses every other shape. The keys name players. Never write them to a log:
    /// <see cref="ToString"/> shows only the round, the phase and the number of chosen players.
    /// </para>
    /// </remarks>
    public sealed class PrivateControl
    {
        // A private match's first start is the only start of its session that a control names.
        private const int FirstStartGeneration = 1;

        private readonly RoundFields _round;

        private PrivateControl(GroupSessionId sessionId, RoundFields round)
        {
            SessionId = sessionId;
            _round = round;
        }

        /// <summary>The session ID that the group's owner made for the private match.</summary>
        public GroupSessionId SessionId { get; }

        /// <summary>The round: 0 for the first match, then one more at each return to the lobby.</summary>
        public int Round => _round.Round;

        /// <summary>The lobby's phase.</summary>
        public SessionPhase Phase => _round.Phase;

        /// <summary>The start generation of the first match: 1 at round 0, else 0.</summary>
        public int StartGeneration => _round.StartGeneration;

        /// <summary>
        /// The players that the first match starts with, in the order of <see cref="PlayerKey.CompareTo"/>.
        /// </summary>
        public ReadOnlySpan<PlayerKey> StartMembers => _round.StartMembers;

        /// <summary>Round 0, when the first match starts with the whole group.</summary>
        /// <exception cref="ArgumentNullException"><paramref name="tuning"/>
        /// or <paramref name="startMembers"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// An entry is not a player, a player appears twice, or the players are not exactly a full
        /// group of <paramref name="tuning"/>.
        /// </exception>
        public static PrivateControl Starting(
            GroupSessionId sessionId,
            IReadOnlyList<PlayerKey> startMembers,
            MatchmakingTuning tuning)
        {
            if (tuning is null)
            {
                throw new ArgumentNullException(nameof(tuning));
            }

            var members = CanonicalText.SortedKeys(startMembers, tuning.Capacity, nameof(startMembers));
            if (members.Length != tuning.Capacity)
            {
                throw new ArgumentException("A private match starts with a full group.", nameof(startMembers));
            }

            return new PrivateControl(
                sessionId,
                new RoundFields(0, SessionPhase.Starting, FirstStartGeneration, members));
        }

        /// <summary>
        /// A later round: <see cref="SessionPhase.RematchGathering"/> while the lobby gathers players,
        /// or <see cref="SessionPhase.Gameplay"/> while its match runs.
        /// </summary>
        /// <exception cref="ArgumentOutOfRangeException">The round is below 1,
        /// or the phase is not a phase of a later round.</exception>
        public static PrivateControl LaterRound(GroupSessionId sessionId, int round, SessionPhase phase)
            => new PrivateControl(sessionId, RoundFields.LaterRound(round, phase));

        /// <summary>
        /// Reads the control from the lobby properties of <paramref name="lobby"/>. False when a
        /// property is missing, is not in its exact form, or the shape is not valid.
        /// </summary>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public static bool TryRead(
            LobbySetup lobby,
            MatchmakingTuning tuning,
            [NotNullWhen(true)] out PrivateControl? control)
        {
            control = null;
            if (lobby is null)
            {
                throw new ArgumentNullException(nameof(lobby));
            }

            if (tuning is null)
            {
                throw new ArgumentNullException(nameof(tuning));
            }

            if (!lobby.TryGetProperty(LobbyControls.PlayOriginKey, out var origin)
                || !string.Equals(origin, LobbyControls.PrivateOrigin, StringComparison.Ordinal)
                || !lobby.TryGetProperty(LobbyControls.SessionIdKey, out var sessionText)
                || !GroupSessionId.TryParse(sessionText, out var sessionId)
                || !RoundFields.TryRead(lobby, tuning, out var round))
            {
                return false;
            }

            var shaped = round.Round == 0 && round.Phase == SessionPhase.Starting
                ? round.StartGeneration == FirstStartGeneration && round.StartMembers.Length == tuning.Capacity
                : round.IsLaterRound;
            if (!shaped)
            {
                return false;
            }

            control = new PrivateControl(sessionId, round);
            return true;
        }

        /// <summary>The lobby properties of the control, for one checked update.</summary>
        public IReadOnlyList<LobbyEntry> Entries()
        {
            var entries = new List<LobbyEntry>(6)
            {
                new LobbyEntry(LobbyControls.PlayOriginKey, LobbyControls.PrivateOrigin),
                new LobbyEntry(LobbyControls.SessionIdKey, SessionId.ToString()),
            };
            _round.AddEntries(entries);
            return entries;
        }

        /// <summary>
        /// True when <paramref name="other"/> has the same session, round, phase, start generation and chosen players.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="other"/> is null.</exception>
        internal bool SameAs(PrivateControl other)
        {
            if (other is null)
            {
                throw new ArgumentNullException(nameof(other));
            }

            return SessionId == other.SessionId
                && Round == other.Round
                && Phase == other.Phase
                && StartGeneration == other.StartGeneration
                && StartMembers.SequenceEqual(other.StartMembers);
        }

        /// <summary>
        /// True when the players that the first match starts with include
        /// <paramref name="player"/> and each player of <paramref name="group"/>.
        /// </summary>
        internal bool Names(PlayerKey player, ReadOnlySpan<PlayerKey> group)
        {
            if (!Includes(player))
            {
                return false;
            }

            foreach (var member in group)
            {
                if (!Includes(member))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>The control for a log line: no session ID and no key.</summary>
        public override string ToString() => "private control (" + _round + ")";

        private bool Includes(PlayerKey player)
        {
            if (player.IsNone)
            {
                return false;
            }

            foreach (var member in StartMembers)
            {
                if (member == player)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>The round, the phase, the start generation and the chosen players of a play lobby's control.</summary>
    /// <remarks>Each control keeps its own array of players, and it never hands that array out.</remarks>
    internal readonly struct RoundFields
    {
        private readonly PlayerKey[]? _startMembers;

        public RoundFields(int round, SessionPhase phase, int startGeneration, PlayerKey[] startMembers)
        {
            Round = round;
            Phase = phase;
            StartGeneration = startGeneration;
            _startMembers = startMembers;
        }

        public int Round { get; }

        public SessionPhase Phase { get; }

        public int StartGeneration { get; }

        public ReadOnlySpan<PlayerKey> StartMembers => _startMembers;

        /// <summary>True for a later round: round 1 or more, a phase of a later round, and nobody chosen.</summary>
        public bool IsLaterRound
            => Round >= 1
                && (Phase == SessionPhase.RematchGathering || Phase == SessionPhase.Gameplay)
                && StartGeneration == 0
                && StartMembers.Length == 0;

        /// <summary>A round with nobody chosen.</summary>
        public static RoundFields Unchosen(int round, SessionPhase phase)
            => new RoundFields(round, phase, 0, Array.Empty<PlayerKey>());

        /// <exception cref="ArgumentOutOfRangeException">The round is below 1,
        /// or the phase is not a phase of a later round.</exception>
        public static RoundFields LaterRound(int round, SessionPhase phase)
        {
            if (round < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(round), round, "A later round is round 1 or more.");
            }

            if (phase != SessionPhase.RematchGathering && phase != SessionPhase.Gameplay)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(phase),
                    phase,
                    "A later round gathers players or plays its match.");
            }

            return Unchosen(round, phase);
        }

        /// <summary>
        /// Reads the four lobby properties in their exact form, with at most a full group of players.
        /// </summary>
        public static bool TryRead(LobbySetup lobby, MatchmakingTuning tuning, out RoundFields fields)
        {
            fields = default;
            if (!lobby.TryGetProperty(LobbyControls.RoundKey, out var roundText)
                || !CanonicalText.TryParseCount(roundText, out var round)
                || !lobby.TryGetProperty(LobbyControls.PhaseKey, out var phaseText)
                || !LobbyControls.TryParsePhase(phaseText, out var phase)
                || !lobby.TryGetProperty(LobbyControls.StartGenerationKey, out var generationText)
                || !CanonicalText.TryParseCount(generationText, out var startGeneration)
                || !lobby.TryGetProperty(LobbyControls.StartMembersKey, out var membersText)
                || !CanonicalText.TryReadPlayerKeys(membersText, tuning.Capacity, out var startMembers))
            {
                return false;
            }

            fields = new RoundFields(round, phase, startGeneration, startMembers);
            return true;
        }

        public void AddEntries(List<LobbyEntry> entries)
        {
            entries.Add(new LobbyEntry(LobbyControls.RoundKey, CanonicalText.Count(Round)));
            entries.Add(LobbyControls.PhaseProperty(Phase));
            entries.Add(new LobbyEntry(LobbyControls.StartGenerationKey, CanonicalText.Count(StartGeneration)));
            entries.Add(new LobbyEntry(LobbyControls.StartMembersKey, CanonicalText.PlayerKeys(StartMembers)));
        }

        public override string ToString()
            => "round " + Round.ToString(CultureInfo.InvariantCulture) + ", " + Phase
                + ", " + StartMembers.Length.ToString(CultureInfo.InvariantCulture) + " chosen";
    }
}
