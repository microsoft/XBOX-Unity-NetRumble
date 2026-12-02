namespace NetRumble.Adapters.PlayFab.Matchmaking
{
    // What the PlayFab adapter reads of a match from the SDK, inside the completion event of its ticket: the SDK
    // destroys the ticket right after that event. The strings belong to the SDK, which made them for this read. The
    // members' entity IDs go into the ticket's own array. Being a struct, it carries the values without an allocation.
    internal readonly struct SdkMatch
    {
        internal SdkMatch(string matchId, string arrangementString, int memberCount, int keptMemberCount)
        {
            MatchId = matchId;
            ArrangementString = arrangementString;
            MemberCount = memberCount;
            KeptMemberCount = keptMemberCount;
        }

        internal string MatchId { get; }

        // The text that joins the lobby of the match. PlayFab makes that lobby when its first member joins.
        internal string ArrangementString { get; }

        // The number of members that PlayFab gave.
        internal int MemberCount { get; }

        // The number of members whose entity IDs the PlayFab adapter kept: valid IDs, up to the size of the ticket's
        // array.
        internal int KeptMemberCount { get; }
    }
}
