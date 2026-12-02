using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    // An event that PlayerLobbies raises to ILobbyListener. It is a struct, so raising it allocates nothing.
    internal readonly struct MemberChangedEvent : IListenerEvent<ILobbyListener>
    {
        private readonly LobbyHandle _lobby;
        private readonly EntityId _member;

        internal MemberChangedEvent(LobbyHandle lobby, in EntityId member)
        {
            _lobby = lobby;
            _member = member;
        }

        [HotPath]
        public void DeliverTo(ILobbyListener listener) => listener.OnMemberChanged(_lobby, in _member);
    }
}
