using NetRumble.Adapters.PlayFab.Runtime;
using PFMultiplayer = global::PlayFab.Multiplayer;

namespace NetRumble.Adapters.PlayFab.Multiplayer
{
    // The matchmaking feature's side of the PlayFab Multiplayer library. MultiplayerLibrary gives it each
    // matchmaking state change of the SDK, while the matchmaking feature asks the library to process them,
    // and it tells it when the library stops. The library calls it on the main thread.
    // The ticket object belongs to the SDK, and the SDK destroys a ticket right after its completion event.
    // An implementation must not throw: the SDK finishes its batch of state changes only when every handler returns.
    internal interface IMatchmakingStateChangeSink
    {
        // True while PlayFab holds a ticket of the feature: the ticket searches, or PlayFab has not ended it
        // yet after a stop. The lobbies read it, because a sign-out or a new title must also end such a ticket.
        bool HoldsTickets
        {
            [HotPath]
            get;
        }

        [HotPath]
        void OnTicketStatusChanged(PFMultiplayer.MatchmakingTicket ticket);

        [HotPath]
        void OnTicketCompleted(PFMultiplayer.MatchmakingTicket ticket, int result);

        // The library stopped, and the stop reclaimed every ticket at once.
        // runningEnd: the final result of a search that still runs.
        [HotPath]
        void OnLibraryStopped(KitResult runningEnd);
    }
}
