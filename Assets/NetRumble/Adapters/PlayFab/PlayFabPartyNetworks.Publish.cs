// The host publishes the network descriptor in its lobby, and publishes it again when it changes.
// Ported from Godot NetRumble party_service.gd and net_manager.gd.
#nullable enable

using System;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Adapters.PlayFab
{
    public sealed partial class PlayFabPartyNetworks
    {
        private void AdvancePublish(Request request)
        {
            if (!request.Started)
            {
                if (request.Abandoned || request.Answered)
                {
                    return;
                }

                if (DeadlinePassed(request))
                {
                    Answer(
                        request,
                        PlatformResult.Fail(PlatformStatus.TimedOut, "The publish did not start before its deadline."));
                    return;
                }

                if (_current is not { IsHeld: true, IsLeaving: false, HasEnded: false } network
                    || network.Lobby != request.Lobby
                    || !network.Transport.IsHost)
                {
                    Answer(
                        request,
                        PlatformResult.Fail(
                            PlatformStatus.Failed,
                            "This device hosts no ready Party network of the lobby."));
                    return;
                }

                var descriptor = _kit.Descriptor;

                if (descriptor.IsEmpty)
                {
                    Answer(
                        request,
                        PlatformResult.Fail(
                            PlatformStatus.Failed,
                            "The PlayFab adapter has no descriptor of the Party network."));
                    return;
                }

                request.Inner = _lobbies.Update(
                    request.Lobby,
                    WithDescriptor(request.Change!, descriptor.CopyToString()),
                    request.Deadline);
                request.Network = network;
                request.Started = true;
                return;
            }

            if (request.HasInnerOutcome)
            {
                request.HasInnerOutcome = false;

                // A late success still publishes the descriptor, so the adapter writes the next one again too.
                if (request.InnerOutcome.Succeeded && request.Network is { } network)
                {
                    network.IsPublished = true;
                    network.PublishBudget = request.Budget;
                }

                Answer(request, request.InnerOutcome);
                return;
            }

            if (DeadlinePassed(request))
            {
                Answer(
                    request,
                    PlatformResult.Fail(
                        PlatformStatus.TimedOut,
                        "The lobby did not show the descriptor before the publish's deadline."));
            }
        }

        // Writes the network's new descriptor in the lobby again, after Party moved the network to another server.
        private void RepublishDescriptor()
        {
            if (_current is not
                    { DescriptorChanged: true, IsPublished: true, IsLeaving: false, HasEnded: false } network
                || !network.Republish.IsNone)
            {
                return;
            }

            var descriptor = _kit.Descriptor;

            if (descriptor.IsEmpty)
            {
                return;
            }

            network.DescriptorChanged = false;
            var entry = new[] { new LobbyEntry(LobbyKeys.PartyDescriptor, descriptor.CopyToString()) };
            var change = new LobbyChange(null, Array.Empty<LobbyProperty>(), entry, Array.Empty<LobbyEntry>());
            network.Republish = _lobbies.Update(network.Lobby, change, Deadline.After(_clock, network.PublishBudget));
        }

        // The lobby service owns a republication that nobody waits for any more.
        private void StopRepublish(Network network)
        {
            if (!network.Republish.IsNone)
            {
                _lobbies.Abandon(network.Republish);
                network.Republish = RequestId.None;
            }
        }
    }
}
