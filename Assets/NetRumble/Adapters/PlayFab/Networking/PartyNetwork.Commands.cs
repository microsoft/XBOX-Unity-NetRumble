// The Party network commands: create, join, leave, send, and read a remote player.

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using PartyCSharpSDK;

namespace NetRumble.Adapters.PlayFab.Networking
{
    public sealed partial class PartyNetwork
    {
        /// <summary>
        /// Creates a new network, and connects the local player to it.
        /// </summary>
        /// <param name="invitationId">
        /// The invitation ID of the network: 1 to <see cref="MaxInvitationIdLength"/>
        /// printable ASCII characters, with no space. The players who join give the same ID.
        /// Use an ID that only the players of the match know, such as the lobby's join code.
        /// </param>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the create started. <see cref="KitErrorCode.InvalidArgument"/> for a null ID.
        /// <see cref="KitErrorCode.InvalidText"/> for an ID with another character.
        /// <see cref="KitErrorCode.TextTooLong"/> for an ID that is too long. <see cref="KitErrorCode.InvalidState"/>
        /// when a network runs, or the Party owner is not in the state <see cref="PartyOwnerState.LocalPlayerReady"/>.
        /// The same code with a retry hint while the owner adds the local player. <see cref="KitErrorCode.Offline"/>
        /// when the connectivity gate is sure that the device is offline. <see cref="KitErrorCode.PoolFull"/> when
        /// <see cref="PartyNetworkSettings.MaxOperations"/> handles are not released. The same code, with a retry hint,
        /// while Party has not reported the end of 4 earlier creates, for example creates that the game canceled.
        /// <see cref="KitErrorCode.SdkError"/> with Party's error code when Party refused a step.
        /// Then the PlayFab adapter keeps no network. <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// </returns>
        /// <remarks>
        /// <para>
        /// Party's service creates the network in the region with the lowest latency for this device.
        /// The state is <see cref="PartyNetworkState.Connecting"/> at once. <see cref="Descriptor"/> stays empty
        /// until the network is connected: Party's first descriptor of a new network connects only this device.
        /// Other players can use the descriptor only after the service created the network.
        /// </para>
        /// <para>
        /// The operation ends with success when the local player is in the network and can send: the state is
        /// <see cref="PartyNetworkState.Connected"/>, and <see cref="Descriptor"/> has the descriptor to share.
        /// It ends with <see cref="KitErrorCode.SdkError"/> and Party's error code when Party failed, with a retry
        /// hint when Party's header says that a later try may help. It ends with the same code when the PlayFab adapter
        /// could not read the descriptor to share. <see cref="PartyNetworkSettings.OperationTimeout"/> is its time
        /// limit. A cancel, or the deadline, ends the network too. When the Party owner removes the local player,
        /// also at a restart of the multiplayer services, the operation ends with <see cref="KitErrorCode.Canceled"/>,
        /// and the network ends with <see cref="NetworkEndReason.LocalPlayerRemoved"/>.
        /// Each failure ends the network, and <see cref="IPartyNetworkListener.OnNetworkEnded"/> gives the reason.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult CreateNetwork(string invitationId, out OperationHandle operation)
        {
            operation = default;
            KitResult allowed = CheckStart(invitationId);
            if (allowed.Succeeded)
            {
                allowed = CheckCanConnect();
            }

            if (allowed.Failed)
            {
                return allowed;
            }

            KitResult started = StartConnecting(out operation);
            if (started.Failed)
            {
                return started;
            }

            _invitation.Identifier = invitationId;
            uint error = PartyNetworkCalls.CreateNewNetwork(
                _owner.PartyHandle,
                _owner.LocalUser,
                _networkConfiguration,
                _invitation,
                _tag,
                out PARTY_NETWORK_DESCRIPTOR descriptor);
            _invitation.Identifier = null;
            if (error == PartyCalls.Success)
            {
                // Party reports the end of the create that it accepted,
                // also after the network ended. The tag stays busy until then.
                _tag.StartCreate(_owner.PartyHandle);
            }

            // Party's first descriptor of a new network can connect only this device,
            // and Party cannot serialize it before the service has created the network (Party.h,
            // SerializeNetworkDescriptor). The network reads the descriptor to share when it is connected.
            KitResult outcome = error == PartyCalls.Success
                ? Connect(descriptor, invitationId)
                : KitResult.PartyFailure(KitErrorCode.SdkError, error, false);
            return FinishStart(outcome, ref operation);
        }

        /// <summary>
        /// Joins a network that another player created.
        /// </summary>
        /// <param name="descriptor">The descriptor of the network, as the creator shared it.</param>
        /// <param name="invitationId">The invitation ID that the creator chose,
        /// with the same rules as in <see cref="CreateNetwork"/>.</param>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// The same results as <see cref="CreateNetwork"/>,
        /// and also <see cref="KitErrorCode.InvalidArgument"/> for an empty descriptor.
        /// </returns>
        /// <remarks>
        /// <para>
        /// The state is <see cref="PartyNetworkState.Connecting"/> at once. The operation ends as the operation of
        /// <see cref="CreateNetwork"/> ends. When the state is <see cref="PartyNetworkState.Connected"/>, the listeners
        /// get <see cref="IPartyNetworkListener.OnPlayerJoined"/> for each player who is in the network already.
        /// </para>
        /// <para>
        /// The SDK takes a descriptor only as a string, so each join makes one string.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult JoinNetwork(
            in NetworkDescriptor descriptor,
            string invitationId,
            out OperationHandle operation)
        {
            operation = default;
            KitResult allowed = CheckStart(invitationId);
            if (allowed.Succeeded && descriptor.IsEmpty)
            {
                allowed = KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (allowed.Succeeded)
            {
                allowed = CheckCanConnect();
            }

            if (allowed.Failed)
            {
                return allowed;
            }

            KitResult started = StartConnecting(out operation);
            if (started.Failed)
            {
                return started;
            }

            uint error = PartyNetworkCalls.DeserializeDescriptor(
                descriptor.CopyToString(),
                out PARTY_NETWORK_DESCRIPTOR partyDescriptor);
            KitResult outcome = KitResult.PartyFailure(KitErrorCode.SdkError, error, false);
            if (error == PartyCalls.Success)
            {
                _descriptor = descriptor;
                outcome = Connect(partyDescriptor, invitationId);
            }

            return FinishStart(outcome, ref operation);
        }

        /// <summary>
        /// Leaves the network.
        /// </summary>
        /// <param name="operation">The handle of the operation, or the default handle when the command failed.</param>
        /// <returns>
        /// Success when the leave started. <see cref="KitErrorCode.InvalidState"/> when no network runs,
        /// or a leave of the game runs already. <see cref="KitErrorCode.PoolFull"/> when
        /// <see cref="PartyNetworkSettings.MaxOperations"/> handles are not released.
        /// <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// </returns>
        /// <remarks>
        /// <para>
        /// Party delivers the messages in flight, and then ends the network.
        /// The state is <see cref="PartyNetworkState.Leaving"/> at once. A running create or join ends with
        /// <see cref="KitErrorCode.Canceled"/>. The operation ends with success when the network has ended,
        /// and with <see cref="KitErrorCode.TimedOut"/> when Party did not end it within
        /// <see cref="PartyNetworkSettings.OperationTimeout"/>. The PlayFab adapter forgets the network then. The
        /// listeners get <see cref="IPartyNetworkListener.OnNetworkEnded"/> with <see cref="NetworkEndReason.Left"/>.
        /// </para>
        /// <para>
        /// While the PlayFab adapter leaves the network for another reason, for example a lost connection,
        /// the command takes a handle on that leave, and the first reason stays.
        /// A cancel or the deadline of the create or the join is such a reason, also when no pump has run since:
        /// the network ends with <see cref="NetworkEndReason.Canceled"/> then.
        /// </para>
        /// </remarks>
        [HotPath]
        public KitResult LeaveNetwork(out OperationHandle operation)
        {
            operation = default;
            PartyNetworkState state = _state.Current;
            if (_shuttingDown || state == PartyNetworkState.ShutDown)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (state == PartyNetworkState.NoNetwork || _operations.IsRunning(_leaveOperation))
            {
                return KitResult.Failure(KitErrorCode.InvalidState);
            }

            // A cancel or a deadline that ended the create or the join before this leave keeps its reason.
            ApplyEndedStart(_clock.Now);
            KitResult started = _operations.Start(Deadline(), out operation);
            if (started.Failed)
            {
                return started;
            }

            _leaveOperation = operation;
            StartLeave(NetworkEndReason.Left, KitResult.Failure(KitErrorCode.Canceled));
            return KitResult.Success;
        }

        /// <summary>
        /// Sends a message to every remote player in the network.
        /// </summary>
        /// <param name="bytes">The bytes of the message:
        /// 1 to <see cref="PartyNetworkSettings.MaxMessageBytes"/> bytes. Party copies them during the call.</param>
        /// <param name="delivery">The delivery of the message.</param>
        /// <returns>
        /// Success when Party took the message. That does not prove that a player received it.
        /// <see cref="KitErrorCode.InvalidArgument"/> for an empty message, a message that is too large,
        /// or an unknown delivery. <see cref="KitErrorCode.InvalidState"/> when the state is not
        /// <see cref="PartyNetworkState.Connected"/>. <see cref="KitErrorCode.SdkError"/> with Party's error code
        /// when Party refused the message. <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// </returns>
        /// <remarks>
        /// The message also reaches a player whom the PlayFab adapter does not track,
        /// because the network was full on this device.
        /// </remarks>
        [HotPath]
        public KitResult SendToAll(ReadOnlySpan<byte> bytes, PartyMessageDelivery delivery)
        {
            KitResult allowed = CheckCanSend(bytes, delivery);
            return allowed.Failed ? allowed : SendNow(null, bytes, delivery);
        }

        /// <summary>
        /// Sends a message to one remote player.
        /// </summary>
        /// <param name="peerId">The peer ID of the player, from <see cref="NetworkPlayer.PeerId"/>.</param>
        /// <param name="bytes">The bytes of the message:
        /// 1 to <see cref="PartyNetworkSettings.MaxMessageBytes"/> bytes. Party copies them during the call.</param>
        /// <param name="delivery">The delivery of the message.</param>
        /// <returns>
        /// The same results as <see cref="SendToAll"/>, and also
        /// <see cref="KitErrorCode.NotFound"/> when no tracked player has the peer ID.
        /// </returns>
        [HotPath]
        public KitResult SendTo(int peerId, ReadOnlySpan<byte> bytes, PartyMessageDelivery delivery)
        {
            KitResult allowed = CheckCanSend(bytes, delivery);
            if (allowed.Failed)
            {
                return allowed;
            }

            RemoteNetworkPlayer player = _players.Find(peerId);
            return player is null ? KitResult.Failure(KitErrorCode.NotFound) : SendNow(player.Target, bytes, delivery);
        }

        /// <summary>
        /// Reads one remote player of the network.
        /// </summary>
        /// <param name="index">The index of the player, from 0 to <see cref="RemotePlayerCount"/> minus 1.</param>
        /// <param name="player">The player, or the default value when the call failed.</param>
        /// <returns>
        /// Success, <see cref="KitErrorCode.InvalidArgument"/> for an index out of range,
        /// or <see cref="KitErrorCode.ShutDown"/> after the shutdown has begun.
        /// </returns>
        [HotPath]
        public KitResult GetRemotePlayer(int index, out NetworkPlayer player)
        {
            player = default;
            if (_state.Current == PartyNetworkState.ShutDown)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (index < 0 || index >= RemotePlayerCount)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            player = _players.At(index).ToNetworkPlayer();
            return KitResult.Success;
        }
    }
}
