// The contract of a subsystem that owns a multiplayer service, for KitRuntime.RestartMultiplayerServices.
// The lobbies own the PlayFab Multiplayer library, and the Party owner owns PlayFab Party.

namespace NetRumble.Adapters.PlayFab.Runtime
{
    // The runtime calls these members on the main thread while it runs, never inside the pump of a subsystem,
    // in this order: CheckRestart on each service, then BeginRestart on each one,
    // both in the game's call outside the runtime's pump; then, once a frame after the subsystems' pump,
    // TryGetRestartResult until each service has stopped; StopNow on each one when the time limit of the
    // restart passes; and EndRestart on each one at the end, also when the runtime's shutdown begins.
    // From BeginRestart to EndRestart, the service stays stopped: a call that would start it again returns
    // InvalidState with a retry hint. After EndRestart, the next call that needs the service starts it again.
    internal interface IMultiplayerService
    {
        // Success when the service may stop now. InvalidState with a retry hint inside the service's own events,
        // where it must not stop, and ShutDown after its shutdown has begun. It changes nothing.
        KitResult CheckRestart();

        // Stops the service, or starts to stop it, and keeps it stopped until EndRestart. It raises no event:
        // the service gives the ends of its sessions in its pump.
        void BeginRestart();

        // Stops the service at once, because the time limit of the restart has passed.
        // The shutdown stops a late service in the same way.
        void StopNow();

        // True when the stop has returned. result: Success when the service no longer runs, or the failure of its stop.
        bool TryGetRestartResult(out KitResult result);

        // Ends the restart: the service no longer keeps itself stopped.
        void EndRestart();
    }
}
