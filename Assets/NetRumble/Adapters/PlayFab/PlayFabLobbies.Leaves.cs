// The leave and the end of each lobby.
// Ported from Godot NetRumble party_service.gd.
#nullable enable

using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform;

namespace NetRumble.Adapters.PlayFab
{
    public sealed partial class PlayFabLobbies
    {
        private void AdvanceLeave(Request request)
        {
            var lobby = request.Lobby;

            if (!request.Started)
            {
                request.Started = true;

                // A lobby that the adapter does not hold, or that has ended, is left already.
                if (lobby is null || lobby.HasEnded || !lobby.IsHeld)
                {
                    Answer(request, PlatformResult.Ok());
                    return;
                }

                // A second leave starts no work in the PlayFab adapter, and it takes the answer of the first.
                if (lobby.Leave != request)
                {
                    request.First = lobby.Leave;
                    return;
                }

                StartKitLeave(lobby, request);
                return;
            }

            if (request.First is { } first)
            {
                if (first.Answered)
                {
                    Answer(request, first.Outcome);
                }
                else if (lobby is { HasEnded: true })
                {
                    Answer(request, PlatformResult.Ok());
                }
                else if (DeadlinePassed(request))
                {
                    Answer(
                        request,
                        PlatformResult.Fail(
                            PlatformStatus.TimedOut,
                            "The PlayFab adapter did not end the lobby before the leave's deadline."));
                }

                return;
            }

            if (DeadlinePassed(request) && lobby is not null)
            {
                // The lobby stays owed until the PlayFab adapter ends it.
                Answer(
                    request,
                    PlatformResult.Fail(
                        PlatformStatus.TimedOut,
                        "The PlayFab adapter did not end the lobby before the leave's deadline."));
                lobby.LeaveOwed = true;
            }
        }

        // Starts the leave of a lobby in the PlayFab adapter. The leave's answer comes when the PlayFab adapter ends
        // the lobby.
        private void StartKitLeave(Lobby lobby, Request? request)
        {
            lobby.IsLeaving = true;
            lobby.IsLeaveRefusedForAMoment = false;
            var started = _kit.LeaveLobby(lobby.Kit, out var operation);

            if (started.Succeeded)
            {
                lobby.LeaveOperation = operation;
                lobby.HasLeaveOperation = true;
                return;
            }

            switch (started.Code)
            {
                // The lobby has ended already. Its end in the next pump answers the leave.
                case KitErrorCode.InvalidHandle:
                    lobby.HasEnded = true;
                    _ended.Add(lobby);
                    return;

                // The PlayFab adapter leaves the lobby already, or it retries a refused leave by itself once a second.
                case KitErrorCode.InvalidState:
                case KitErrorCode.SdkError:
                    return;

                // No room for the operation: the next update tries again.
                case KitErrorCode.PoolFull:
                    lobby.IsLeaveRefusedForAMoment = true;
                    return;

                default:
                    if (request is not null)
                    {
                        AnswerKitFailure(request, "PlayerLobbies.LeaveLobby", started);
                    }

                    lobby.LeaveOwed = true;
                    return;
            }
        }

        // The adapter leaves a lobby that nobody holds:
        // the late lobby of a create that its caller gave back, or that timed out.
        private void StartOwnLeave(Lobby lobby)
        {
            if (!lobby.IsLeaving && !lobby.HasEnded)
            {
                StartKitLeave(lobby, null);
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

        // Each lobby that the PlayFab adapter ended in its pump: its leave is answered,
        // its open requests fail, and the caller hears of its loss when the caller did not leave it.
        private void EndLobbiesThatEnded()
        {
            for (var index = 0; index < _byKit.Count; index++)
            {
                if (_byKit[index] is { EndedInPump: true } ended)
                {
                    ended.EndedInPump = false;
                    _ended.Add(ended);
                }
            }

            foreach (var lobby in _ended)
            {
                _lobbies.Remove(lobby.Handle.Value);
                RemoveByKit(lobby.Kit);

                if (lobby.Leave is { } leave && !leave.Answered)
                {
                    Answer(leave, PlatformResult.Ok());
                }

                if (lobby.IsHeld && !lobby.IsLeaving && !lobby.WasLost)
                {
                    lobby.WasLost = true;
                    _lost.Add(lobby.Handle);
                }

                if (lobby.HasLeaveOperation)
                {
                    _closingLeaves.Add(lobby);
                }
            }

            _ended.Clear();
        }

        // Releases each leave operation that has ended, and starts again each leave that the PlayFab adapter had no
        // room for.
        private void TendLeaves()
        {
            foreach (var lobby in _lobbies.Values)
            {
                if (lobby.HasLeaveOperation && lobby.LeaveOperation.TryGetResult(out _))
                {
                    _ = lobby.LeaveOperation.Release();
                    lobby.HasLeaveOperation = false;
                }

                if (lobby.IsLeaveRefusedForAMoment && !lobby.HasEnded && !lobby.HasLeaveOperation)
                {
                    StartKitLeave(lobby, lobby.Leave);
                }
            }

            for (var index = _closingLeaves.Count - 1; index >= 0; index--)
            {
                var lobby = _closingLeaves[index];

                if (lobby.LeaveOperation.TryGetResult(out _))
                {
                    _ = lobby.LeaveOperation.Release();
                    lobby.HasLeaveOperation = false;
                    _closingLeaves.RemoveAt(index);
                }
            }
        }
    }
}
