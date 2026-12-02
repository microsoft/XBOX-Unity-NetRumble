using NetRumble.Adapters.PlayFab.Runtime;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    /// <summary>
    /// What <see cref="PlayerLobbies.CreateLobby"/> gives PlayFab for a new lobby.
    /// </summary>
    /// <remarks>
    /// The game makes it once, at start-up, and fills it again for each lobby. Filling it allocates nothing.
    /// <see cref="PlayerLobbies.CreateLobby"/> copies it, so the game can change it at once.
    /// Use it on the main thread only.
    /// </remarks>
    public sealed class LobbyCreateOptions
    {
        /// <summary>
        /// Makes the options with their default values: <see cref="LobbySettings.DefaultMaxMembers"/> members,
        /// public access, automatic owner migration, no join code, no name and no properties.
        /// </summary>
        /// <remarks>It allocates its property lists here, at start-up.</remarks>
        public LobbyCreateOptions()
        {
            SearchProperties = new LobbyPropertySet();
            LobbyProperties = new LobbyPropertySet();
            MemberProperties = new LobbyPropertySet();
            Reset();
        }

        /// <summary>
        /// Gets or sets the largest number of members:
        /// from <see cref="LobbySettings.MinMembersLimit"/> to <see cref="LobbySettings.MaxMembers"/>.
        /// </summary>
        public int MaxMembers
        {
            [HotPath]
            get;
            [HotPath]
            set;
        }

        /// <summary>
        /// Gets or sets who can find and join the lobby.
        /// </summary>
        public LobbyAccess Access
        {
            [HotPath]
            get;
            [HotPath]
            set;
        }

        /// <summary>
        /// Gets or sets how PlayFab chooses a new owner. Only a <see cref="LobbyAccess.Private"/> lobby may use
        /// another value than <see cref="LobbyOwnerMigration.Automatic"/>: see <see cref="LobbyOwnerMigration"/>.
        /// </summary>
        public LobbyOwnerMigration OwnerMigration
        {
            [HotPath]
            get;
            [HotPath]
            set;
        }

        /// <summary>
        /// Gets or sets the join code, or the default value for no code.
        /// </summary>
        /// <remarks>
        /// The PlayFab adapter publishes the code in the search key <see cref="LobbySettings.JoinCodeKey"/>.
        /// The game chooses the code, for example five characters that players can read aloud, as Godot NetRumble does.
        /// </remarks>
        public JoinCode JoinCode
        {
            [HotPath]
            get;
            [HotPath]
            set;
        }

        /// <summary>
        /// Gets or sets the name of the lobby, or null for no name.
        /// </summary>
        /// <remarks>
        /// A name needs <see cref="LobbySettings.NameKey"/>. The PlayFab adapter publishes it in that search key
        /// only after the game's <see cref="ILobbyNameCheck"/> allows it.
        /// </remarks>
        public string Name
        {
            [HotPath]
            get;
            [HotPath]
            set;
        }

        /// <summary>
        /// Gets the search properties. Every player can read them, and a search can filter on them.
        /// </summary>
        /// <remarks>
        /// Use the keys of PlayFab's search index: <c>string_keyN</c> or <c>number_keyN</c>.
        /// Do not use <see cref="LobbySettings.JoinCodeKey"/> or <see cref="LobbySettings.NameKey"/> here:
        /// set <see cref="JoinCode"/> and <see cref="Name"/>.
        /// </remarks>
        public LobbyPropertySet SearchProperties { get; }

        /// <summary>
        /// Gets the lobby properties. Only members can read them.
        /// </summary>
        public LobbyPropertySet LobbyProperties { get; }

        /// <summary>
        /// Gets the first member properties of the local player. Only members can read them.
        /// </summary>
        public LobbyPropertySet MemberProperties { get; }

        /// <summary>
        /// Sets every option back to its default value, and clears the property lists.
        /// </summary>
        [HotPath]
        public void Reset()
        {
            MaxMembers = LobbySettings.DefaultMaxMembers;
            Access = LobbyAccess.Public;
            OwnerMigration = LobbyOwnerMigration.Automatic;
            JoinCode = default;
            Name = null;
            SearchProperties.Clear();
            LobbyProperties.Clear();
            MemberProperties.Clear();
        }
    }
}
