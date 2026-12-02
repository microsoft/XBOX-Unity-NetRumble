using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    // An event that PlayerLobbies raises to ILobbyListener. It is a struct, so raising it allocates nothing.
    internal readonly struct MemberRemovedEvent : IListenerEvent<ILobbyListener>
    {
        private readonly LobbyHandle _lobby;
        private readonly EntityId _member;
        private readonly LobbyMemberRemovedReason _reason;

        internal MemberRemovedEvent(LobbyHandle lobby, in EntityId member, LobbyMemberRemovedReason reason)
        {
            _lobby = lobby;
            _member = member;
            _reason = reason;
        }

        [HotPath]
        public void DeliverTo(ILobbyListener listener) => listener.OnMemberRemoved(_lobby, in _member, _reason);
    }
}
