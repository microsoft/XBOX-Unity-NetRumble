namespace NetRumble.Adapters.PlayFab.Matchmaking
{
    /// <summary>
    /// The state of a matchmaking ticket of <see cref="PlayerMatchmaking"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A search ends in one of four final states: <see cref="Matched"/>, <see cref="Ended"/>,
    /// <see cref="MatchedAfterStop"/> or <see cref="Suspended"/>. The final result of the ticket's
    /// operation says why. Only <see cref="Matched"/> gives a match that the player can join.
    /// </para>
    /// <para>
    /// A stop is binding. When the game cancels the ticket's operation, or its deadline passes,
    /// the search stops at once: the operation ends with <see cref="Runtime.KitErrorCode.Canceled"/> or
    /// <see cref="Runtime.KitErrorCode.TimedOut"/>, and the ticket can never become <see cref="Matched"/>.
    /// The PlayFab adapter then cancels the ticket in PlayFab and waits for PlayFab's answer, in
    /// <see cref="CleaningUp"/>.
    /// </para>
    /// <para>
    /// A suspend of the game ends each ticket once, at once: a ticket that searches
    /// and a ticket that is <see cref="Matched"/> become <see cref="Suspended"/>,
    /// and a ticket whose search had stopped becomes <see cref="Ended"/>.
    /// </para>
    /// </remarks>
    public enum MatchTicketState
    {
        /// <summary>
        /// The handle matches no ticket: it is the default handle, or a newer ticket replaced its ticket.
        /// </summary>
        None = 0,

        /// <summary>
        /// PlayFab creates the ticket, or adds the local player to the ticket of the group's leader.
        /// </summary>
        Submitting = 1,

        /// <summary>
        /// The ticket waits until each other member of the group has joined it.
        /// </summary>
        WaitingForPlayers = 2,

        /// <summary>
        /// The ticket waits for a match.
        /// </summary>
        WaitingForMatch = 3,

        /// <summary>
        /// PlayFab found a match. The ticket's operation succeeded, and the player can join
        /// the lobby of the match with <see cref="PlayerMatchmaking.JoinMatchLobby"/>.
        /// This state is final for the search. Only a suspend of the game changes it,
        /// to <see cref="Suspended"/>, because the match belongs to the session that the suspend dropped.
        /// </summary>
        Matched = 4,

        /// <summary>
        /// The search stopped before a match: the game canceled the ticket's operation, its deadline passed,
        /// or the shutdown began. The PlayFab adapter asked PlayFab to cancel the ticket, and it waits for PlayFab's
        /// answer for at most <see cref="MatchmakingSettings.CleanupTimeLimit"/>. Until then, a new ticket waits.
        /// </summary>
        CleaningUp = 5,

        /// <summary>
        /// PlayFab did not answer the stop within <see cref="MatchmakingSettings.CleanupTimeLimit"/>.
        /// Leave your lobbies, then restart only the multiplayer services with
        /// <see cref="PlayerMatchmaking.RestartMultiplayerLibrary"/>. A late answer of PlayFab
        /// still moves the ticket to <see cref="Ended"/> or <see cref="MatchedAfterStop"/>.
        /// </summary>
        CleanupOverdue = 6,

        /// <summary>
        /// The ticket ended without a match that the player can join, and PlayFab holds nothing more for it.
        /// PlayFab ended it, or PlayFab confirmed a stop, or the PlayFab adapter stopped the PlayFab Multiplayer
        /// library. A suspend also ends a ticket whose search had stopped with this state. This state is final.
        /// </summary>
        Ended = 7,

        /// <summary>
        /// PlayFab matched the ticket after its search had stopped: the stop and the match crossed.
        /// The PlayFab adapter does not keep that match, and the player cannot join it. PlayFab holds nothing more for
        /// the ticket. Tell the player that a match was found just as the search stopped. This state is final.
        /// </summary>
        MatchedAfterStop = 8,

        /// <summary>
        /// The game was suspended (<see cref="Runtime.KitRuntime.Suspend"/>) while the ticket searched,
        /// or while its match waited for the join. The search ended with <see cref="Runtime.KitErrorCode.Canceled"/>,
        /// or kept its success, and the PlayFab adapter dropped the match. The stop of the PlayFab Multiplayer
        /// library at the suspend reclaimed the ticket, so PlayFab holds nothing more for it,
        /// and the player joins nothing. Search again after the resume. This state is final.
        /// </summary>
        Suspended = 9,
    }
}
