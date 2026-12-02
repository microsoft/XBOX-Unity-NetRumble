// The two kinds of a suspend: the platform's suspend of the process, as on a console, and the sleep of a PC.
#nullable enable

namespace NetRumble.Platform
{
    /// <summary>
    /// The kind of a suspend that the platform gives (<see cref="IProcessLifecycle.Suspending"/>).
    /// The steps of a suspend run in the same order for both kinds. At a sleep, two parts act in their own way:
    /// an offline match pauses and goes on after the wake, and the player's saves stay bound.
    /// </summary>
    /// <remarks>Zero is not a kind, so an unset value never reads as one.</remarks>
    public enum SuspendKind
    {
        /// <summary>
        /// The platform suspends the game's process, and it can end the process while it is suspended: a console,
        /// or the development key that acts as one on PC. Every match ends, and the game lets go of the saves.
        /// </summary>
        Suspend = 1,

        /// <summary>
        /// The device sleeps or hibernates: a PC. The process stays, with its memory,
        /// and runs again after the wake, but the network goes away and comes back.
        /// Online play ends. An offline match pauses, and the saves stay bound.
        /// </summary>
        Sleep,
    }
}
