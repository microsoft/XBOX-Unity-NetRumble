#nullable enable

namespace NetRumble.Core.Net.Wire
{
    /// <summary>
    /// The layouts of the four matchmaking group messages of Godot NetRumble's protocol
    /// reference (https://github.com/microsoft/XBOX-Godot-NetRumble/blob/6db9e8e/docs/protocol.md).
    /// This codec does not send or judge the messages.
    /// </summary>
    /// <remarks>
    /// A phase message carries a flag byte after the phase. Each set bit adds one detail, in
    /// bit order: the request id, the search time left, the session id, the start state,
    /// and the reason code.
    /// </remarks>
    internal static class GroupFlowCodec
    {
        private const byte HasRequestId = 1;
        private const byte HasRemaining = 2;
        private const byte HasSessionId = 4;
        private const byte HasStartState = 8;
        private const byte HasReason = 16;
        private const byte KnownFlags = HasRequestId | HasRemaining | HasSessionId | HasStartState | HasReason;

        private const int SessionIdBytes = 2 * WireSize.ULong;
        private const int StartStateBytes = (2 * WireSize.Int) + WireSize.Byte;

        public const int PhaseMin = WireSize.Int + WireSize.Byte + WireSize.Byte;

        public const int PhaseMax =
            PhaseMin + WireSize.Int + WireSize.Int + SessionIdBytes + StartStateBytes + WireSize.Byte;

        public const int AckBytes = WireSize.Int + WireSize.Byte;

        public const int LeaveBytes = WireSize.Int;

        public const int StateRequestBytes = 2 * WireSize.Int;

        // --- Phase (owner to members) -------------------------------------------

        public static void WritePhase(
            ref MessageWriter writer,
            int epoch,
            GroupFlowPhase phase,
            in FlowPhaseDetail detail)
        {
            var flags = (byte)0;

            if (detail.RequestId > 0)
            {
                flags |= HasRequestId;
            }

            if (detail.RemainingMilliseconds.HasValue)
            {
                flags |= HasRemaining;
            }

            if (detail.SessionId.HasValue)
            {
                flags |= HasSessionId;
            }

            if (detail.StartState.HasValue)
            {
                flags |= HasStartState;
            }

            if (detail.Reason != GroupFlowReason.None)
            {
                flags |= HasReason;
            }

            writer.WriteInt(epoch);
            writer.WriteByte((byte)phase);
            writer.WriteByte(flags);

            if ((flags & HasRequestId) != 0)
            {
                writer.WriteInt(detail.RequestId);
            }

            if (detail.RemainingMilliseconds is { } remaining)
            {
                writer.WriteInt(remaining);
            }

            if (detail.SessionId is { } sessionId)
            {
                writer.WriteULong(sessionId.High);
                writer.WriteULong(sessionId.Low);
            }

            if (detail.StartState is { } start)
            {
                writer.WriteInt(start.Round);
                writer.WriteInt(start.StartGeneration);
                writer.WriteByte((byte)start.MatchState);
            }

            if ((flags & HasReason) != 0)
            {
                writer.WriteByte((byte)detail.Reason);
            }
        }

        public static bool TryReadPhase(
            ref MessageReader reader,
            out int epoch,
            out GroupFlowPhase phase,
            out FlowPhaseDetail detail)
        {
            phase = default;
            detail = default;

            if (!reader.TryReadInt(out epoch)
                || epoch < 0
                || !TryReadPhaseValue(ref reader, out phase)
                || !reader.TryReadByte(out var flags)
                || (flags & ~KnownFlags) != 0)
            {
                return false;
            }

            var requestId = 0;
            int? remaining = null;
            GroupSessionId? sessionId = null;
            FlowStartState? startState = null;
            var reason = GroupFlowReason.None;

            if ((flags & HasRequestId) != 0 && (!reader.TryReadInt(out requestId) || requestId <= 0))
            {
                return false;
            }

            if ((flags & HasRemaining) != 0)
            {
                if (!reader.TryReadInt(out var milliseconds) || milliseconds < 0)
                {
                    return false;
                }

                remaining = milliseconds;
            }

            if ((flags & HasSessionId) != 0)
            {
                if (!reader.TryReadULong(out var high) || !reader.TryReadULong(out var low))
                {
                    return false;
                }

                sessionId = new GroupSessionId(high, low);
            }

            if ((flags & HasStartState) != 0)
            {
                if (!reader.TryReadInt(out var round)
                    || round < 0
                    || !reader.TryReadInt(out var generation)
                    || generation < 1
                    || !SessionCodec.TryReadMatchState(ref reader, out var matchState))
                {
                    return false;
                }

                startState = new FlowStartState(round, generation, matchState);
            }

            if ((flags & HasReason) != 0)
            {
                if (!reader.TryReadByte(out var rawReason)
                    || rawReason == (byte)GroupFlowReason.None
                    || rawReason > (byte)GroupFlowReason.PrivateStartCancelled)
                {
                    return false;
                }

                reason = (GroupFlowReason)rawReason;
            }

            detail = new FlowPhaseDetail(requestId, remaining, sessionId, startState, reason);
            return true;
        }

        // --- Member reports (members to owner) ----------------------------------

        public static void WriteAck(ref MessageWriter writer, int epoch, GroupFlowPhase phase)
        {
            writer.WriteInt(epoch);
            writer.WriteByte((byte)phase);
        }

        /// <summary>
        /// Reads a member's report. Only the five phases that Godot's owner judges are reports.
        /// </summary>
        public static bool TryReadAck(ref MessageReader reader, out int epoch, out GroupFlowPhase phase)
        {
            phase = default;

            if (!reader.TryReadInt(out epoch) || epoch < 0 || !TryReadPhaseValue(ref reader, out phase))
            {
                return false;
            }

            return phase == GroupFlowPhase.Gathering
                || phase == GroupFlowPhase.Freezing
                || phase == GroupFlowPhase.PrivatePreparing
                || phase == GroupFlowPhase.CommittingStart
                || phase == GroupFlowPhase.Cancelling;
        }

        public static void WriteLeave(ref MessageWriter writer, int epoch) => writer.WriteInt(epoch);

        public static bool TryReadLeave(ref MessageReader reader, out int epoch)
            => reader.TryReadInt(out epoch) && epoch >= 0;

        public static void WriteStateRequest(ref MessageWriter writer, int requestId, int knownEpoch)
        {
            writer.WriteInt(requestId);
            writer.WriteInt(knownEpoch);
        }

        /// <summary>
        /// Reads a member's state request. The request id is positive, and the known epoch is
        /// an attempt number, or -1 for none, as in Godot.
        /// </summary>
        public static bool TryReadStateRequest(ref MessageReader reader, out int requestId, out int knownEpoch)
        {
            knownEpoch = -1;

            return reader.TryReadInt(out requestId)
                && requestId > 0
                && reader.TryReadInt(out knownEpoch)
                && knownEpoch >= -1;
        }

        private static bool TryReadPhaseValue(ref MessageReader reader, out GroupFlowPhase phase)
        {
            var ok = reader.TryReadByte(out var raw) && raw <= (byte)GroupFlowPhase.PrivatePreparing;
            phase = ok ? (GroupFlowPhase)raw : default;
            return ok;
        }
    }
}
