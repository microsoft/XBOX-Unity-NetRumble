using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    // An event that PlayerLobbies raises to ILobbyListener. It is a struct, so raising it allocates nothing.
    internal readonly struct LobbyChangedEvent : IListenerEvent<ILobbyListener>
    {
        private readonly LobbyHandle _lobby;
        private readonly LobbyChanges _changes;

        internal LobbyChangedEvent(LobbyHandle lobby, LobbyChanges changes)
        {
            _lobby = lobby;
            _changes = changes;
        }

        [HotPath]
        public void DeliverTo(ILobbyListener listener) => listener.OnLobbyChanged(_lobby, _changes);
    }
}
