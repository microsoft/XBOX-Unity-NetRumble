// The lobby and member properties of Quick Match: keys, fixed values, a new group lobby, and a private start's updates.
// Ported from Godot NetRumble party_service.gd, matchmaking_service.gd,
// matchmaking_flow.gd and matchmaking.md.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core.Net;
using NetRumble.Core.Tuning;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    /// <summary>The phase of a Quick Match lobby, in its lobby property <see cref="LobbyControls.PhaseKey"/>.</summary>
    /// <remarks>Zero is not a phase, so an unset value never reads as one.</remarks>
    public enum SessionPhase : byte
    {
        /// <summary>The group lobby is new, and its network is not published yet.</summary>
        Creating = 1,

        /// <summary>The group lobby's network is published, and the group gathers.</summary>
        Gathering = 2,

        /// <summary>Round 0 of a matched lobby: its players arrive, and the first match has not started.</summary>
        Bootstrap = 3,

        /// <summary>Round 0 of a play lobby: the first match starts with the players that its control names.</summary>
        Starting = 4,

        /// <summary>A later round of a play lobby: its match runs, and the lobby takes nobody.</summary>
        Gameplay = 5,

        /// <summary>A later round of a play lobby: the host gathers the players of the next match.</summary>
        RematchGathering = 6,
    }

    /// <summary>
    /// The lobby and member properties of Quick Match: their keys, their fixed values, the
    /// properties of a new group lobby, and the two updates of a private start.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Lobby properties hold what every member must agree on: the search envelope of the group
    /// lobby (<see cref="SearchEnvelope"/>), and the control of a play lobby
    /// (<see cref="ArrangedControl"/> and <see cref="PrivateControl"/>). Only a lobby's owner writes
    /// them. Member properties are each member's own marks: its protocol version, where it came
    /// from, and how far its move into a matched lobby has come (<see cref="ArrangedMemberMarks"/>).
    /// </para>
    /// <para>
    /// The keys and the fixed values are Godot NetRumble's. The protocol version is NetRumble for
    /// Unity's own (<see cref="NetProtocol.VersionString"/>), so a Godot player and a Unity player
    /// never share a group. The search key of a lobby's kind is in <see cref="LobbySearch"/>.
    /// </para>
    /// <para>
    /// Each text is another player's data. Never write it to a log.
    /// </para>
    /// </remarks>
    public static class LobbyControls
    {
        // --- Lobby properties ---------------------------------------------------

        /// <summary>The search envelope of the group lobby (<see cref="SearchEnvelope"/>).</summary>
        public const string SearchKey = "nr_search";

        /// <summary>The lobby's phase (<see cref="SessionPhase"/>).</summary>
        public const string PhaseKey = "nr_phase";

        /// <summary>
        /// The round of a play lobby: 0 for the first match, then one more at each return to the lobby.
        /// </summary>
        public const string RoundKey = "nr_round";

        /// <summary>The start generation of a play lobby's first match: 0 until the host chooses its players.</summary>
        public const string StartGenerationKey = "nr_start_generation";

        /// <summary>The players that a play lobby's first match starts with, as a JSON array of keys.</summary>
        public const string StartMembersKey = "nr_start_members";

        /// <summary>
        /// The origin of a play lobby. Only a private match writes it, with <see cref="PrivateOrigin"/>.
        /// </summary>
        public const string PlayOriginKey = "nr_play_origin";

        /// <summary>
        /// The match ID of a matched lobby: a lobby property of its control, and each member's own
        /// mark of the match that it joined.
        /// </summary>
        public const string MatchIdKey = "nr_match_id";

        /// <summary>
        /// The session ID of a private match: a lobby property of its control, and a member property
        /// of each player who joins one of its later rounds.
        /// </summary>
        public const string SessionIdKey = "nr_session_id";

        // --- Member properties --------------------------------------------------

        /// <summary>The member's protocol version (<see cref="NetProtocol.VersionString"/>).</summary>
        public const string ProtocolKey = "nr_protocol";

        /// <summary>
        /// Where the member came from: <see cref="MatchmakingOrigin"/> for a member that Quick Match brought.
        /// </summary>
        public const string MatchOriginKey = "nr_matchmaking_origin";

        /// <summary>The match ID, once the member is ready for the network swap of that match.</summary>
        public const string HandoffReadyKey = "nr_handoff_ready";

        /// <summary>
        /// The match ID, once the member is done with its old group for that match:
        /// it left the old group's network, and it keeps its old group lobby, unread, until its Quick Match ends.
        /// </summary>
        public const string StagingRetiredKey = "nr_staging_retired";

        // --- Fixed values -------------------------------------------------------

        /// <summary>The value of <see cref="PlayOriginKey"/> in the lobby of a private match.</summary>
        public const string PrivateOrigin = "private";

        /// <summary>The value of <see cref="MatchOriginKey"/>.</summary>
        public const string MatchmakingOrigin = "matchmaking";

        /// <summary>The Party invitation of every Quick Match network. Each player of the network uses it.</summary>
        public const string NetworkInvitationId = "NetRumble";

#pragma warning disable CS8524 // A value outside the enumeration has no name. A missing name still shows as CS8509.
        /// <summary>The text of a phase in the lobby property <see cref="PhaseKey"/>.</summary>
        public static string PhaseName(SessionPhase phase) => phase switch
        {
            SessionPhase.Creating => "creating",
            SessionPhase.Gathering => "gathering",
            SessionPhase.Bootstrap => "bootstrap",
            SessionPhase.Starting => "starting",
            SessionPhase.Gameplay => "gameplay",
            SessionPhase.RematchGathering => "rematch_gathering",
        };
#pragma warning restore CS8524

        /// <summary>Reads the text of the lobby property <see cref="PhaseKey"/>. False for any other text.</summary>
        public static bool TryParsePhase(string? text, out SessionPhase phase)
        {
            for (var candidate = SessionPhase.Creating; candidate <= SessionPhase.RematchGathering; candidate++)
            {
                if (string.Equals(PhaseName(candidate), text, StringComparison.Ordinal))
                {
                    phase = candidate;
                    return true;
                }
            }

            phase = default;
            return false;
        }

        /// <summary>The lobby property of a phase.</summary>
        public static LobbyEntry PhaseProperty(SessionPhase phase) => new LobbyEntry(PhaseKey, PhaseName(phase));

        /// <summary>
        /// The setup of a new group lobby: the group's size, public, this build's search properties
        /// with the kind <see cref="MatchmakingLobbyKind.Staging"/>, and the phase
        /// <see cref="SessionPhase.Creating"/>. The lobby adapter adds automatic owner migration, and
        /// it lets every member invite.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="tuning"/> is null.</exception>
        /// <exception cref="ArgumentException">The build ID is empty.</exception>
        public static LobbySetup GroupLobby(GameModeType mode, BuildId buildId, MatchmakingTuning tuning)
        {
            if (tuning is null)
            {
                throw new ArgumentNullException(nameof(tuning));
            }

            return new LobbySetup(
                tuning.Capacity,
                LobbyAccess.Public,
                LobbySearch.AdvertisedProperties(mode, buildId, MatchmakingLobbyKind.Staging),
                new[] { PhaseProperty(SessionPhase.Creating) });
        }

        /// <summary>
        /// The member properties of each player in a group lobby: the protocol version and the Quick Match origin.
        /// </summary>
        public static IReadOnlyList<LobbyEntry> GroupMemberProperties() => new[]
        {
            new LobbyEntry(ProtocolKey, NetProtocol.VersionString),
            new LobbyEntry(MatchOriginKey, MatchmakingOrigin),
        };

        /// <summary>
        /// The one checked update that switches the locked group lobby to a private match: private
        /// access, the kind of a private group, and the private control. The search envelope and the
        /// lock stay as they are.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="control"/> is null.</exception>
        public static LobbyChange PrivateSwitch(PrivateControl control)
        {
            if (control is null)
            {
                throw new ArgumentNullException(nameof(control));
            }

            return new LobbyChange(
                LobbyAccess.Private,
                new[] { LobbySearch.KindProperty(MatchmakingLobbyKind.PrivateGroup) },
                control.Entries(),
                Array.Empty<LobbyEntry>());
        }

        /// <summary>
        /// The one checked update that brings a switched group lobby back to the group's gathering:
        /// public access, the kind of a group lobby, an empty private control, the phase of a
        /// gathering, and <paramref name="gathering"/> as the search envelope. The lock stays as it
        /// is, so the unlock comes after this update.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="gathering"/> is null.</exception>
        /// <exception cref="ArgumentException">The envelope is not a gathering.</exception>
        public static LobbyChange PrivateRestore(SearchEnvelope gathering)
        {
            if (gathering is null)
            {
                throw new ArgumentNullException(nameof(gathering));
            }

            if (gathering.Phase != EnvelopePhase.Gathering)
            {
                throw new ArgumentException("A group that is restored gathers.", nameof(gathering));
            }

            return new LobbyChange(
                LobbyAccess.Public,
                new[] { LobbySearch.KindProperty(MatchmakingLobbyKind.Staging) },
                new[]
                {
                    new LobbyEntry(PlayOriginKey, string.Empty),
                    new LobbyEntry(SessionIdKey, string.Empty),
                    new LobbyEntry(RoundKey, string.Empty),
                    PhaseProperty(SessionPhase.Gathering),
                    new LobbyEntry(StartGenerationKey, string.Empty),
                    new LobbyEntry(StartMembersKey, string.Empty),
                    new LobbyEntry(SearchKey, gathering.Encode()),
                },
                Array.Empty<LobbyEntry>());
        }

        /// <summary>
        /// The marks that a member posts right after its join of a matched lobby: the protocol
        /// version, the match ID and the Quick Match origin.
        /// </summary>
        /// <exception cref="ArgumentException">The match ID is empty.</exception>
        public static IReadOnlyList<LobbyEntry> ArrangedMemberProperties(string matchId) => new[]
        {
            new LobbyEntry(ProtocolKey, NetProtocol.VersionString),
            new LobbyEntry(MatchIdKey, RequireMatchId(matchId)),
            new LobbyEntry(MatchOriginKey, MatchmakingOrigin),
        };

        /// <summary>The mark that says that the member is ready for the network swap of the match.</summary>
        /// <exception cref="ArgumentException">The match ID is empty.</exception>
        public static LobbyEntry HandoffReadyMark(string matchId)
            => new LobbyEntry(HandoffReadyKey, RequireMatchId(matchId));

        /// <summary>
        /// The mark that says that the member is done with its old group for the match. Post it once
        /// the member's place in the match is sure.
        /// </summary>
        /// <exception cref="ArgumentException">The match ID is empty.</exception>
        public static LobbyEntry StagingRetiredMark(string matchId)
            => new LobbyEntry(StagingRetiredKey, RequireMatchId(matchId));

        /// <summary>
        /// The keys of every lobby property of Quick Match, for a lobby service that reads a property
        /// only by its key. Each call returns a new list.
        /// </summary>
        public static IReadOnlyList<string> LobbyPropertyKeys()
            => new[]
            {
                SearchKey,
                PhaseKey,
                RoundKey,
                StartGenerationKey,
                StartMembersKey,
                PlayOriginKey,
                MatchIdKey,
                SessionIdKey
            };

        /// <summary>
        /// The keys of every member property of Quick Match, for a lobby service that reads a property
        /// only by its key. Each call returns a new list.
        /// </summary>
        public static IReadOnlyList<string> MemberPropertyKeys()
            => new[] { ProtocolKey, MatchOriginKey, MatchIdKey, SessionIdKey, HandoffReadyKey, StagingRetiredKey };

        internal static string RequireMatchId(string matchId)
        {
            if (string.IsNullOrEmpty(matchId))
            {
                throw new ArgumentException("A match has an ID.", nameof(matchId));
            }

            return matchId;
        }
    }

    /// <summary>What one member's marks in a matched lobby say about the member, for one match.</summary>
    /// <remarks>
    /// A member posts its marks with an update right after its join, so for a short time it can have
    /// none. Then <see cref="HasMarks"/> is false: the member is still on its way. That is not the
    /// same as a member of another version or of another match (<see cref="IsIncompatible"/>).
    /// </remarks>
    public readonly struct ArrangedMemberMarks
    {
        private ArrangedMemberMarks(bool hasMarks, bool isIncompatible, bool isHandoffReady, bool isStagingRetired)
        {
            HasMarks = hasMarks;
            IsIncompatible = isIncompatible;
            IsHandoffReady = isHandoffReady;
            IsStagingRetired = isStagingRetired;
        }

        /// <summary>True when the member has posted both its protocol version and its match ID.</summary>
        public bool HasMarks { get; }

        /// <summary>
        /// True when a mark that the member posted does not fit: another protocol version, or another match.
        /// </summary>
        public bool IsIncompatible { get; }

        /// <summary>True when the member is ready for the network swap of this match.</summary>
        public bool IsHandoffReady { get; }

        /// <summary>True when the member is done with its old group for this match.</summary>
        public bool IsStagingRetired { get; }

        /// <summary>Reads the marks of <paramref name="member"/> for the match <paramref name="matchId"/>.</summary>
        /// <exception cref="ArgumentException">The match ID is empty.</exception>
        public static ArrangedMemberMarks Read(LobbyMember member, string matchId)
        {
            LobbyControls.RequireMatchId(matchId);
            var protocol = TextOf(member, LobbyControls.ProtocolKey);
            var memberMatch = TextOf(member, LobbyControls.MatchIdKey);

            return new ArrangedMemberMarks(
                hasMarks: protocol.Length > 0 && memberMatch.Length > 0,
                isIncompatible: (protocol.Length > 0 && !NetProtocol.IsCompatible(protocol))
                    || (memberMatch.Length > 0 && !string.Equals(memberMatch, matchId, StringComparison.Ordinal)),
                isHandoffReady: string.Equals(
                    TextOf(member, LobbyControls.HandoffReadyKey),
                    matchId,
                    StringComparison.Ordinal),
                isStagingRetired: string.Equals(
                    TextOf(member, LobbyControls.StagingRetiredKey),
                    matchId,
                    StringComparison.Ordinal));
        }

        private static string TextOf(LobbyMember member, string key)
            => member.TryGetProperty(key, out var value) ? value : string.Empty;
    }
}
