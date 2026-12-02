// An event of the console's game life cycle, as Unity raises it.
#nullable enable

namespace NetRumble.Startup
{
    /// <summary>An event of the console's game life cycle, as Unity raises it.</summary>
    /// <remarks>Zero is not an event, so an unset value never reads as one.</remarks>
    internal enum ConsoleEvent
    {
        /// <summary>The console suspends the game.</summary>
        Suspend = 1,

        /// <summary>The game runs again after a suspend.</summary>
        Resume,

        /// <summary>
        /// The game runs with fewer resources: the system's guide or another app has the player's attention.
        /// </summary>
        Constrain,

        /// <summary>The game has its full resources and the player's attention again.</summary>
        Unconstrain,
    }
}
