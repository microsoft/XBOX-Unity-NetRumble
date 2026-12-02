using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    // What LobbyCalls read from an SDK lobby object. The strings are new objects that the SDK made. The PlayFab adapter
    // keeps them or turns them into values of fixed size. Being a struct, it carries the values without an allocation.
    internal readonly struct SdkLobbyFacts
    {
        internal SdkLobbyFacts(
            string lobbyId,
            string connectionString,
            string ownerId,
            uint maxMembers,
            PFMultiplayer.LobbyAccessPolicy access,
            PFMultiplayer.LobbyMembershipLock membershipLock,
            PFMultiplayer.LobbyOwnerMigrationPolicy ownerMigration)
        {
            LobbyId = lobbyId;
            ConnectionString = connectionString;
            OwnerId = ownerId;
            MaxMembers = maxMembers;
            Access = access;
            MembershipLock = membershipLock;
            OwnerMigration = ownerMigration;
        }

        internal string LobbyId { get; }

        internal string ConnectionString { get; }

        // Null when the lobby has no owner now.
        internal string OwnerId { get; }

        internal uint MaxMembers { get; }

        internal PFMultiplayer.LobbyAccessPolicy Access { get; }

        internal PFMultiplayer.LobbyMembershipLock MembershipLock { get; }

        // It cannot change for the life of the lobby (APIs/PlayFabMultiplayer/Lobby.cs, line 133).
        internal PFMultiplayer.LobbyOwnerMigrationPolicy OwnerMigration { get; }
    }
}
