#nullable enable

using System;
using NetRumble.Core.Diagnostics;
using NetRumble.Core.Net.Wire;

namespace NetRumble.Core.Net
{
    /// <summary>Handles the group owner's phase message on a member.</summary>
    public delegate void FlowPhaseHandler(int epoch, GroupFlowPhase phase, FlowPhaseDetail detail);

    /// <summary>
    /// The four matchmaking group messages of Godot NetRumble's protocol reference
    /// (https://github.com/microsoft/XBOX-Godot-NetRumble/blob/6db9e8e/docs/protocol.md).
    /// They travel only inside a group's staging lobby, while the
    /// group readies, searches, comes back from a search, or starts a private match of its own.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The group owner hosts the staging network, so the owner sends the phase messages and
    /// the members send the other three. The gate drops any of them from the wrong sender
    /// and drops a member message from a peer that is not on the roster.
    /// </para>
    /// <para>
    /// This class only carries the messages. It sends a message when its caller asks.
    /// The caller decides when to send, judges the epochs and keeps the budgets. A call
    /// from the wrong side does nothing.
    /// </para>
    /// </remarks>
    public sealed class GroupFlowChannel
    {
        private readonly MatchMessenger _messenger;
        private readonly IMatchDiagnostics _diagnostics;
        private readonly bool _isHost;

        internal GroupFlowChannel(MatchMessenger messenger, IMatchDiagnostics diagnostics, bool isHost)
        {
            _messenger = messenger;
            _diagnostics = diagnostics;
            _isHost = isHost;
        }

        /// <summary>Member: the owner's phase for the current attempt arrived.</summary>
        public event FlowPhaseHandler? PhaseReceived;

        /// <summary>
        /// Owner: a member acknowledged a phase, or asked to stop the search. Carries the
        /// member's peer id, the attempt's epoch and the phase.
        /// </summary>
        public event Action<int, int, GroupFlowPhase>? AckReceived;

        /// <summary>Owner: a member is leaving mid-search. Carries its peer id and the epoch.</summary>
        public event Action<int, int>? LeaveReceived;

        /// <summary>
        /// Owner: a member asked for the owner's current state. Carries its peer id, the
        /// request id and the epoch that the member knows.
        /// </summary>
        public event Action<int, int, int>? StateRequested;

        /// <summary>Owner: sends the phase of the current attempt to every member.</summary>
        public void BroadcastPhase(int epoch, GroupFlowPhase phase, in FlowPhaseDetail detail)
        {
            if (!_isHost)
            {
                return;
            }

            var writer = _messenger.Begin(MessageType.FlowPhase);
            GroupFlowCodec.WritePhase(ref writer, epoch, phase, detail);
            _messenger.SendToPlayers(ref writer);
        }

        /// <summary>Owner: answers one member's state request, with that request's id in the detail.</summary>
        public void SendPhaseTo(int peerId, int epoch, GroupFlowPhase phase, in FlowPhaseDetail detail)
        {
            if (!_isHost)
            {
                return;
            }

            var writer = _messenger.Begin(MessageType.FlowPhase);
            GroupFlowCodec.WritePhase(ref writer, epoch, phase, detail);
            _messenger.SendTo(peerId, ref writer);
        }

        /// <summary>Member: acknowledges a phase, or asks the owner to stop the search.</summary>
        public void SendAck(int epoch, GroupFlowPhase phase)
        {
            if (_isHost)
            {
                return;
            }

            var writer = _messenger.Begin(MessageType.FlowAck);
            GroupFlowCodec.WriteAck(ref writer, epoch, phase);
            _messenger.SendToHost(ref writer);
        }

        /// <summary>Member: says that it is leaving mid-search, before it disconnects.</summary>
        public void SendLeave(int epoch)
        {
            if (_isHost)
            {
                return;
            }

            var writer = _messenger.Begin(MessageType.FlowLeave);
            GroupFlowCodec.WriteLeave(ref writer, epoch);
            _messenger.SendToHost(ref writer);
        }

        /// <summary>Member: asks the owner for its current state.</summary>
        public void RequestState(int requestId, int knownEpoch)
        {
            if (_isHost)
            {
                return;
            }

            var writer = _messenger.Begin(MessageType.FlowStateRequest);
            GroupFlowCodec.WriteStateRequest(ref writer, requestId, knownEpoch);
            _messenger.SendToHost(ref writer);
        }

        /// <summary>Decodes a group message that passed the gate and raises its event.</summary>
        internal void Receive(MessageType type, int senderPeerId, ReadOnlySpan<byte> payload)
        {
            var reader = new MessageReader(payload);

            switch (type)
            {
                case MessageType.FlowPhase
                    when GroupFlowCodec.TryReadPhase(ref reader, out var epoch, out var phase, out var detail)
                        && reader.IsFullyConsumed:
                    PhaseReceived?.Invoke(epoch, phase, detail);
                    return;

                case MessageType.FlowAck
                    when GroupFlowCodec.TryReadAck(ref reader, out var epoch, out var phase) && reader.IsFullyConsumed:
                    AckReceived?.Invoke(senderPeerId, epoch, phase);
                    return;

                case MessageType.FlowLeave
                    when GroupFlowCodec.TryReadLeave(ref reader, out var epoch) && reader.IsFullyConsumed:
                    LeaveReceived?.Invoke(senderPeerId, epoch);
                    return;

                case MessageType.FlowStateRequest
                    when GroupFlowCodec.TryReadStateRequest(ref reader, out var requestId, out var knownEpoch)
                        && reader.IsFullyConsumed:
                    StateRequested?.Invoke(senderPeerId, requestId, knownEpoch);
                    return;
            }

            _diagnostics.MessageDropped(type, senderPeerId, MessageDropReason.Malformed);
        }
    }
}
