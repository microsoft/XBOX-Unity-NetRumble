using PF = global::PlayFab;

namespace NetRumble.Adapters.PlayFab.Leaderboards
{
    // The signed-in player of one leaderboard call: the entity that the sign-in gives now,
    // the key of that entity, and the Xbox ID claim that a submit writes into the player's row:
    // the decimal text of the Xbox user ID, or null without an Xbox user ID. The SDK makes the strings of the key,
    // and the PlayFab adapter makes the text of the claim. PlayerLeaderboards makes both once in each sign-in session.
    internal readonly struct LeaderboardPlayer
    {
        internal LeaderboardPlayer(PF.PFEntity entity, PF.PFEntityKey key, string xboxIdClaim)
        {
            Entity = entity;
            Key = key;
            XboxIdClaim = xboxIdClaim;
        }

        internal PF.PFEntity Entity { get; }

        internal PF.PFEntityKey Key { get; }

        internal string XboxIdClaim { get; }
    }
}
