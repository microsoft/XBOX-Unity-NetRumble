// The kinds of change that the system makes to the account of the signed-in player.
// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Platform/Identity/IIdentityService.cs at ff49202 (MIT).
#nullable enable

namespace NetRumble.Platform.Identity
{
    /// <summary>What the system changed about the account of the signed-in player.</summary>
    /// <remarks>
    /// <para>
    /// <see cref="IIdentityService.UserChanged"/> tells who the player is now. This tells why, when the system made the
    /// change, because each kind needs another reaction: a handler cannot tell "the account is going away" from "the
    /// privileges changed" when it gets only the new player.
    /// </para>
    /// <para>
    /// The kinds come from the change events of the XBOX user. One of them is not here: a new gamer picture,
    /// because the gamer pictures keep their own lifetime, as in MonoGame. A new gamertag is here only when the
    /// name that the game shows changed. A service reports only the changes of the account of its signed-in player.
    /// </para>
    /// </remarks>
    public enum AccountChange
    {
        /// <summary>
        /// The account starts to sign out of the system. It is still signed in, so the game commits its saves now. The
        /// system can end the game once the account has signed out.
        /// </summary>
        SigningOut = 0,

        /// <summary>
        /// The account has signed out of the system. The service has signed the player out of the game,
        /// and nothing that the game kept for that account is valid any more.
        /// </summary>
        SignedOut,

        /// <summary>
        /// The account signed in again. It is the same player, but the answers that the game read before came with
        /// credentials that the system has replaced.
        /// </summary>
        SignedInAgain,

        /// <summary>
        /// The privileges of the account changed, for example when a parent changed a setting.
        /// The service has checked the communications privilege again. Check a privilege again at its point of use.
        /// </summary>
        PrivilegesChanged,

        /// <summary>
        /// The account's gamertag changed while the player was signed in. The service has read it again, and the
        /// <see cref="PlatformUser.DisplayName"/> of the signed-in player gives it now, so a screen that reads the name
        /// again shows the new one. A lobby or a match that runs keeps the name that it started with.
        /// </summary>
        GamertagChanged,
    }
}
