using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.Runtime;
using PF = global::PlayFab;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Multiplayer
{
    // The lobby feature's side of the PlayFab Multiplayer library: MultiplayerLibrary gives it each lobby state change
    // of the SDK. The library calls it on the main thread, during the pump, while the SDK processes its state changes.
    // The data of a call belongs to the SDK and is valid only during the call. An implementation must not throw:
    // the SDK finishes its batch of state changes only when every handler returns.
    internal interface ILobbyStateChangeSink
    {
        [HotPath]
        void OnCreateAndJoinCompleted(PFMultiplayer.Lobby lobby, int result);

        [HotPath]
        void OnJoinCompleted(PFMultiplayer.Lobby lobby, int result);

        [HotPath]
        void OnMemberAdded(PFMultiplayer.Lobby lobby, PF.PFEntityKey member);

        [HotPath]
        void OnMemberRemoved(
            PFMultiplayer.Lobby lobby,
            PF.PFEntityKey member,
            PFMultiplayer.LobbyMemberRemovedReason reason);

        [HotPath]
        void OnUpdated(PFMultiplayer.Lobby lobby, in SdkLobbyUpdate update);

        [HotPath]
        void OnPostUpdateCompleted(PFMultiplayer.Lobby lobby, int result);

        [HotPath]
        void OnLeaveCompleted(PFMultiplayer.Lobby lobby);

        [HotPath]
        void OnDisconnected(PFMultiplayer.Lobby lobby);

        [HotPath]
        void OnFindLobbiesCompleted(IList<PFMultiplayer.LobbySearchResult> results, int result);
    }
}
