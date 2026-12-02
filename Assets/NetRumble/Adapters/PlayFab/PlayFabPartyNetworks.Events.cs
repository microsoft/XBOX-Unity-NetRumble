// The events of the networks, and the answers of the lobby and the Party networks.
// Ported from Godot NetRumble party_service.gd and net_manager.gd.
#nullable enable

using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Adapters.PlayFab
{
    public sealed partial class PlayFabPartyNetworks
    {
        // The events go out after the frame's work, so a handler may call the adapter at once.
        private void RaiseEvents()
        {
            for (var index = 0; index < _answers.Count; index++)
            {
                var (request, result) = _answers[index];
                RequestCompleted?.Invoke(request, result);
            }

            _answers.Clear();

            for (var index = 0; index < _networks.Count; index++)
            {
                _networks[index].Transport.Raise();
            }
        }

        private void OnLobbyAnswer(RequestId id, LobbyResult result)
        {
            foreach (var request in _requests)
            {
                if (request.Kind == Kind.Publish && request.Started && request.Inner == id)
                {
                    request.InnerOutcome = result.Outcome;
                    request.HasInnerOutcome = true;
                    return;
                }
            }

            foreach (var network in _networks)
            {
                if (network.Republish == id)
                {
                    network.Republish = RequestId.None;
                    return;
                }
            }
        }

        private void OnNetworkEnded(NetworkEndReason reason, in KitResult partyFailure)
        {
            if (_current is { } network)
            {
                network.HasEnded = true;
                network.EndReason = reason;
                network.EndFailure = partyFailure;
                _endedInPump = network;
                _current = null;
            }
        }
    }
}
