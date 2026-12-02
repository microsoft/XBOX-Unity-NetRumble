// Where the play flow is: the lobby, a match that loads or runs, its results, or the end of the flow.
#nullable enable

namespace NetRumble.Screens.Flow
{
    /// <summary>Where the play flow is.</summary>
    /// <remarks>
    /// The flow moves through the states in order: from the lobby to a match, from the match to its
    /// results, and back to the lobby. The player can leave from any state. The two states of a match
    /// follow the state of the match's director. Zero is not a state, so an unset value never reads as
    /// one.
    /// </remarks>
    public enum PlayFlowState : byte
    {
        /// <summary>The players choose their ships and get ready.</summary>
        Lobby = 1,

        /// <summary>The match is made, and its players load it. No ship flies yet.</summary>
        Loading = 2,

        /// <summary>The match counts down, then runs.</summary>
        Playing = 3,

        /// <summary>The match has ended, and the players read its results.</summary>
        Results = 4,

        /// <summary>The player left. The flow is over, and the main menu shows again.</summary>
        Left = 5,
    }
}
