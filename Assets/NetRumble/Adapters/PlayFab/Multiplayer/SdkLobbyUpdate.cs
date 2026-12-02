using System.Collections.Generic;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Multiplayer
{
    // One "updated" state change of a lobby, as the SDK's OnLobbyUpdated event gives it: flags for what changed,
    // and the keys of the properties that changed. The lists belong to the SDK and are valid only during the event.
    // Being a struct, it carries the eight values of the event without an allocation.
    internal readonly struct SdkLobbyUpdate
    {
        internal SdkLobbyUpdate(
            bool ownerUpdated,
            bool maxMembersUpdated,
            bool accessPolicyUpdated,
            bool membershipLockUpdated,
            IList<string> searchPropertyKeys,
            IList<string> lobbyPropertyKeys,
            IList<PFMultiplayer.LobbyMemberUpdateSummary> memberUpdates)
        {
            OwnerUpdated = ownerUpdated;
            MaxMembersUpdated = maxMembersUpdated;
            AccessPolicyUpdated = accessPolicyUpdated;
            MembershipLockUpdated = membershipLockUpdated;
            SearchPropertyKeys = searchPropertyKeys;
            LobbyPropertyKeys = lobbyPropertyKeys;
            MemberUpdates = memberUpdates;
        }

        internal bool OwnerUpdated { get; }

        internal bool MaxMembersUpdated { get; }

        internal bool AccessPolicyUpdated { get; }

        internal bool MembershipLockUpdated { get; }

        internal IList<string> SearchPropertyKeys { get; }

        internal IList<string> LobbyPropertyKeys { get; }

        internal IList<PFMultiplayer.LobbyMemberUpdateSummary> MemberUpdates { get; }
    }
}
