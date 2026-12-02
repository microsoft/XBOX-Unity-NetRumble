// The lobby listener, and the record of each network and each request.
// Ported from Godot NetRumble party_service.gd and net_manager.gd.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Adapters.PlayFab
{
    public sealed partial class PlayFabPartyNetworks
    {
        /// <summary>
        /// The PlayFab adapter's listener of the Party network. It runs during the PlayFab adapter's pump,
        /// so it only records what happened; the adapter's update does the rest. It must not throw.
        /// </summary>
        private sealed class Listener : IPartyNetworkEndDetailsListener
        {
            private readonly PlayFabPartyNetworks _owner;

            public Listener(PlayFabPartyNetworks owner) => _owner = owner;

            public void OnPlayerJoined(in NetworkPlayer player) => _owner._current?.Transport.OnPlayerJoined(player);

            public void OnPlayerLeft(in NetworkPlayer player) => _owner._current?.Transport.OnPlayerLeft(player);

            public void OnNetworkEnded(NetworkEndReason reason) => _owner.OnNetworkEnded(reason, KitResult.Success);

            public void OnNetworkEnded(NetworkEndReason reason, in KitResult partyFailure)
                => _owner.OnNetworkEnded(reason, in partyFailure);

            public void OnDescriptorChanged()
            {
                if (_owner._current is { } network)
                {
                    network.DescriptorChanged = true;
                }
            }
        }

        /// <summary>
        /// One network of the PlayFab adapter that the adapter made or joined, from its start until it is settled.
        /// </summary>
        private sealed class Network
        {
            public Network(LobbyHandle lobby, PartyMatchTransport transport)
            {
                Lobby = lobby;
                Transport = transport;
            }

            public LobbyHandle Lobby { get; }

            public PartyMatchTransport Transport { get; }

            // The caller got the transport: its opening answered Ok.
            public bool IsHeld { get; set; }

            // A leave of the caller or of the adapter has started.
            public bool IsLeaving { get; set; }

            // The PlayFab adapter has ended the network.
            public bool HasEnded { get; set; }

            public NetworkEndReason EndReason { get; set; }

            public KitResult EndFailure { get; set; }

            // A leave that the PlayFab adapter could not confirm: owed until a confirmed restart of the multiplayer
            // services.
            public bool LeaveOwed { get; set; }

            // A confirmed restart of the multiplayer services ended the network, so no leave of it is owed any more.
            public bool EndedByRestart { get; set; }

            // A leave that the PlayFab adapter refused: owed until the PlayFab adapter ends the network.
            public bool LeaveFailed { get; set; }

            // The PlayFab adapter had no room for the leave's operation, so the next update starts it again.
            public bool IsLeaveRefusedForAMoment { get; set; }

            // The caller's first leave of the network.
            public Request? Leave { get; set; }

            public OperationHandle LeaveOperation { get; set; }

            public bool HasLeaveOperation { get; set; }

            // Party moved the network to another server since the last publication.
            public bool DescriptorChanged { get; set; }

            // A publish of the descriptor succeeded, so a new descriptor goes to the lobby too.
            public bool IsPublished { get; set; }

            // The time of the last publish, which each republication gets too.
            public TimeSpan PublishBudget { get; set; }

            // The lobby update that writes the new descriptor, or none.
            public RequestId Republish { get; set; }

            // The PlayFab adapter ended the network, and no leave of it is unconfirmed.
            public bool IsEndConfirmed => HasEnded && !LeaveOwed && !HasLeaveOperation;

            // The adapter holds nothing for the network any more.
            public bool IsSettled => IsEndConfirmed;
        }

        /// <summary>One request of the seam, from its call until it is settled.</summary>
        private sealed class Request
        {
            public Request(RequestId id, Kind kind, Deadline deadline, LobbyHandle lobby)
            {
                Id = id;
                Kind = kind;
                Deadline = deadline;
                Lobby = lobby;
            }

            public RequestId Id { get; }

            public Kind Kind { get; }

            public Deadline Deadline { get; }

            public LobbyHandle Lobby { get; }

            public string? InvitationId { get; set; }

            public LobbyChange? Change { get; set; }

            // The time that the caller gave a publish.
            public TimeSpan Budget { get; set; }

            public bool Started { get; set; }

            // A guest's join: the end of its wait for the owner's descriptor,
            // from its first look, or none before that look.
            public Deadline? DescriptorWaitEnds { get; set; }

            // An opening needs no more work of its own.
            public bool IsDone { get; set; }

            // The network that the request made, joined, publishes or leaves.
            public Network? Network { get; set; }

            public OperationHandle Operation { get; set; }

            public bool HasOperation { get; set; }

            public bool CancelSent { get; set; }

            public bool Abandoned { get; set; }

            public bool TimedOut { get; set; }

            public bool Answered { get; set; }

            public PlatformResult Outcome { get; set; }

            // The lobby update of a publish, and its answer.
            public RequestId Inner { get; set; }

            public PlatformResult InnerOutcome { get; set; }

            public bool HasInnerOutcome { get; set; }

            // The first leave of the network, whose answer a second leave takes.
            public Request? First { get; set; }
        }
    }
}
