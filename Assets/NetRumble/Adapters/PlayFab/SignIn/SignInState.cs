namespace NetRumble.Adapters.PlayFab.SignIn
{
    /// <summary>
    /// The states of the <see cref="PlayerSignIn"/>.
    /// </summary>
    public enum SignInState
    {
        /// <summary>
        /// No player is signed in to PlayFab.
        /// </summary>
        SignedOut = 0,

        /// <summary>
        /// A sign-in runs. PlayFab has not answered yet.
        /// </summary>
        SigningIn = 1,

        /// <summary>
        /// The player is signed in. <see cref="PlayerSignIn.Entity"/> gives the player's PlayFab entity.
        /// </summary>
        SignedIn = 2,

        /// <summary>
        /// The sign-in shuts down. It waits for the PlayFab calls that it started.
        /// </summary>
        ShuttingDown = 3,

        /// <summary>
        /// The sign-in has shut down. The state does not change any more. After a forced shutdown, the sign-in still
        /// closes the entity of each late sign-in call, and then <see cref="PlayerSignIn.IsShutDown"/> becomes true.
        /// </summary>
        ShutDown = 4,
    }
}
