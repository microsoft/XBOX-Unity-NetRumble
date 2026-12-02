using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    // An event that PlayerLobbies raises to ILobbyListener. It is a struct, so raising it allocates nothing.
    internal readonly struct OwnerChangedEvent : IListenerEvent<ILobbyListener>
    {
        private readonly LobbyHandle _lobby;
        private readonly EntityId _owner;

        internal OwnerChangedEvent(LobbyHandle lobby, in EntityId owner)
        {
            _lobby = lobby;
            _owner = owner;
        }

        [HotPath]
        public void DeliverTo(ILobbyListener listener) => listener.OnOwnerChanged(_lobby, in _owner);
    }
}
