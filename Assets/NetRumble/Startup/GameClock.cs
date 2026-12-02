// The one clock of the online flows and services: the milliseconds of the process's stopwatch, which only go forward.
#nullable enable

using System.Diagnostics;
using NetRumble.Platform;

namespace NetRumble.Startup
{
    /// <summary>
    /// The game's one clock of the online flows and of the adapters under them.
    /// It reads the stopwatch of the process, which only goes forward, so a change of the wall clock moves no deadline.
    /// </summary>
    /// <remarks>
    /// The start-up makes one, and gives the same object to every online flow and adapter,
    /// so a deadline means the same moment on both sides of a seam. It does not follow the time scale of the game,
    /// so a paused offline match pauses no online deadline. A reading never goes to another device.
    /// </remarks>
    internal sealed class GameClock : IMonotonicClock
    {
        private readonly Stopwatch _stopwatch = Stopwatch.StartNew();

        /// <inheritdoc />
        public long NowMilliseconds => _stopwatch.ElapsedMilliseconds;
    }
}
