namespace NetRumble.Adapters.PlayFab.SignIn
{
    /// <summary>
    /// How the player signs in to PlayFab.
    /// </summary>
    public enum SignInMethod
    {
        /// <summary>
        /// No sign-in runs, and no player is signed in.
        /// </summary>
        None = 0,

        /// <summary>
        /// Sign-in with the Xbox user that the game's identity gives.
        /// </summary>
        XboxUser = 1,
    }
}
