// The platform's events for the life of the game's process: suspend, resume, and the loss and return of full attention.
#nullable enable

using System;

namespace NetRumble.Platform
{
    /// <summary>
    /// The events that the platform gives for the life of the game's process: it suspends the
    /// game, it lets the game run again, and it takes or gives back its full attention.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A console suspends a game that the player leaves, and it can end the game while it is
    /// suspended. So a handler of <see cref="Suspending"/> does all its work at once: the game
    /// may get no other frame. The game does the work of a resume in its next update, not in
    /// the handler of <see cref="Resumed"/>.
    /// </para>
    /// <para>
    /// "Constrained" means that the game runs, but the player does not look at it: a PC window
    /// that lost the focus, or a console game under the system's guide. Online play goes on
    /// then.
    /// </para>
    /// <para>
    /// Each source raises its events on the main thread. A console gives a suspend, from the events of Unity's console
    /// module (<c>WindowsGamesPLM</c>), which also give the constrain. A PC gives a sleep, from Windows' notice that
    /// the PC goes to Sleep or Hibernate (<see cref="SuspendKind"/>), and the window's focus gives the constrain.
    /// In development builds, a key on PC gives a suspend too, so the console's path can be tested.
    /// </para>
    /// </remarks>
    public interface IProcessLifecycle
    {
        /// <summary>
        /// The platform suspends the game now, with the kind of the suspend.
        /// Do the work of the suspend at once, and start no wait.
        /// </summary>
        event Action<SuspendKind>? Suspending;

        /// <summary>The game runs again after a suspend. The value is how long the game was suspended.</summary>
        event Action<TimeSpan>? Resumed;

        /// <summary>The game became constrained (true), or it has the player's attention again (false).</summary>
        event Action<bool>? ConstrainedChanged;

        /// <summary>True while the game is constrained.</summary>
        bool IsConstrained { get; }
    }
}
