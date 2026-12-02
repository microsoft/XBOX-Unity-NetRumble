using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    // An event that PlayerLobbies raises to ILobbyListener. It is a struct, so raising it allocates nothing.
    internal readonly struct MemberAddedEvent : IListenerEvent<ILobbyListener>
    {
        private readonly LobbyHandle _lobby;
        private readonly EntityId _member;

        internal MemberAddedEvent(LobbyHandle lobby, in EntityId member)
        {
            _lobby = lobby;
            _member = member;
        }

        [HotPath]
        public void DeliverTo(ILobbyListener listener) => listener.OnMemberAdded(_lobby, in _member);
    }
}
