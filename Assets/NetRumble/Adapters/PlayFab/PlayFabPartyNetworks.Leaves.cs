// The leave of each network, and the end of networks after a restart or a shutdown.
// Ported from Godot NetRumble party_service.gd and net_manager.gd.
#nullable enable

using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform;

namespace NetRumble.Adapters.PlayFab
{
    public sealed partial class PlayFabPartyNetworks
    {
        private void AdvanceLeave(Request request)
        {
            if (request.Answered)
            {
                return;
            }

            var network = request.Network;

            if (!request.Started)
            {
                request.Started = true;

                // A network that the adapter does not hold, or that has ended, is left already.
                if (network is null || (network.HasEnded && network.Leave is null))
                {
                    Answer(request, PlatformResult.Ok());
                    return;
                }

                // A second leave starts no work in the PlayFab adapter, and it takes the answer of the first.
                if (network.Leave != request)
                {
                    request.First = network.Leave;
                    return;
                }

                StartKitLeave(network, request);
                return;
            }

            if (request.First is { } first)
            {
                if (first.Answered)
                {
                    Answer(request, first.Outcome);
                }
                else if (network is { HasEnded: true })
                {
                    Answer(request, network.IsEndConfirmed ? PlatformResult.Ok() : UnconfirmedLeave());
                }
                else if (DeadlinePassed(request))
                {
                    Answer(
                        request,
                        PlatformResult.Fail(
                            PlatformStatus.TimedOut,
                            "The PlayFab adapter did not end the Party network before the leave's deadline."));
                }

                return;
            }

            // The end of the network answers the leave. A leave that timed out stays unsettled until that end.
            if (DeadlinePassed(request))
            {
                Answer(
                    request,
                    PlatformResult.Fail(
                        PlatformStatus.TimedOut,
                        "The PlayFab adapter did not end the Party network before the leave's deadline."));
            }
        }

        private static PlatformResult UnconfirmedLeave()
            => PlatformResult.Fail(
                PlatformStatus.TimedOut,
                "The PlayFab adapter could not confirm the end of the Party network after its leave.");

        private void BeginLeaving(Network network)
        {
            network.IsLeaving = true;
            network.Transport.Stop();
            StopRepublish(network);
        }

        // Starts the leave of the network in the PlayFab adapter. The leave's answer comes when the PlayFab adapter
        // ends the network.
        private void StartKitLeave(Network network, Request? request)
        {
            network.IsLeaveRefusedForAMoment = false;
            var started = _kit.LeaveNetwork(out var operation);

            if (started.Succeeded)
            {
                network.LeaveOperation = operation;
                network.HasLeaveOperation = true;
                return;
            }

            switch (started.Code)
            {
                // The PlayFab adapter leaves the network already for another reason, or its end is on the way,
                // or the PlayFab adapter shuts down and ends it with its shutdown. That end answers the leave.
                case KitErrorCode.InvalidState:
                case KitErrorCode.ShutDown:
                    return;

                // No room for the operation: the next update tries again.
                case KitErrorCode.PoolFull:
                    network.IsLeaveRefusedForAMoment = true;
                    return;

                default:
                    if (request is not null)
                    {
                        Answer(request, KitResults.ToPlatform("PartyNetwork.LeaveNetwork", started));
                    }

                    network.LeaveFailed = true;
                    return;
            }
        }

        // The adapter leaves a network that nobody holds:
        // the network of an opening that its caller gave back, or that failed late.
        private void StartOwnLeave(Network network)
        {
            if (!network.IsLeaving && !network.HasEnded)
            {
                BeginLeaving(network);
                StartKitLeave(network, null);
            }
        }

        // Reads the end of an operation once, and releases its handle.
        private static bool TryEnd(Request request, out KitResult ended)
        {
            if (!request.Operation.TryGetResult(out ended))
            {
                return false;
            }

            _ = request.Operation.Release();
            request.HasOperation = false;
            return true;
        }

        /// <summary>
        /// The read of the end of a leave in the PlayFab adapter: true, with the result of the leave's operation,
        /// once that operation has ended. The handle stays held, and the adapter releases it.
        /// </summary>
        internal static bool ReadKitLeaveEnd(OperationHandle leave, out KitResult ended)
            => leave.TryGetResult(out ended);

        // Reads the end of a network's leave once. The PlayFab adapter ends the operation with success when the network
        // has ended. A leave's answer that comes after a confirmed restart changes nothing: the restart ended the
        // network.
        private void ReadLeave(Network network)
        {
            if (network.HasLeaveOperation && _readLeaveEnd(network.LeaveOperation, out var left))
            {
                _ = network.LeaveOperation.Release();
                network.HasLeaveOperation = false;
                network.LeaveOwed = !network.EndedByRestart && (network.LeaveOwed || left.Failed);
            }
        }

        // After the PlayFab adapter's shutdown, its listener hears no more ends,
        // and nothing more can run: every network counts as ended.
        private void EndAllAfterShutdown()
        {
            if (_kit.State != PartyNetworkState.ShutDown)
            {
                return;
            }

            foreach (var network in _networks)
            {
                if (!network.HasEnded)
                {
                    network.HasEnded = true;
                    network.EndReason = NetworkEndReason.Left;
                    _ended.Add(network);
                }
            }

            _current = null;
        }

        // Each network that the PlayFab adapter ended: its leave is answered, and a working transport hears of the
        // loss.
        private void EndNetworksThatEnded()
        {
            if (_endedInPump is { } endedInPump)
            {
                _endedInPump = null;
                _ended.Add(endedInPump);
            }

            foreach (var network in _ended)
            {
                ReadLeave(network);

                if (network.Leave is { Answered: false } leave)
                {
                    Answer(leave, network.IsEndConfirmed ? PlatformResult.Ok() : UnconfirmedLeave());
                }

                network.Transport.End(EndOf(network.EndReason, network.EndFailure));
                StopRepublish(network);
            }

            _ended.Clear();
        }

        // Releases each leave operation that has ended, and starts again each leave that the PlayFab adapter had no
        // room for.
        private void TendLeaves()
        {
            foreach (var network in _networks)
            {
                ReadLeave(network);

                if (network.IsLeaveRefusedForAMoment && !network.HasEnded && !network.HasLeaveOperation)
                {
                    StartKitLeave(network, network.Leave);
                }
            }
        }
    }
}
