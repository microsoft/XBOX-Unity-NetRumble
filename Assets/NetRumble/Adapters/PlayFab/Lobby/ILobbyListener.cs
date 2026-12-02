using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    /// <summary>
    /// The game's listener of lobby events. Add it once with <see cref="PlayerLobbies.Listeners"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The PlayFab adapter calls the listener on the main thread, during the pump. The data of an event is valid only
    /// during the call. Each ID is a value of fixed size. Copy what you keep. The listener must not throw.
    /// When it throws, the PlayFab adapter logs the HRESULT of the exception, and it gives the event to the other
    /// listeners.
    /// </para>
    /// <para>
    /// The events tell the game about changes of a lobby after the lobby is <see cref="LobbyState.Joined"/>.
    /// The first members and properties of a lobby are ready when its create or join operation succeeds. Read them then
    /// with the queries. Each lobby handle gets exactly one <see cref="OnLobbyEnded"/>, unless the shutdown has begun.
    /// </para>
    /// </remarks>
    public interface ILobbyListener
    {
        /// <summary>
        /// Called when a member joins a lobby.
        /// </summary>
        /// <param name="lobby">The lobby.</param>
        /// <param name="member">The ID of the member's entity.</param>
        [HotPath]
        void OnMemberAdded(LobbyHandle lobby, in EntityId member);

        /// <summary>
        /// Called when a member leaves a lobby.
        /// </summary>
        /// <param name="lobby">The lobby.</param>
        /// <param name="member">The ID of the member's entity.</param>
        /// <param name="reason">Why the member left.</param>
        [HotPath]
        void OnMemberRemoved(LobbyHandle lobby, in EntityId member, LobbyMemberRemovedReason reason);

        /// <summary>
        /// Called when the owner of a lobby changes.
        /// </summary>
        /// <param name="lobby">The lobby.</param>
        /// <param name="owner">The ID of the new owner's entity,
        /// or the default value when the lobby has no owner now.</param>
        [HotPath]
        void OnOwnerChanged(LobbyHandle lobby, in EntityId owner);

        /// <summary>
        /// Called when the properties or the settings of a lobby change.
        /// </summary>
        /// <param name="lobby">The lobby.</param>
        /// <param name="changes">What changed.</param>
        [HotPath]
        void OnLobbyChanged(LobbyHandle lobby, LobbyChanges changes);

        /// <summary>
        /// Called when the properties of a member change.
        /// </summary>
        /// <param name="lobby">The lobby.</param>
        /// <param name="member">The ID of the member's entity.</param>
        [HotPath]
        void OnMemberChanged(LobbyHandle lobby, in EntityId member);

        /// <summary>
        /// Called once when a lobby ends for the local player. After the call, the handle is not valid.
        /// </summary>
        /// <param name="lobby">The lobby.</param>
        /// <param name="reason">Why the lobby ended.</param>
        [HotPath]
        void OnLobbyEnded(LobbyHandle lobby, LobbyEndReason reason);
    }
}
