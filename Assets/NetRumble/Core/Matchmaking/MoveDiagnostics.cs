// What the move into a match and its first start tell the diagnostics: steps, lobby reads, waits, in counts and words.
#nullable enable

using System;
using NetRumble.Core.Net;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    /// <summary>
    /// Why the move into a match, or its first start, still waits after one verdict, or <see cref="None"/>.
    /// </summary>
    /// <remarks>Zero is not a reason, so an unset value never reads as one.</remarks>
    public enum MoveWait : byte
    {
        /// <summary>Nothing waits: the verdict ended the wait.</summary>
        None = 1,

        /// <summary>The lobby cannot be read.</summary>
        LobbyUnread,

        /// <summary>The lobby shows no owner, or the move has not kept one yet.</summary>
        OwnerUnknown,

        /// <summary>The lobby's owner is not a connected member with this match's marks yet.</summary>
        OwnerOnItsWay,

        /// <summary>
        /// A player of this player's own group is not a connected
        /// member with this match's marks and its handoff mark yet.
        /// </summary>
        GroupOnItsWay,

        /// <summary>The lobby has fewer members than the smallest match.</summary>
        TooFewPlayers,

        /// <summary>The players of the match's network and the members of the lobby differ in number.</summary>
        PeersDiffer,

        /// <summary>A newcomer to the match's network is not a member of the lobby.</summary>
        NotMember,

        /// <summary>A member is not connected.</summary>
        MemberNotConnected,

        /// <summary>A member has not posted this match's marks.</summary>
        MemberUnmarked,

        /// <summary>A member has not marked that it is done with its old group.</summary>
        MemberNotRetired,

        /// <summary>A member holds no peer of the match's network.</summary>
        MemberWithoutPeer,

        /// <summary>The match's network has not authenticated a newcomer's key yet.</summary>
        PeerUnknown,

        /// <summary>A player of the host's own group is not in the lobby.</summary>
        GroupNotPresent,

        /// <summary>No choice of this session's first match can be read yet.</summary>
        NoChoice,

        /// <summary>The host of the match's network has not admitted this player yet.</summary>
        NotAdmitted,

        /// <summary>The lobby shows another owner than the play session's.</summary>
        OwnerDiffers,

        /// <summary>The host of the match's network is not proven the lobby's owner.</summary>
        HostUnproven,
    }

    /// <summary>Which wait of the move into a match, or of its first start, a verdict answers.</summary>
    /// <remarks>Zero is not a wait, so an unset value never reads as one.</remarks>
    public enum MoveJudge : byte
    {
        /// <summary>The wait for this player's own group and the lobby's owner (<c>PremadeVerdict</c>).</summary>
        Premade = 1,

        /// <summary>
        /// The host's admission of a newcomer to the match's network
        /// (<c>Admit</c>, <c>Wait</c> or the reason of a refusal).
        /// </summary>
        Arrival,

        /// <summary>The host's start rule (<c>StartReadiness</c>).</summary>
        StartRule,

        /// <summary>Another player's reading of the host's choice (<c>ChoiceVerdict</c>).</summary>
        Choice,

        /// <summary>
        /// The play session's reading of another owner of its lobby while a match runs:
        /// <c>Kept</c>, because the match goes on over Party until the players are back in the lobby.
        /// </summary>
        PlayOwner,
    }

    /// <summary>Who owns the match's lobby in one read of it.</summary>
    /// <remarks>Zero is not an owner, so an unset value never reads as one.</remarks>
    public enum OwnerSeen : byte
    {
        /// <summary>The lobby shows no owner.</summary>
        None = 1,

        /// <summary>This player owns the lobby.</summary>
        Local,

        /// <summary>Another member of the lobby owns it.</summary>
        Member,

        /// <summary>The owner is not among the lobby's members.</summary>
        Stranger,
    }

    /// <summary>How the owner of one read compares with the first owner that the move kept.</summary>
    /// <remarks>Zero is not a check, so an unset value never reads as one.</remarks>
    public enum OwnerCheck : byte
    {
        /// <summary>The move has kept no owner yet.</summary>
        Unset = 1,

        /// <summary>The lobby shows the owner that the move kept.</summary>
        Kept,

        /// <summary>The lobby shows no owner now.</summary>
        Absent,

        /// <summary>The lobby shows another owner than the one that the move kept.</summary>
        Changed,
    }

    /// <summary>The facts of one read of the match's lobby: counts and words, never a key or a text.</summary>
    public readonly struct MatchLobbyFacts : IEquatable<MatchLobbyFacts>
    {
        private MatchLobbyFacts(
            int members,
            int notified,
            LobbyNotifications local,
            LobbyNotifications ownerNotifications,
            OwnerSeen owner,
            OwnerCheck check,
            int marked,
            int handoffReady,
            int retired,
            int peers,
            bool isLocked)
        {
            Members = members;
            Notified = notified;
            Local = local;
            OwnerNotifications = ownerNotifications;
            Owner = owner;
            Check = check;
            Marked = marked;
            HandoffReady = handoffReady;
            Retired = retired;
            Peers = peers;
            IsLocked = isLocked;
        }

        /// <summary>The members of the lobby.</summary>
        public int Members { get; }

        /// <summary>The members whose connection to the lobby's notifications is up.</summary>
        public int Notified { get; }

        /// <summary>
        /// This player's connection to the lobby's notifications,
        /// or <see cref="LobbyNotifications.Unknown"/> when it is not a member.
        /// </summary>
        public LobbyNotifications Local { get; }

        /// <summary>
        /// The owner's connection to the lobby's notifications,
        /// or <see cref="LobbyNotifications.Unknown"/> when the owner is not a member.
        /// </summary>
        public LobbyNotifications OwnerNotifications { get; }

        /// <summary>Who owns the lobby.</summary>
        public OwnerSeen Owner { get; }

        /// <summary>How the owner compares with the first owner that the move kept.</summary>
        public OwnerCheck Check { get; }

        /// <summary>The members with this match's marks.</summary>
        public int Marked { get; }

        /// <summary>The members with this match's handoff mark.</summary>
        public int HandoffReady { get; }

        /// <summary>The members that marked that they are done with their old group for this match.</summary>
        public int Retired { get; }

        /// <summary>The players of the match's network, or 0 before this player holds it.</summary>
        public int Peers { get; }

        /// <summary>True when the lobby takes no new members.</summary>
        public bool IsLocked { get; }

        /// <summary>The facts of a lobby that cannot be read: no member, no owner and no peer.</summary>
        public static MatchLobbyFacts Unread
            => new MatchLobbyFacts(
                0,
                0,
                LobbyNotifications.Unknown,
                LobbyNotifications.Unknown,
                OwnerSeen.None,
                OwnerCheck.Unset,
                0,
                0,
                0,
                0,
                false);

        /// <summary>
        /// Reads the facts of <paramref name="lobby"/> for the match <paramref name="matchId"/>:
        /// an empty match ID, as in a private match, counts no marks. Allocates nothing.
        /// </summary>
        /// <param name="lobby">The view of the match's lobby.</param>
        /// <param name="matchId">The match's ID, or an empty string.</param>
        /// <param name="keptOwner">The first owner that the move kept, or <see cref="PlayerKey.None"/>.</param>
        /// <param name="peers">The players of the match's network, or 0.</param>
        /// <exception cref="ArgumentNullException"><paramref name="lobby"/>
        /// or <paramref name="matchId"/> is null.</exception>
        public static MatchLobbyFacts Read(LobbyView lobby, string matchId, PlayerKey keptOwner, int peers)
        {
            if (lobby is null)
            {
                throw new ArgumentNullException(nameof(lobby));
            }

            if (matchId is null)
            {
                throw new ArgumentNullException(nameof(matchId));
            }

            var notified = 0;
            var marked = 0;
            var handoffReady = 0;
            var retired = 0;
            var local = LobbyNotifications.Unknown;
            var ownerNotifications = LobbyNotifications.Unknown;
            var owner = lobby.Owner.IsNone ? OwnerSeen.None : OwnerSeen.Stranger;
            foreach (var member in lobby.Members)
            {
                if (member.Notifications == LobbyNotifications.Connected)
                {
                    notified++;
                }

                if (member.Player == lobby.LocalPlayer)
                {
                    local = member.Notifications;
                }

                if (!lobby.Owner.IsNone && member.Player == lobby.Owner)
                {
                    ownerNotifications = member.Notifications;
                    owner = lobby.LocalPlayerIsOwner ? OwnerSeen.Local : OwnerSeen.Member;
                }

                if (matchId.Length == 0)
                {
                    continue;
                }

                var marks = ArrangedMemberMarks.Read(member, matchId);
                marked += marks.HasMarks ? 1 : 0;
                handoffReady += marks.IsHandoffReady ? 1 : 0;
                retired += marks.IsStagingRetired ? 1 : 0;
            }

            var check = keptOwner.IsNone ? OwnerCheck.Unset
                : lobby.Owner.IsNone ? OwnerCheck.Absent
                : lobby.Owner == keptOwner ? OwnerCheck.Kept
                : OwnerCheck.Changed;
            return new MatchLobbyFacts(
                lobby.Members.Length,
                notified,
                local,
                ownerNotifications,
                owner,
                check,
                marked,
                handoffReady,
                retired,
                peers,
                lobby.IsLocked);
        }

        /// <inheritdoc />
        public bool Equals(MatchLobbyFacts other)
            => Members == other.Members
                && Notified == other.Notified
                && Local == other.Local
                && OwnerNotifications == other.OwnerNotifications
                && Owner == other.Owner
                && Check == other.Check
                && Marked == other.Marked
                && HandoffReady == other.HandoffReady
                && Retired == other.Retired
                && Peers == other.Peers
                && IsLocked == other.IsLocked;

        /// <inheritdoc />
        public override bool Equals(object? obj) => obj is MatchLobbyFacts other && Equals(other);

        /// <inheritdoc />
        public override int GetHashCode()
            => HashCode.Combine(
                HashCode.Combine(Members, Notified, Local, OwnerNotifications, Owner, Check),
                Marked,
                HandoffReady,
                Retired,
                Peers,
                IsLocked);
    }

    /// <summary>A step that the move into a match, or its first start, reached, and when.</summary>
    public readonly struct MoveStepRecord
    {
        /// <param name="flowId">The number of the Quick Match on this device.</param>
        /// <param name="phase">The phase of the step.</param>
        /// <param name="step">The step.</param>
        /// <param name="flowMilliseconds">The time since the Quick Match began.</param>
        public MoveStepRecord(int flowId, GroupFlowPhase phase, FlowStep step, long flowMilliseconds)
        {
            FlowId = flowId;
            Phase = phase;
            Step = step;
            FlowMilliseconds = flowMilliseconds;
        }

        /// <summary>The number of the Quick Match on this device.</summary>
        public int FlowId { get; }

        /// <summary>The phase of the step.</summary>
        public GroupFlowPhase Phase { get; }

        /// <summary>The step.</summary>
        public FlowStep Step { get; }

        /// <summary>The time since the Quick Match began.</summary>
        public long FlowMilliseconds { get; }
    }

    /// <summary>What one read of the match's lobby showed, in the step that read it, and when.</summary>
    public readonly struct MatchLobbyRecord
    {
        /// <param name="flowId">The number of the Quick Match on this device.</param>
        /// <param name="step">The step that read the lobby.</param>
        /// <param name="facts">What the read showed.</param>
        /// <param name="flowMilliseconds">The time since the Quick Match began.</param>
        public MatchLobbyRecord(int flowId, FlowStep step, MatchLobbyFacts facts, long flowMilliseconds)
        {
            FlowId = flowId;
            Step = step;
            Facts = facts;
            FlowMilliseconds = flowMilliseconds;
        }

        /// <summary>The number of the Quick Match on this device.</summary>
        public int FlowId { get; }

        /// <summary>The step that read the lobby.</summary>
        public FlowStep Step { get; }

        /// <summary>What the read showed.</summary>
        public MatchLobbyFacts Facts { get; }

        /// <summary>The time since the Quick Match began.</summary>
        public long FlowMilliseconds { get; }
    }

    /// <summary>
    /// One verdict of a wait of the move into a match or of its first start, why the wait goes on, and when.
    /// </summary>
    public readonly struct MoveVerdictRecord
    {
        /// <param name="flowId">The number of the Quick Match on this device.</param>
        /// <param name="step">The step of the verdict.</param>
        /// <param name="judge">Which wait the verdict answers.</param>
        /// <param name="verdict">The name of the verdict's value in the code,
        /// such as <c>Waiting</c> or <c>Ready</c>.</param>
        /// <param name="wait">Why the wait goes on, or <see cref="MoveWait.None"/>.</param>
        /// <param name="flowMilliseconds">The time since the Quick Match began.</param>
        /// <exception cref="ArgumentNullException"><paramref name="verdict"/> is null.</exception>
        public MoveVerdictRecord(
            int flowId,
            FlowStep step,
            MoveJudge judge,
            string verdict,
            MoveWait wait,
            long flowMilliseconds)
        {
            FlowId = flowId;
            Step = step;
            Judge = judge;
            Verdict = verdict ?? throw new ArgumentNullException(nameof(verdict));
            Wait = wait;
            FlowMilliseconds = flowMilliseconds;
        }

        /// <summary>The number of the Quick Match on this device.</summary>
        public int FlowId { get; }

        /// <summary>The step of the verdict.</summary>
        public FlowStep Step { get; }

        /// <summary>Which wait the verdict answers.</summary>
        public MoveJudge Judge { get; }

        /// <summary>The name of the verdict's value in the code.</summary>
        public string Verdict { get; }

        /// <summary>Why the wait goes on, or <see cref="MoveWait.None"/>.</summary>
        public MoveWait Wait { get; }

        /// <summary>The time since the Quick Match began.</summary>
        public long FlowMilliseconds { get; }
    }

    /// <summary>
    /// Where the move into a match and its first start tell what they reach, read and decide, so that a run of a
    /// development build shows why a move did not reach its match.
    /// </summary>
    /// <remarks>
    /// The game's rules do no I/O, so the start-up implements this interface and decides where the facts go.
    /// <see cref="NullQuickMatchDiagnostics"/> drops them. Each call comes at an event of the move,
    /// never in each frame, and every record holds counts, words and times only, never a key, an ID or a text.
    /// </remarks>
    public interface IQuickMatchDiagnostics
    {
        /// <summary>The move into a match, or its first start, reached a step.</summary>
        void MoveStepped(in MoveStepRecord step);

        /// <summary>The move read the match's lobby, at its join or at a change of the lobby.</summary>
        void MatchLobbyRead(in MatchLobbyRecord read);

        /// <summary>A wait of the move, or of its first start, took a verdict.</summary>
        void MoveJudged(in MoveVerdictRecord verdict);
    }

    /// <summary>The diagnostics of a build that keeps none: each call does nothing.</summary>
    public sealed class NullQuickMatchDiagnostics : IQuickMatchDiagnostics
    {
        /// <summary>The one instance. It holds no state.</summary>
        public static readonly NullQuickMatchDiagnostics Instance = new NullQuickMatchDiagnostics();

        private NullQuickMatchDiagnostics()
        {
        }

        /// <inheritdoc />
        public void MoveStepped(in MoveStepRecord step)
        {
        }

        /// <inheritdoc />
        public void MatchLobbyRead(in MatchLobbyRecord read)
        {
        }

        /// <inheritdoc />
        public void MoveJudged(in MoveVerdictRecord verdict)
        {
        }
    }
}
