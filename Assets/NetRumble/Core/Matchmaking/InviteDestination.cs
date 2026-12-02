// Where an invitation leads: the check of the invited lobby by its kind, before the join of its network.
// Ported from Godot NetRumble party_service.gd, net_manager.gd and matchmaking.md.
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
    /// <summary>Where an invitation leads.</summary>
    /// <remarks>Zero is not a destination, so an unset value never reads as one.</remarks>
    public enum InviteDestinationKind : byte
    {
        /// <summary>
        /// A lobby with no Quick Match kind: a hosted match. The join of a hosted match checks it,
        /// not this rule.
        /// </summary>
        HostedMatch = 1,

        /// <summary>A Quick Match group that still gathers.</summary>
        Group = 2,

        /// <summary>A later round of a match that the matchmaking service arranged.</summary>
        ArrangedRematch = 3,

        /// <summary>A later round of a private match.</summary>
        PrivateRematch = 4,
    }

    /// <summary>Why an invitation cannot lead into its lobby.</summary>
    public enum InviteRefusal : byte
    {
        /// <summary>The invitation can lead into its lobby.</summary>
        None = 0,

        /// <summary>The lobby names a kind that is not one of the three kinds of Quick Match.</summary>
        UnknownKind = 1,

        /// <summary>The lobby does not have the size of a Quick Match group.</summary>
        LobbyGone = 2,

        /// <summary>The lobby takes no new players.</summary>
        LobbyLocked = 3,

        /// <summary>The group no longer gathers: it searches, or it starts a match.</summary>
        GroupSearching = 4,

        /// <summary>The lobby is for another game, or for another version of this game.</summary>
        DifferentVersion = 5,

        /// <summary>The setup of the matched lobby does not take players.</summary>
        ArrangedNotAccepting = 6,

        /// <summary>The matched lobby does not gather players for a later round.</summary>
        ArrangedNotInRematch = 7,

        /// <summary>The matched lobby has no owner.</summary>
        ArrangedNoOwner = 8,

        /// <summary>A member of the matched lobby has marks of another version or of another match.</summary>
        ArrangedIncompatible = 9,

        /// <summary>The owner of the matched lobby is not a connected member.</summary>
        ArrangedOwnerGone = 10,

        /// <summary>The matched lobby changed while the player accepted the invitation.</summary>
        ArrangedChanged = 11,

        /// <summary>The setup of the private match's lobby does not take players.</summary>
        PrivateNotAccepting = 12,

        /// <summary>The private match's lobby does not gather players for a later round.</summary>
        PrivateNotInRematch = 13,

        /// <summary>The private match's lobby has no owner.</summary>
        PrivateNoOwner = 14,

        /// <summary>A member of the private match's lobby has marks of another version.</summary>
        PrivateIncompatible = 15,

        /// <summary>The player's own mark names another session of the private match.</summary>
        PrivateNotCurrent = 16,

        /// <summary>The owner of the private match's lobby is not a connected member.</summary>
        PrivateOwnerGone = 17,

        /// <summary>The private match's lobby changed while the player accepted the invitation.</summary>
        PrivateChanged = 18,
    }

    /// <summary>
    /// Where an invitation leads, as <see cref="InviteDestinations"/> decided from the invited lobby:
    /// a destination with its facts, or a refusal.
    /// </summary>
    /// <remarks>
    /// The facts name a match, a session and players. Never write them to a log:
    /// <see cref="ToString"/> shows only the kind, the round and the refusal.
    /// </remarks>
    public readonly struct InviteDestination
    {
        private readonly string? _matchId;
        private readonly string? _lobbyVersion;

        private InviteDestination(
            InviteDestinationKind kind,
            InviteRefusal refusal,
            string? matchId,
            GroupSessionId sessionId,
            int round,
            PlayerKey owner,
            string? lobbyVersion,
            BuildId lobbyBuild)
        {
            Kind = kind;
            Refusal = refusal;
            _matchId = matchId;
            SessionId = sessionId;
            Round = round;
            Owner = owner;
            _lobbyVersion = lobbyVersion;
            LobbyBuild = lobbyBuild;
        }

        /// <summary>
        /// Where the invitation leads. Zero, which is no destination, when the rule refused the lobby.
        /// </summary>
        public InviteDestinationKind Kind { get; }

        /// <summary>Why the invitation cannot lead into the lobby, or <see cref="InviteRefusal.None"/>.</summary>
        public InviteRefusal Refusal { get; }

        /// <summary>True when the invitation leads into a Quick Match lobby that takes the player.</summary>
        public bool IsAccepted => Refusal == InviteRefusal.None && Kind != InviteDestinationKind.HostedMatch;

        /// <summary>The ID of the arranged match. Empty for every other destination. Never write it to a log.</summary>
        public string MatchId => _matchId ?? string.Empty;

        /// <summary>The session of the private match. The default for every other destination.</summary>
        public GroupSessionId SessionId { get; }

        /// <summary>The round that the rematch gathers players for, or 0.</summary>
        public int Round { get; }

        /// <summary>
        /// The owner of the lobby, whom the player follows. <see cref="PlayerKey.None"/> for a refusal.
        /// </summary>
        public PlayerKey Owner { get; }

        /// <summary>The protocol version of a lobby refused for its version, or an empty string.</summary>
        public string LobbyVersion => _lobbyVersion ?? string.Empty;

        /// <summary>The build of a lobby refused for its version, when the lobby names it.</summary>
        public BuildId LobbyBuild { get; }

        /// <summary>The destination for a log line: no ID and no key.</summary>
        public override string ToString()
            => Refusal != InviteRefusal.None
                ? "refused: " + Refusal
                : Round > 0 ? Kind + " (round " + Round.ToString(CultureInfo.InvariantCulture) + ")" : Kind.ToString();

        internal static InviteDestination Hosted()
            => new InviteDestination(
                InviteDestinationKind.HostedMatch,
                InviteRefusal.None,
                null,
                default,
                0,
                PlayerKey.None,
                null,
                default);

        internal static InviteDestination Group(PlayerKey owner)
            => new InviteDestination(
                InviteDestinationKind.Group,
                InviteRefusal.None,
                null,
                default,
                0,
                owner,
                null,
                default);

        internal static InviteDestination Arranged(string matchId, int round, PlayerKey owner)
            => new InviteDestination(
                InviteDestinationKind.ArrangedRematch,
                InviteRefusal.None,
                matchId,
                default,
                round,
                owner,
                null,
                default);

        internal static InviteDestination Private(GroupSessionId sessionId, int round, PlayerKey owner)
            => new InviteDestination(
                InviteDestinationKind.PrivateRematch,
                InviteRefusal.None,
                null,
                sessionId,
                round,
                owner,
                null,
                default);

        internal static InviteDestination Refused(InviteRefusal refusal)
            => new InviteDestination(default, refusal, null, default, 0, PlayerKey.None, null, default);

        internal static InviteDestination OtherVersion(string lobbyVersion, BuildId lobbyBuild)
            => new InviteDestination(
                default,
                InviteRefusal.DifferentVersion,
                null,
                default,
                0,
                PlayerKey.None,
                lobbyVersion,
                lobbyBuild);
    }

    /// <summary>
    /// The rule for invitations into Quick Match lobbies: which lobby an invitation may lead into,
    /// checked by the lobby's kind before the player joins the lobby's network.
    /// </summary>
    /// <remarks>
    /// <para>
    /// An invitation names a lobby. The player first joins only that lobby, and then this rule reads
    /// it. Three destinations take an invited player: a Quick Match group that still gathers, and a
    /// later round of an arranged or of a private match that gathers players. Each other lobby of
    /// Quick Match is refused: one that searches, starts or plays, one that is locked or stale, one
    /// of another version, and one whose kind is unknown. The caller then leaves the lobby, and it
    /// joins no network. A lobby with no Quick Match kind is a hosted match, which its own join
    /// checks.
    /// </para>
    /// <para>
    /// The steps of the join: <see cref="Classify"/>; for a Quick Match destination, the availability of
    /// Quick Match (<see cref="QuickMatch.Availability"/>), so a hosted match never depends on the queue;
    /// post <see cref="MemberProperties"/>; <see cref="Confirm"/>; and only then join the lobby's
    /// network. The rule reads values and decides. It calls no service.
    /// </para>
    /// </remarks>
    public static class InviteDestinations
    {
        /// <summary>
        /// Decides where an invitation leads, from the lobby that the player joined and before the
        /// player posted any member property.
        /// </summary>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public static InviteDestination Classify(LobbyView lobby, MatchmakingTuning tuning)
            => Decide(lobby, tuning, localMarksMayBeMissing: true);

        /// <summary>
        /// Checks the lobby again after the player posted its member properties. A rematch must still
        /// be the same match or session, in the same round, with the same owner. A group needs no
        /// second check: its owner admits a player into its network only while the group gathers.
        /// </summary>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="first"/> is not an accepted destination.</exception>
        public static InviteDestination Confirm(LobbyView lobby, InviteDestination first, MatchmakingTuning tuning)
        {
            if (!first.IsAccepted)
            {
                throw new ArgumentException("Only an accepted destination is confirmed.", nameof(first));
            }

            if (first.Kind == InviteDestinationKind.Group)
            {
                return first;
            }

            var again = Decide(lobby, tuning, localMarksMayBeMissing: false);
            var same = again.IsAccepted
                && again.Kind == first.Kind
                && string.Equals(again.MatchId, first.MatchId, StringComparison.Ordinal)
                && again.SessionId == first.SessionId
                && again.Round == first.Round
                && again.Owner == first.Owner;
            if (same)
            {
                return again;
            }

            return InviteDestination.Refused(
                first.Kind == InviteDestinationKind.ArrangedRematch
                    ? InviteRefusal.ArrangedChanged
                    : InviteRefusal.PrivateChanged);
        }

        /// <summary>
        /// The member properties that the player posts in the invited lobby before
        /// <see cref="Confirm"/>: the protocol version; the Quick Match origin, except in a private
        /// match; and the match ID or the session ID of a rematch.
        /// </summary>
        /// <exception cref="ArgumentException"><paramref name="destination"/>
        /// is not an accepted destination.</exception>
        public static IReadOnlyList<LobbyEntry> MemberProperties(InviteDestination destination)
        {
            if (!destination.IsAccepted)
            {
                throw new ArgumentException("Only an accepted destination has member properties.", nameof(destination));
            }

            return destination.Kind switch
            {
                InviteDestinationKind.ArrangedRematch => LobbyControls.ArrangedMemberProperties(destination.MatchId),
                InviteDestinationKind.PrivateRematch => new[]
                {
                    new LobbyEntry(LobbyControls.ProtocolKey, NetProtocol.VersionString),
                    new LobbyEntry(LobbyControls.SessionIdKey, destination.SessionId.ToString()),
                },
                _ => LobbyControls.GroupMemberProperties(),
            };
        }

        private static InviteDestination Decide(LobbyView lobby, MatchmakingTuning tuning, bool localMarksMayBeMissing)
        {
            if (lobby is null)
            {
                throw new ArgumentNullException(nameof(lobby));
            }

            if (tuning is null)
            {
                throw new ArgumentNullException(nameof(tuning));
            }

            var search = new SearchProperties(lobby.Setup);
            if (!lobby.Setup.TryGetSearchProperty(LobbySearch.LobbyKindKey, out var kindText) || kindText.Length == 0)
            {
                return InviteDestination.Hosted();
            }

            if (!LobbySearch.TryReadKind(search, out var lobbyKind))
            {
                return InviteDestination.Refused(InviteRefusal.UnknownKind);
            }

            if (lobby.Setup.MaxMembers != tuning.Capacity)
            {
                return InviteDestination.Refused(InviteRefusal.LobbyGone);
            }

            if (lobby.IsLocked)
            {
                return InviteDestination.Refused(InviteRefusal.LobbyLocked);
            }

            return KindOf(lobbyKind) switch
            {
                InviteDestinationKind.ArrangedRematch => DecideArranged(lobby, tuning, localMarksMayBeMissing),
                InviteDestinationKind.PrivateRematch => DecidePrivate(lobby, tuning, localMarksMayBeMissing),
                _ => DecideGroup(lobby, search),
            };
        }

        // A group takes an invited player only while it gathers, and only on this protocol version.
        private static InviteDestination DecideGroup(LobbyView lobby, SearchProperties search)
        {
            if (lobby.Setup.TryGetProperty(LobbyControls.SearchKey, out var text)
                && SearchEnvelope.TryDecode(text, out var envelope)
                && envelope.Phase != EnvelopePhase.Gathering)
            {
                return InviteDestination.Refused(InviteRefusal.GroupSearching);
            }

            var check = LobbySearch.Check(search);
            return check.IsCompatible
                ? InviteDestination.Group(lobby.Owner)
                : InviteDestination.OtherVersion(check.AdvertisedVersion, check.AdvertisedBuild);
        }

        private static InviteDestination DecideArranged(
            LobbyView lobby,
            MatchmakingTuning tuning,
            bool localMarksMayBeMissing)
        {
            if (lobby.Setup.Access != LobbyAccess.Private)
            {
                return InviteDestination.Refused(InviteRefusal.ArrangedNotAccepting);
            }

            if (!ArrangedControl.TryRead(lobby.Setup, tuning, out var control)
                || control.Phase != SessionPhase.RematchGathering)
            {
                return InviteDestination.Refused(InviteRefusal.ArrangedNotInRematch);
            }

            if (lobby.Owner.IsNone)
            {
                return InviteDestination.Refused(InviteRefusal.ArrangedNoOwner);
            }

            var ownerPresent = false;
            foreach (var member in lobby.Members)
            {
                if (!member.IsConnected)
                {
                    continue;
                }

                var protocol = TextOf(member, LobbyControls.ProtocolKey);
                var memberMatch = TextOf(member, LobbyControls.MatchIdKey);
                if (localMarksMayBeMissing
                    && member.Player == lobby.LocalPlayer
                    && protocol.Length == 0
                    && memberMatch.Length == 0)
                {
                    continue;
                }

                if (!NetProtocol.IsCompatible(protocol)
                    || !string.Equals(memberMatch, control.MatchId, StringComparison.Ordinal))
                {
                    return InviteDestination.Refused(InviteRefusal.ArrangedIncompatible);
                }

                ownerPresent |= member.Player == lobby.Owner;
            }

            return ownerPresent
                ? InviteDestination.Arranged(control.MatchId, control.Round, lobby.Owner)
                : InviteDestination.Refused(InviteRefusal.ArrangedOwnerGone);
        }

        // The private match's lobby keeps automatic owner migration,
        // so this rule does not check the migration that Godot checks.
        private static InviteDestination DecidePrivate(
            LobbyView lobby,
            MatchmakingTuning tuning,
            bool localMarksMayBeMissing)
        {
            if (lobby.Setup.Access != LobbyAccess.Private)
            {
                return InviteDestination.Refused(InviteRefusal.PrivateNotAccepting);
            }

            if (!PrivateControl.TryRead(lobby.Setup, tuning, out var control)
                || control.Phase != SessionPhase.RematchGathering)
            {
                return InviteDestination.Refused(InviteRefusal.PrivateNotInRematch);
            }

            if (lobby.Owner.IsNone)
            {
                return InviteDestination.Refused(InviteRefusal.PrivateNoOwner);
            }

            var session = control.SessionId.ToString();
            var ownerPresent = false;
            foreach (var member in lobby.Members)
            {
                if (!member.IsConnected)
                {
                    continue;
                }

                var protocol = TextOf(member, LobbyControls.ProtocolKey);
                var memberSession = TextOf(member, LobbyControls.SessionIdKey);
                var isLocal = member.Player == lobby.LocalPlayer;
                if (localMarksMayBeMissing && isLocal && protocol.Length == 0 && memberSession.Length == 0)
                {
                    continue;
                }

                if (!NetProtocol.IsCompatible(protocol))
                {
                    return InviteDestination.Refused(InviteRefusal.PrivateIncompatible);
                }

                if (isLocal && !string.Equals(memberSession, session, StringComparison.Ordinal))
                {
                    return InviteDestination.Refused(InviteRefusal.PrivateNotCurrent);
                }

                ownerPresent |= member.Player == lobby.Owner;
            }

            return ownerPresent
                ? InviteDestination.Private(control.SessionId, control.Round, lobby.Owner)
                : InviteDestination.Refused(InviteRefusal.PrivateOwnerGone);
        }

        private static InviteDestinationKind KindOf(MatchmakingLobbyKind kind) => kind switch
        {
            MatchmakingLobbyKind.Arranged => InviteDestinationKind.ArrangedRematch,
            MatchmakingLobbyKind.PrivateGroup => InviteDestinationKind.PrivateRematch,
            _ => InviteDestinationKind.Group,
        };

        private static string TextOf(LobbyMember member, string key)
            => member.TryGetProperty(key, out var value) ? value : string.Empty;

        // The search properties of a lobby's setup, read through the interface that the search rules take.
        private sealed class SearchProperties : ILobbyProperties
        {
            private readonly LobbySetup _setup;

            public SearchProperties(LobbySetup setup) => _setup = setup;

            public bool TryGetValue(string key, [MaybeNullWhen(false)] out string value)
                => _setup.TryGetSearchProperty(key, out value);
        }
    }
}
