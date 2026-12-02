// Ported from Godot NetRumble matchmaking_flow.gd.
#nullable enable

using System;
using System.Globalization;

namespace NetRumble.Core.Net
{
    /// <summary>
    /// The phases of one matchmaking group attempt, as Godot's group flow numbers them. The
    /// phase messages carry these values.
    /// </summary>
    public enum GroupFlowPhase : byte
    {
        Idle = 0,
        CreatingStaging = 1,
        Gathering = 2,
        Freezing = 3,
        CreatingTicket = 4,
        JoiningTicket = 5,
        Searching = 6,
        Cancelling = 7,
        RestoringStaging = 8,
        Matched = 9,
        JoiningArranged = 10,
        ArmingHandoff = 11,
        SwitchingTransport = 12,
        AdmittingCohort = 13,
        CommittingStart = 14,
        Gameplay = 15,
        RematchGathering = 16,
        Leaving = 17,
        Quarantined = 18,
        PrivatePreparing = 19,
    }

    /// <summary>
    /// Why the last search or private start stopped. Godot sends a code and a text; the
    /// wire carries only the code, and each game shows its own text for it.
    /// </summary>
    /// <remarks>The values are wire values. The comment names Godot's code.</remarks>
    public enum GroupFlowReason : byte
    {
        None = 0,
        SearchCancelled = 1, // search_cancelled
        GroupChanged = 2, // group_changed
        FreezeFailed = 3, // freeze_failed
        MemberLeft = 4, // member_left
        GuestJoinFailed = 5, // guest_join_failed
        NoMatch = 6, // no_match
        SearchFailed = 7, // search_failed
        PrivateGroupChanged = 8, // private_group_changed
        PrivateStartFailed = 9, // private_start_failed
        PrivateStartCancelled = 10, // private_start_cancelled
    }

    /// <summary>
    /// A private match's session id: 32 lowercase hexadecimal characters as the lobby reads
    /// it back, and 16 bytes on the wire. Godot NetRumble's protocol reference
    /// (https://github.com/microsoft/XBOX-Godot-NetRumble/blob/6db9e8e/docs/protocol.md) gives the text form.
    /// </summary>
    public readonly struct GroupSessionId : IEquatable<GroupSessionId>
    {
        public GroupSessionId(ulong high, ulong low)
        {
            High = high;
            Low = low;
        }

        public ulong High { get; }

        public ulong Low { get; }

        public static bool operator ==(GroupSessionId left, GroupSessionId right) => left.Equals(right);

        public static bool operator !=(GroupSessionId left, GroupSessionId right) => !left.Equals(right);

        /// <summary>Parses 32 lowercase hexadecimal characters.</summary>
        public static bool TryParse(string? text, out GroupSessionId id)
        {
            id = default;

            if (text is null || text.Length != 32 || !IsLowerHex(text))
            {
                return false;
            }

            var high = ulong.Parse(text.Substring(0, 16), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            var low = ulong.Parse(text.Substring(16, 16), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            id = new GroupSessionId(high, low);
            return true;
        }

        public bool Equals(GroupSessionId other) => High == other.High && Low == other.Low;

        public override bool Equals(object? obj) => obj is GroupSessionId other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(High, Low);

        /// <summary>The 32-character form that the lobby stores.</summary>
        public override string ToString()
            => High.ToString("x16", CultureInfo.InvariantCulture) + Low.ToString("x16", CultureInfo.InvariantCulture);

        private static bool IsLowerHex(string text)
        {
            foreach (var character in text)
            {
                if (!((character >= '0' && character <= '9') || (character >= 'a' && character <= 'f')))
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// The optional details of a group phase message, as Godot NetRumble's protocol reference
    /// (https://github.com/microsoft/XBOX-Godot-NetRumble/blob/6db9e8e/docs/protocol.md) lists them.
    /// A missing detail is absent on the wire.
    /// </summary>
    public readonly struct FlowPhaseDetail
    {
        public FlowPhaseDetail(
            int requestId,
            int? remainingMilliseconds,
            GroupSessionId? sessionId,
            FlowStartState? startState,
            GroupFlowReason reason)
        {
            RequestId = requestId;
            RemainingMilliseconds = remainingMilliseconds;
            SessionId = sessionId;
            StartState = startState;
            Reason = reason;
        }

        /// <summary>No details: a plain broadcast of the phase.</summary>
        public static FlowPhaseDetail None => default;

        /// <summary>
        /// The id of the member's state request that this message answers, or 0 for a
        /// broadcast.
        /// </summary>
        public int RequestId { get; }

        /// <summary>The owner's search time left when it sent the message, while searching.</summary>
        public int? RemainingMilliseconds { get; }

        /// <summary>A private match's session id, once its start is committed.</summary>
        public GroupSessionId? SessionId { get; }

        /// <summary>A private match's first start, in an answer while that start is under way.</summary>
        public FlowStartState? StartState { get; }

        /// <summary>Why the last search or private start stopped, or <see cref="GroupFlowReason.None"/>.</summary>
        public GroupFlowReason Reason { get; }
    }

    /// <summary>The round, start generation and match state of a private match's first start.</summary>
    public readonly struct FlowStartState
    {
        public FlowStartState(int round, int startGeneration, MatchState matchState)
        {
            Round = round;
            StartGeneration = startGeneration;
            MatchState = matchState;
        }

        public int Round { get; }

        public int StartGeneration { get; }

        public MatchState MatchState { get; }
    }
}
