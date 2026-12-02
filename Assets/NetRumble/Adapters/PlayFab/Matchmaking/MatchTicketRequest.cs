using System.Collections.Generic;
using NetRumble.Adapters.PlayFab.Lobby;
using NetRumble.Adapters.PlayFab.Runtime;
using PF = global::PlayFab;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Matchmaking
{
    // Turns the game's options into the request objects of the SDK's matchmaking calls.
    // It makes them once, at start-up, and fills them again for each ticket, so a request allocates
    // nothing in the PlayFab adapter's own code. The SDK reads a request before its call returns,
    // so the next request can fill the same objects. Use it on the main thread only.
    internal sealed class MatchTicketRequest
    {
        // The SDK takes the local players as a list.
        // An array is such a list, and setting its one item allocates nothing.
        private readonly PFMultiplayer.MatchUser[] _localUsers = new PFMultiplayer.MatchUser[1];

        // The SDK takes the other members of a group only as a List, and List.Add can grow its array. So there is one
        // list for each number of other members, filled with empty keys here, and a request sets the items in place.
        private readonly List<PF.PFEntityKey>[] _otherMembersByCount;

        internal MatchTicketRequest()
        {
            _otherMembersByCount = new List<PF.PFEntityKey>[MatchTicketOptions.MaxGroupSize];
            for (int count = 0; count < _otherMembersByCount.Length; count++)
            {
                var members = new List<PF.PFEntityKey>(count);
                for (int index = 0; index < count; index++)
                {
                    members.Add(default);
                }

                _otherMembersByCount[count] = members;
            }

            OtherMembers = _otherMembersByCount[0];
        }

        internal IList<PFMultiplayer.MatchUser> LocalUsers => _localUsers;

        // The other members of the last request: the empty list for a ticket of one player, or for a join.
        internal List<PF.PFEntityKey> OtherMembers { get; private set; }

        // Fills a create: the local player, and the entity key of each other member,
        // from the PlayFab adapter's copy of the group's lobby.
        [HotPath]
        internal KitResult PrepareCreate(MatchTicketOptions options, PF.PFPlayerEntity entity, PlayerLobbies lobbies)
        {
            int count = options.GroupMemberCount;
            List<PF.PFEntityKey> members = _otherMembersByCount[count];
            for (int index = 0; index < count; index++)
            {
                KitResult found =
                    lobbies.TryGetMemberKey(options.GroupLobby, options.GroupMemberAt(index), out PF.PFEntityKey key);
                if (found.Failed)
                {
                    Clear(members);
                    return found;
                }

                members[index] = key;
            }

            OtherMembers = members;
            return MatchmakingCalls.SetLocalUser(_localUsers, entity, options.Attributes ?? string.Empty);
        }

        // Fills a join: only the local player. The native join takes no other members.
        [HotPath]
        internal KitResult PrepareJoin(MatchTicketOptions options, PF.PFPlayerEntity entity)
        {
            OtherMembers = _otherMembersByCount[0];
            return MatchmakingCalls.SetLocalUser(_localUsers, entity, options.Attributes ?? string.Empty);
        }

        // Lets go of the game's strings and the SDK's objects after a call, so that the request keeps nothing alive.
        [HotPath]
        internal void Clear()
        {
            _localUsers[0] = default;
            Clear(OtherMembers);
            OtherMembers = _otherMembersByCount[0];
        }

        [HotPath]
        private static void Clear(List<PF.PFEntityKey> members)
        {
            for (int index = 0; index < members.Count; index++)
            {
                members[index] = default;
            }
        }
    }
}
