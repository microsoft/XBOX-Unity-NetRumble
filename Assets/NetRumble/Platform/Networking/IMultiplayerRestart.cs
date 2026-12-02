// NetRumble's seam for a restart of the multiplayer services only: Party, lobbies and matchmaking.
// Ported from Godot NetRumble party_service.gd.
#nullable enable

namespace NetRumble.Platform.Networking
{
    /// <summary>Where the restart of the multiplayer services is.</summary>
    /// <remarks>
    /// The values are facts. The caller decides what they mean for the player: how long it waits,
    /// and what it does with a restart that answers after that time.
    /// </remarks>
    public enum RestartState : byte
    {
        /// <summary>No restart has run since the game started.</summary>
        NotStarted = 0,

        /// <summary>A restart runs. It can run on past the caller's deadline.</summary>
        Running = 1,

        /// <summary>
        /// The last restart is confirmed. Both services shut down and reported that they no longer
        /// run, and <see cref="IMultiplayerRestart.RecoveryEpoch"/> went up by one.
        /// </summary>
        Confirmed = 2,

        /// <summary>
        /// The last restart failed: a service did not shut down, or it still reports that it runs.
        /// This proves nothing, so every debt stays.
        /// </summary>
        Failed = 3,
    }

    /// <summary>
    /// Restarts only the multiplayer services: Party, and the PlayFab library of lobbies and
    /// matchmaking. It never touches the PlayFab sign-in, the account or the saves.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. Its adapter calls the PlayFab adapter's restart of only these services,
    /// with the PlayFab adapter's own time limit, which is shorter than a pass of the shared cleanup. A
    /// restart that the PlayFab adapter refuses fails at once.
    /// </para>
    /// <para>
    /// <b>Proof.</b> A restart is confirmed only when both services have shut down and report that
    /// they no longer run. Then every lobby, network, ticket and request from before the restart is
    /// gone: each one is settled, and its debt ends. A ticket whose search still ran stops, with
    /// <c>TicketStopReason.ServicesRestarted</c> when its service can tell that end, and the clean-up
    /// of every ticket is done. A failed answer, a time-out or a missing answer proves nothing.
    /// </para>
    /// <para>
    /// <b>Use.</b> Start a restart only when no online flow runs, because it ends every lobby,
    /// network and ticket. While it runs, the lobby, network and ticket seams start no new work: a
    /// new request ends with Failed. The services start again when a later request needs them.
    /// </para>
    /// <para>
    /// <see cref="Start"/> starts no native work in the call. The adapter starts the restart in its
    /// next update, outside the event loop of the services. The caller keeps its own deadline, and
    /// reads <see cref="State"/> in its own update. Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    public interface IMultiplayerRestart
    {
        /// <summary>Where the restart is now.</summary>
        RestartState State { get; }

        /// <summary>
        /// How many restarts are confirmed since the game started. It goes up by one when the state
        /// becomes <see cref="RestartState.Confirmed"/>.
        /// </summary>
        int RecoveryEpoch { get; }

        /// <summary>Starts a restart. Does nothing while a restart runs.</summary>
        void Start();
    }
}
