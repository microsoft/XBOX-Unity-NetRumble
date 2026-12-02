// NetRumble's seam for another player's profile card: the system's window with the profile and its own actions.
// Ported from Godot NetRumble moderation_service.gd.
#nullable enable

using System;

namespace NetRumble.Platform.Social
{
    /// <summary>
    /// NetRumble's seam for the platform's profile card of another player: the system's window with the
    /// player's profile, where the platform offers its own actions, such as a report with evidence or a block.
    /// </summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. A thin adapter implements it over the profile card of Unity's GDK package.
    /// Each list of players that offers View Profile opens the card through <see cref="Show"/>, the one entry point.
    /// </para>
    /// <para>
    /// <b>Confirmed IDs only.</b> Show only the card of an Xbox user ID that the services confirmed for the player,
    /// never the ID that a player claims about itself, so that the card never shows the wrong player.
    /// </para>
    /// <para>
    /// <b>No wait.</b> <see cref="Show"/> opens no window in the call: the adapter opens it
    /// in its own next update. The card is the platform's window, and the player closes it,
    /// so the caller waits for nothing and gets no answer.
    /// A card that cannot open shows nothing on the caller's screen.
    /// On a PC copy without package identity (<see cref="PackageIdentityState.Missing"/>),
    /// the start-up shows a notice after a card whose call failed. The player's close of a card is not a failure,
    /// and the platform tells the game nothing about an error that it shows inside the card.
    /// </para>
    /// <para>
    /// <b>Privacy.</b> An Xbox user ID names a player: never write it to a log.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    public interface IProfileCards
    {
        /// <summary>
        /// True while the platform can show a profile card: its services run,
        /// and an XBOX user is signed in. A list offers View Profile only then.
        /// </summary>
        bool IsAvailable { get; }

        /// <summary>
        /// Opens the platform's profile card of another player for the signed-in player, by the Xbox user ID that the
        /// services confirmed, as a decimal number.
        /// </summary>
        /// <exception cref="ArgumentException">
        /// <paramref name="confirmedXboxUserId"/> is not an Xbox user ID: digits only, not 0, and at most the largest
        /// unsigned 64-bit number.
        /// </exception>
        void Show(string confirmedXboxUserId);
    }
}
