// The name of a player as the account has it now: for an XBOX player, the gamertag, which can change during play.
#nullable enable

namespace NetRumble.Platform.Identity
{
    /// <summary>The name of a player as the player's account has it now.</summary>
    /// <remarks>
    /// <para>
    /// An XBOX player's name is the gamertag, and the player can change it in the system while the game runs.
    /// The adapter of such an account reads the new name when the system reports the change, and gives it here, so each
    /// later read of the player's name gives the new one. Every other player keeps the name that it signed in with.
    /// </para>
    /// <para>Read it on the main thread. The adapter changes it only there, from its update.</para>
    /// </remarks>
    public interface IAccountName
    {
        /// <summary>The name now. It is never empty.</summary>
        string Current { get; }
    }
}
