using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    /// <summary>
    /// The changes that <see cref="PlayerLobbies.UpdateLobby"/> asks
    /// PlayFab to make to a lobby. Only the owner may make them.
    /// </summary>
    /// <remarks>
    /// The game makes it once, at start-up, and fills it again for each update. Filling it allocates nothing.
    /// A value that the game does not set does not change. <see cref="PlayerLobbies.UpdateLobby"/> copies the options,
    /// so the game can change them at once. Use it on the main thread only.
    /// </remarks>
    public sealed class LobbyUpdateOptions
    {
        /// <summary>
        /// Makes empty options, which change nothing.
        /// </summary>
        /// <remarks>It allocates its property lists here, at start-up.</remarks>
        public LobbyUpdateOptions()
        {
            SearchProperties = new LobbyPropertySet();
            LobbyProperties = new LobbyPropertySet();
        }

        /// <summary>
        /// Gets the search properties to add, change or delete. The value null deletes a property.
        /// </summary>
        /// <remarks>
        /// Do not use <see cref="LobbySettings.JoinCodeKey"/> or <see cref="LobbySettings.NameKey"/> here:
        /// call <see cref="SetJoinCode"/> and <see cref="SetName"/>.
        /// </remarks>
        public LobbyPropertySet SearchProperties { get; }

        /// <summary>
        /// Gets the lobby properties to add, change or delete. The value null deletes a property.
        /// </summary>
        public LobbyPropertySet LobbyProperties { get; }

        internal bool ChangesMaxMembers { get; private set; }

        internal int MaxMembers { get; private set; }

        internal bool ChangesAccess { get; private set; }

        internal LobbyAccess Access { get; private set; }

        internal bool ChangesLock { get; private set; }

        internal bool Locked { get; private set; }

        internal bool ChangesJoinCode { get; private set; }

        internal JoinCode JoinCode { get; private set; }

        internal bool ChangesName { get; private set; }

        internal string Name { get; private set; }

        /// <summary>
        /// Asks for a new largest number of members.
        /// </summary>
        /// <param name="maxMembers">
        /// From the number of members now to <see cref="LobbySettings.MaxMembers"/>.
        /// <see cref="PlayerLobbies.UpdateLobby"/> checks it.
        /// </param>
        [HotPath]
        public void SetMaxMembers(int maxMembers)
        {
            ChangesMaxMembers = true;
            MaxMembers = maxMembers;
        }

        /// <summary>
        /// Asks for a new access.
        /// </summary>
        /// <param name="access">
        /// Who can find and join the lobby. A lobby without <see cref="LobbyOwnerMigration.Automatic"/>
        /// must stay <see cref="LobbyAccess.Private"/>: see <see cref="LobbyOwnerMigration"/>.
        /// </param>
        [HotPath]
        public void SetAccess(LobbyAccess access)
        {
            ChangesAccess = true;
            Access = access;
        }

        /// <summary>
        /// Asks to lock or unlock the lobby. No new member can join a locked lobby.
        /// Godot NetRumble locks its lobby when a match starts.
        /// </summary>
        /// <param name="locked">True to lock the lobby, false to unlock it.</param>
        [HotPath]
        public void SetLocked(bool locked)
        {
            ChangesLock = true;
            Locked = locked;
        }

        /// <summary>
        /// Asks for a new join code, in the search key <see cref="LobbySettings.JoinCodeKey"/>.
        /// </summary>
        /// <param name="code">The new code, or the default value to delete the code.</param>
        [HotPath]
        public void SetJoinCode(in JoinCode code)
        {
            ChangesJoinCode = true;
            JoinCode = code;
        }

        /// <summary>
        /// Asks for a new name, in the search key <see cref="LobbySettings.NameKey"/>.
        /// </summary>
        /// <param name="name">The new name, or null to delete the name.
        /// The game's <see cref="ILobbyNameCheck"/> must allow it.</param>
        [HotPath]
        public void SetName(string name)
        {
            ChangesName = true;
            Name = name;
        }

        /// <summary>
        /// Clears every change, so that the options change nothing.
        /// </summary>
        [HotPath]
        public void Reset()
        {
            SearchProperties.Clear();
            LobbyProperties.Clear();
            ChangesMaxMembers = false;
            MaxMembers = 0;
            ChangesAccess = false;
            Access = LobbyAccess.Public;
            ChangesLock = false;
            Locked = false;
            ChangesJoinCode = false;
            JoinCode = default;
            ChangesName = false;
            Name = null;
        }

        [HotPath]
        internal bool IsEmpty() =>
            SearchProperties.Count == 0
                && LobbyProperties.Count == 0
                && !ChangesMaxMembers
                && !ChangesAccess
                && !ChangesLock
                && !ChangesJoinCode
                && !ChangesName;
    }
}
