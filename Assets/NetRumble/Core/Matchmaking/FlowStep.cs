// The steps of a Quick Match inside its phase. They stay on this device.
// Ported from Godot NetRumble matchmaking_flow.gd and net_manager.gd.
#nullable enable

namespace NetRumble.Core.Matchmaking
{
    /// <summary>
    /// The step of a Quick Match inside its phase. The steps stay on this device: they never go on the wire.
    /// </summary>
    /// <remarks>
    /// Zero is not a step, so an unset value never reads as one. The diagnostics of development builds name them.
    /// </remarks>
    public enum FlowStep : byte
    {
        /// <summary>The owner asks the lobby service for the group lobby.</summary>
        CreatingLobby = 1,

        /// <summary>The owner makes the Party network of the group lobby.</summary>
        PreparingNetwork,

        /// <summary>The owner publishes the network in the group lobby, and the lobby's phase with it.</summary>
        Publishing,

        /// <summary>The owner's group gathers. This step waits for people, so it has no deadline.</summary>
        Open,

        /// <summary>A guest waits for the owner's state.</summary>
        Syncing,

        /// <summary>A guest knows the owner's state. This step waits for people, so it has no deadline.</summary>
        Synced,

        /// <summary>
        /// The owner's full group is ready, and it waits until an earlier ticket of the group is settled,
        /// because that ticket could still match the group. The group still gathers, but the wait depends
        /// on the service, so it has the budget of a clean-up, taken once in each gathering. Each tick and
        /// each change of a ticket look again.
        /// </summary>
        AwaitingTicketCleanup,

        /// <summary>
        /// The owner posts the freeze, or the private start, in the group lobby:
        /// the attempt, its phase and the frozen group.
        /// </summary>
        PostingEnvelope,

        /// <summary>
        /// The owner locks the group lobby, so that nobody new joins the group during the search or the private start.
        /// </summary>
        Locking,

        /// <summary>
        /// The owner waits until each other player of the frozen group acknowledged the freeze, or the private start.
        /// </summary>
        AwaitingAcks,

        /// <summary>A guest acknowledged the owner's freeze, and it waits for the owner's ticket.</summary>
        Frozen,

        /// <summary>The service makes the owner's ticket. Its ID is not known yet.</summary>
        CreatingTicket,

        /// <summary>
        /// The owner publishes the ticket's ID in the group lobby, so that the other players can join the ticket.
        /// </summary>
        PublishingTicket,

        /// <summary>
        /// A guest joins the owner's ticket, or it waits for what the join needs: the ticket's ID in the
        /// group lobby, and the time that is left of the search.
        /// </summary>
        JoiningTicket,

        /// <summary>The service took this player's ticket, and the ticket searches for a match.</summary>
        Searching,

        /// <summary>
        /// The search found a match, and this player has sent no join yet. The join starts at the next
        /// fixed step, never inside the ticket's event, so a cancel, a leave or a retire that comes first
        /// joins nothing.
        /// </summary>
        Matched,

        /// <summary>
        /// The owner asked the service to cancel the ticket, and it waits for the answer. The group stays closed.
        /// </summary>
        CancelRequested,

        /// <summary>
        /// The service has not answered the cancel within its grace. The group stays closed, and the player can leave.
        /// </summary>
        CancelUnanswered,

        /// <summary>
        /// The ticket's search ended by itself, but the service still cleans the ticket up. A ticket in
        /// clean-up could still match, so the group stays closed, and the player can leave.
        /// </summary>
        HeldForCleanup,

        /// <summary>A guest's own part of the search is over, and it waits for the owner's stop.</summary>
        AwaitingOwnerStop,

        /// <summary>A guest follows the owner's cancel, and it waits for the owner's restore.</summary>
        FollowingCancel,

        /// <summary>
        /// The owner's restore waits until no earlier request of the flow can still change the group
        /// lobby: a post or a lock that the stop gave back, or one that timed out, can still land after
        /// the restore's own writes. The group stays closed. The wait shares the restore's budget.
        /// </summary>
        AwaitingRequestsSettled,

        /// <summary>The owner posts the gathering in the group lobby again, with the reason of the stop.</summary>
        PostingGathering,

        /// <summary>The owner unlocks the group lobby.</summary>
        Unlocking,

        /// <summary>
        /// The restore was not confirmed, and none of the flow's requests can still change anything. The
        /// group stays closed: its network takes nobody new, and the activity offers no join. That proves
        /// nothing about the lobby's own lock. The owner can retry or leave. Nothing is in flight, so this
        /// is a wait for a person, with no deadline, as in Godot. A loss, a sign-out, a suspend and a late
        /// match of a released ticket still end the Quick Match.
        /// </summary>
        RestoreFailed,

        /// <summary>A guest follows the owner's restore, and it waits for the group to gather again.</summary>
        FollowingRestore,

        /// <summary>
        /// The owner asked for the switch of the group lobby to a private match, and it waits for the
        /// answer. From here the owner cannot cancel. A stop waits for the answer, which acts on it.
        /// </summary>
        Switching,

        /// <summary>The owner waits until each other player of the group read the switch and acknowledged it.</summary>
        AwaitingCommitAcks,

        /// <summary>
        /// A guest follows the owner's private start, on its own budget: it acknowledged the start,
        /// and it reads and acknowledges the switch once the owner published it.
        /// </summary>
        Following,

        /// <summary>
        /// The join of the match's lobby is out. A cancel, a leave or a retire gives it back, and the
        /// service leaves the lobby that a late answer makes.
        /// </summary>
        JoiningArranged,

        /// <summary>
        /// This player is ready for the loss of the old group's network. It posts its marks and its mark
        /// that it is ready for the swap in the match's lobby.
        /// </summary>
        PostingHandoffMark,

        /// <summary>
        /// This player waits for its own group and the owner in the match's lobby, on the budget of the
        /// move. Each change of that lobby reads it again.
        /// </summary>
        AwaitingPremade,

        /// <summary>This player leaves the old group's network.</summary>
        LeavingOldNetwork,

        /// <summary>The owner of the match's lobby makes the match's network.</summary>
        PreparingMatchNetwork,

        /// <summary>A player who does not own the match's lobby joins the match's network.</summary>
        JoiningMatchNetwork,

        /// <summary>The owner of the match's lobby publishes the match's network, with the round's control.</summary>
        PublishingMatchNetwork,

        /// <summary>A guest of the match's network waits until its host admits it.</summary>
        AwaitingAdmission,

        /// <summary>
        /// This player marks in the match's lobby that it is done with its old group: it left the old group's
        /// network at the swap, and it keeps the old group lobby, unread, until the Quick Match ends.
        /// </summary>
        ReportingRetirement,

        /// <summary>
        /// A player who does not host the play session waits until it can follow the host's choice of
        /// the first match's players: after the move into a matched lobby, on the move's budget, or
        /// after a private start's commit, on the commit's budget. Once the host's start reached it,
        /// its wait ends at the earlier of that bound and the commit's budget from that moment.
        /// </summary>
        AwaitingFirstStart,

        /// <summary>
        /// The host of a matched lobby marked that it is done with its old group. It admits the players
        /// who arrive, and it chooses the first match's players as soon as the start rule allows, on
        /// what is left of the move's budget.
        /// </summary>
        AwaitingPlayers,

        /// <summary>
        /// The host of a matched lobby chose the players, and it locks the lobby, on the commit's budget.
        /// </summary>
        LockingMatch,

        /// <summary>The host of a matched lobby publishes its choice in the lobby, on the commit's budget.</summary>
        PublishingChoice,

        /// <summary>
        /// The first match is committed and starts. Each player waits until it runs, on the commit's budget.
        /// </summary>
        AwaitingRunning,

        /// <summary>A match of the play session runs. This step waits for people, so it has no deadline.</summary>
        Playing,

        /// <summary>
        /// A player who does not host the play session is back in the lobby,
        /// and it waits for the host's return, on the host's budget for it.
        /// </summary>
        AwaitingHostReturn,

        /// <summary>
        /// The host is back in the lobby, and it publishes the next round's phase, on the restore's budget.
        /// </summary>
        Reopening,

        /// <summary>The host unlocks the lobby for the next round, on the same budget.</summary>
        UnlockingRound,

        /// <summary>
        /// The round gathers its players: the host's round takes invited players, and the round starts
        /// once its start rule holds. This step waits for people, so it has no deadline.
        /// </summary>
        RoundOpen,

        /// <summary>
        /// The round's players are ready: the host closed its own admission,
        /// and it publishes the phase of play, on the restore's budget.
        /// </summary>
        Closing,

        /// <summary>The host locks the lobby for the round's match, on the same budget.</summary>
        LockingRound,

        /// <summary>The Quick Match ended, and it gave everything that it held to the shared cleanup.</summary>
        Ended,
    }
}
