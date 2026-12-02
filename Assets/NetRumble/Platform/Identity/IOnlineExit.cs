// The online exit: it ends the online session of a player who signs out, before the online sign-out.
#nullable enable

using System;

namespace NetRumble.Platform.Identity
{
    /// <summary>
    /// The online exit of a player who signs out: it ends the player's online session, and only
    /// after it does the account sign the player out of the online service.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A lobby leave and the exit of a Party network still need the player's sign-in, so the
    /// account waits for the exit before the sign-out. The exit retires the online flows, which
    /// hand their work to the shared cleanup, and then it leaves what the player still holds.
    /// </para>
    /// <para>
    /// The account calls <see cref="Begin"/> once for each sign-out, on the main thread, and then
    /// reads <see cref="HasEnded"/> once a frame, until it is true or <see cref="TimeLimit"/> has
    /// passed. At the time limit, the account signs the player out anyway. An exit with nothing to
    /// end has ended at once.
    /// </para>
    /// </remarks>
    public interface IOnlineExit
    {
        /// <summary>How long the exit may take at most, from its first frame.</summary>
        TimeSpan TimeLimit { get; }

        /// <summary>True once nothing of the player's online session needs the sign-in any more.</summary>
        bool HasEnded { get; }

        /// <summary>
        /// Starts the exit at once. It starts no wait: the account reads <see cref="HasEnded"/> later.
        /// </summary>
        void Begin();
    }
}
