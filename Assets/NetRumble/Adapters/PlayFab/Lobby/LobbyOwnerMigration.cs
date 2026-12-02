namespace NetRumble.Adapters.PlayFab.Lobby
{
    /// <summary>
    /// How PlayFab chooses a new owner of a lobby.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The PlayFab adapter cannot change the owner itself. So only PlayFab chooses a new owner, with
    /// <see cref="Automatic"/>.
    /// </para>
    /// <para>
    /// With <see cref="Manual"/> and <see cref="None"/>, a lobby has no owner after its owner leaves,
    /// while other members stay. A search must not find such a lobby.
    /// So the PlayFab adapter allows <see cref="Manual"/> and <see cref="None"/> only for a
    /// <see cref="LobbyAccess.Private"/> lobby, which no search finds.
    /// <see cref="PlayerLobbies.CreateLobby"/> and <see cref="PlayerLobbies.UpdateLobby"/>
    /// return <see cref="Runtime.KitErrorCode.InvalidArgument"/> for another access.
    /// </para>
    /// </remarks>
    public enum LobbyOwnerMigration
    {
        /// <summary>
        /// When the owner disconnects, PlayFab chooses a new owner from the connected members at random.
        /// </summary>
        Automatic = 0,

        /// <summary>
        /// When the owner disconnects, the lobby has no owner until a member makes itself the owner.
        /// The PlayFab adapter cannot make a member the owner, so the lobby stays without an owner. Only for a private
        /// lobby.
        /// </summary>
        Manual = 1,

        /// <summary>
        /// PlayFab never chooses a new owner. Godot NetRumble uses this policy,
        /// because its host owns the match. Only for a private lobby.
        /// </summary>
        None = 2,
    }
}
