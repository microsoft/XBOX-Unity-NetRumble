// The opening of a network: a host's new network or a guest's join.
// Ported from Godot NetRumble party_service.gd and net_manager.gd.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Adapters.PlayFab
{
    public sealed partial class PlayFabPartyNetworks
    {
        // A PrepareHost or a Join: the presence, the PlayFab adapter's create or join, and for a guest the host's
        // player.
        private void AdvanceOpening(Request request)
        {
            if (request.IsDone)
            {
                return;
            }

            if (!request.Started)
            {
                if (request.Abandoned)
                {
                    request.IsDone = true;
                    return;
                }

                if (DeadlinePassed(request))
                {
                    Finish(
                        request,
                        PlatformResult.Fail(
                            PlatformStatus.TimedOut,
                            "The Party network did not start before its deadline."));
                    return;
                }

                TryStartOpening(request);
                return;
            }

            var network = request.Network!;

            // The deadline decides before a late answer of the PlayFab adapter, as at a tick.
            if (DeadlinePassed(request))
            {
                Answer(
                    request,
                    PlatformResult.Fail(
                        PlatformStatus.TimedOut,
                        "The Party network was not ready before its deadline."));
            }

            if (request.HasOperation)
            {
                if ((request.Answered || request.Abandoned) && !request.CancelSent)
                {
                    // The PlayFab adapter ends the operation at once, and it leaves the network, which then ends with
                    // Canceled.
                    _ = request.Operation.Cancel();
                    request.CancelSent = true;
                }

                if (!TryEnd(request, out var ended))
                {
                    return;
                }

                if (ended.Failed)
                {
                    // The PlayFab adapter ends the network after a failed start.
                    Finish(
                        request,
                        KitResults.ToPlatform(
                            request.Kind == Kind.Join ? "PartyNetwork.JoinNetwork" : "PartyNetwork.CreateNetwork",
                            ended));
                    return;
                }

                if (!network.HasEnded && !network.Transport.Connect(_kit.LocalPeerId))
                {
                    Answer(
                        request,
                        PlatformResult.Fail(PlatformStatus.Failed, "The PlayFab adapter gave no peer ID to the local "
                            + "player."));
                }
            }

            if (network.HasEnded || network.IsLeaving)
            {
                Finish(
                    request,
                    PlatformResult.Fail(PlatformStatus.Failed, "The Party network ended before it was ready."));
                return;
            }

            if (network.Transport.HasLoss)
            {
                Answer(
                    request,
                    PlatformResult.Fail(
                        PlatformStatus.Failed,
                        "The host's player left the Party network before the join answered."));
            }

            if (request.Answered || request.Abandoned)
            {
                // Nobody holds the network that the PlayFab adapter made, so the adapter leaves it, once.
                StartOwnLeave(network);
                request.IsDone = true;
                return;
            }

            // A guest waits for the host's player in the network, inside the deadline.
            if (!network.Transport.IsReady)
            {
                return;
            }

            network.IsHeld = true;
            network.Transport.HandOut();
            Answer(request, PlatformResult.Ok(), network.Transport);
            request.IsDone = true;
        }

        private void Finish(Request request, PlatformResult outcome)
        {
            Answer(request, outcome);
            request.IsDone = true;
        }

        private void TryStartOpening(Request request)
        {
            if (_current is { } running)
            {
                // The last network ends after its leave: the request waits for that end, inside its deadline.
                if (!running.IsLeaving)
                {
                    Finish(
                        request,
                        PlatformResult.Fail(
                            PlatformStatus.Failed,
                            "A Party network runs already. Leave it before the next one starts."));
                }

                return;
            }

            if (!_lobbies.TryRead(request.Lobby, out var view))
            {
                Finish(
                    request,
                    PlatformResult.Fail(PlatformStatus.Failed, "The lobby is not held, or its leave has started."));
                return;
            }

            var isHost = request.Kind == Kind.PrepareHost;
            var host = default(EntityId);
            var descriptor = default(NetworkDescriptor);

            if (isHost && !view.LocalPlayerIsOwner)
            {
                Finish(
                    request,
                    PlatformResult.Fail(PlatformStatus.Failed, "Only the lobby's owner hosts its Party network."));
                return;
            }

            if (!isHost)
            {
                if (view.LocalPlayerIsOwner)
                {
                    Finish(
                        request,
                        PlatformResult.Fail(
                            PlatformStatus.Failed,
                            "The lobby's owner hosts the Party network, so it does not join it."));
                    return;
                }

                // The guest waits for the owner's publication in the lobby,
                // for at most its own wait, inside its deadline.
                if (!view.Setup.TryGetProperty(LobbyKeys.PartyDescriptor, out var text) || text.Length == 0
                    || !PlayFabKeys.TryGetEntity(view.Owner, out host))
                {
                    WaitForDescriptor(request);
                    return;
                }

                var read = NetworkDescriptor.FromText(text.AsSpan(), out descriptor);

                if (read.Failed)
                {
                    Finish(request, KitResults.ToPlatform("NetworkDescriptor.FromText", read));
                    return;
                }
            }

            if (_presence.MakeReady(request.Id) is not { } presence)
            {
                return;
            }

            if (presence.Failed)
            {
                Finish(request, presence);
                return;
            }

            OperationHandle operation;
            var started = isHost
                ? _kit.CreateNetwork(request.InvitationId!, out operation)
                : _kit.JoinNetwork(descriptor, request.InvitationId!, out operation);

            if (started.Failed)
            {
                if (!KitResults.IsWorthRetry(started))
                {
                    Finish(
                        request,
                        KitResults.ToPlatform(
                            isHost ? "PartyNetwork.CreateNetwork" : "PartyNetwork.JoinNetwork",
                            started));
                }

                return;
            }

            var network =
                new Network(request.Lobby, new PartyMatchTransport(_kit, _inbox, isHost, host, view.LocalPlayer));
            _networks.Add(network);
            _current = network;
            _inbox.Open(network.Transport);
            request.Network = network;
            request.Started = true;
            request.Operation = operation;
            request.HasOperation = true;
        }

        // A guest's wait for the owner's descriptor has a limit of its own from its first look,
        // as Godot's bounded wait, inside the request's deadline, which the caller checked first.
        // A lobby that shows none in that time ends the join.
        private void WaitForDescriptor(Request request)
        {
            if (request.DescriptorWaitEnds is not { } ends)
            {
                request.DescriptorWaitEnds = Deadline.After(_clock, _descriptorWait);
                return;
            }

            if (ends.HasPassed(_clock))
            {
                Answer(request, NetworkResult.NoDescriptor(request.Lobby, NoDescriptorDetail));
                request.IsDone = true;
            }
        }
    }
}
