// Whether the signed-in player has lost the controller that they had, for the notice that asks them to reconnect it.
#nullable enable

using System;

namespace NetRumble.Platform
{
    /// <summary>
    /// Whether the signed-in player has lost the controller that they had. A notice over the
    /// screens asks the player to reconnect it while <see cref="IsControllerLost"/> is true.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The answer counts only changes: what the player has at the sign-in is the start, so a
    /// player who never had a controller, such as on a PC with only a keyboard, never loses one.
    /// A player who signs out has lost nothing.
    /// </para>
    /// <para>
    /// A lost controller pauses nothing: an online match cannot stop because one player
    /// unplugged a controller. <see cref="Changed"/> comes on the main thread, from the update of
    /// the source.
    /// </para>
    /// </remarks>
    public interface IControllerPresence
    {
        /// <summary>
        /// True from the moment that the player's last controller goes away until a controller comes back.
        /// </summary>
        bool IsControllerLost { get; }

        /// <summary><see cref="IsControllerLost"/> changed. Read it again.</summary>
        event Action? Changed;
    }
}
