using System.Collections.Generic;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Lobby
{
    // What LobbyCalls read from one SDK search result.
    internal readonly struct SdkSearchResult
    {
        internal SdkSearchResult(
            string lobbyId,
            string connectionString,
            string ownerId,
            uint memberCount,
            uint maxMembers,
            PFMultiplayer.LobbyMembershipLock membershipLock,
            IDictionary<string, string> searchProperties)
        {
            LobbyId = lobbyId;
            ConnectionString = connectionString;
            OwnerId = ownerId;
            MemberCount = memberCount;
            MaxMembers = maxMembers;
            MembershipLock = membershipLock;
            SearchProperties = searchProperties;
        }

        internal string LobbyId { get; }

        internal string ConnectionString { get; }

        internal string OwnerId { get; }

        internal uint MemberCount { get; }

        internal uint MaxMembers { get; }

        internal PFMultiplayer.LobbyMembershipLock MembershipLock { get; }

        internal IDictionary<string, string> SearchProperties { get; }
    }
}
