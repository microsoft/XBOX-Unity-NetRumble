// The right of one online session to use the multiplayer services, from its entry to its end.
// Ported from Godot NetRumble net_manager.gd.
#nullable enable

using System;

namespace NetRumble.Core.Net
{
    /// <summary>
    /// The right of one online session or entry to use the multiplayer services, from its entry to
    /// its end.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A session gets its seat from <see cref="MultiplayerCleanup.TryOpenSeat"/>, which gives one
    /// only while no other session holds a seat and no earlier cleanup stands in the way. While the
    /// seat is open, the shared cleanup never restarts the multiplayer services, because a restart
    /// would end that session's lobbies, networks and tickets.
    /// </para>
    /// <para>
    /// The session closes its seat at every end, with what it still holds
    /// (<see cref="Close"/>). The seat belongs to the player who opened it: what it hands over holds
    /// back that player's offline play until it is cleaned up, but not after the player signs out or
    /// the game is suspended (<see cref="MultiplayerCleanup.DetachPlayer"/>).
    /// </para>
    /// </remarks>
    public sealed class OnlineSeat
    {
        private readonly MultiplayerCleanup _cleanup;

        // What the shared cleanup keeps of this session. Each close passes it back, so every hand-over of
        // the session stays together.
        private readonly MultiplayerCleanup.Session _session;

        internal OnlineSeat(MultiplayerCleanup cleanup, MultiplayerCleanup.Session session)
        {
            _cleanup = cleanup;
            _session = session;
            IsOpen = true;
        }

        /// <summary>True until the session closes the seat.</summary>
        public bool IsOpen { get; private set; }

        /// <summary>
        /// Ends the session's use of the multiplayer services, and gives everything in
        /// <paramref name="handOver"/> to the shared cleanup. Starts no work of a service in the call,
        /// so a sign-out or a suspend can call it from its own callback.
        /// </summary>
        /// <remarks>
        /// A second close takes over only what the shared cleanup does not owe yet and what has not
        /// settled. Work that the cleanup owes keeps the budget of its first hand-over, so a repeat
        /// never puts off a restart. Every close of the seat counts as the same session: a ticket that
        /// a later close hands over waits for the lobbies of the earlier closes too.
        /// </remarks>
        /// <exception cref="ArgumentNullException"><paramref name="handOver"/> is null.</exception>
        public void Close(SessionHandOver handOver)
        {
            if (handOver is null)
            {
                throw new ArgumentNullException(nameof(handOver));
            }

            if (IsOpen)
            {
                IsOpen = false;
                _cleanup.SeatClosed();
            }

            _cleanup.TakeOver(handOver, _session);
        }
    }
}
