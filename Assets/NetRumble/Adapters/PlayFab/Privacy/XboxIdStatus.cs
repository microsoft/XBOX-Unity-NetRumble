namespace NetRumble.Adapters.PlayFab.Privacy
{
    /// <summary>
    /// How far the PlayFab adapter is with a remote player's Xbox ID claim.
    /// </summary>
    /// <remarks>
    /// Another player's Xbox user ID is a claim, not proof. The PlayFab adapter asks PlayFab which title player account
    /// owns the claimed XUID, and the claim holds only when that account is the PlayFab entity that Party authenticated
    /// for the player. A player who sends no claim keeps the status <see cref="None"/>.
    /// </remarks>
    public enum XboxIdStatus
    {
        /// <summary>
        /// The player sent no claim.
        /// </summary>
        None = 0,

        /// <summary>
        /// The claim waits for a check.
        /// </summary>
        Claimed = 1,

        /// <summary>
        /// The PlayFab adapter checks the claim.
        /// </summary>
        Checking = 2,

        /// <summary>
        /// PlayFab confirmed that the entity that Party authenticated owns the XUID.
        /// </summary>
        Verified = 3,

        /// <summary>
        /// Another account owns the XUID, or no account of the title owns it.
        /// </summary>
        Rejected = 4,

        /// <summary>
        /// The check got no answer. The PlayFab adapter checks again when the roster changes.
        /// </summary>
        CheckFailed = 5,
    }
}
