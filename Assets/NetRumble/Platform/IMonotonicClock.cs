// A clock that only moves forward. Every deadline of the online flows reads it.
// Ported from Godot NetRumble online_flow_clock.gd.
#nullable enable

namespace NetRumble.Platform
{
    /// <summary>
    /// A clock that only moves forward. The online flows and the services under them read their
    /// deadlines from one such clock, so a deadline means the same moment on both sides of a seam.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The start-up makes one clock and gives the same object to the online flows and to the
    /// adapters. A change of the wall clock, by the player or by a time server, does not move it.
    /// </para>
    /// <para>
    /// The clock of each device starts at its own moment. So never send a reading or a
    /// <see cref="Deadline"/> to another device. Send the time that is left instead
    /// (<see cref="Deadline.Remaining"/>).
    /// </para>
    /// </remarks>
    public interface IMonotonicClock
    {
        /// <summary>
        /// Milliseconds since a moment that the clock chose, never negative. A reading is never
        /// smaller than an earlier reading.
        /// </summary>
        long NowMilliseconds { get; }
    }
}
