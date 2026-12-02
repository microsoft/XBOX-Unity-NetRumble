using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    // An event that PlayerLobbies raises to ILobbyListener. It is a struct, so raising it allocates nothing.
    internal readonly struct LobbyEndedEvent : IListenerEvent<ILobbyListener>
    {
        private readonly LobbyHandle _lobby;
        private readonly LobbyEndReason _reason;

        internal LobbyEndedEvent(LobbyHandle lobby, LobbyEndReason reason)
        {
            _lobby = lobby;
            _reason = reason;
        }

        [HotPath]
        public void DeliverTo(ILobbyListener listener) => listener.OnLobbyEnded(_lobby, _reason);
    }
}
