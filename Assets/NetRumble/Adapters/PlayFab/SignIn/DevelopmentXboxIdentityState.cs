#if UNITY_EDITOR || DEVELOPMENT_BUILD
namespace NetRumble.Adapters.PlayFab.SignIn
{
    /// <summary>
    /// DEVELOPMENT ONLY. The states of the <c>DevelopmentXboxIdentity</c>.
    /// </summary>
    /// <remarks>
    /// The identity exists only in the Editor and in development builds.
    /// </remarks>
    public enum DevelopmentXboxIdentityState
    {
        /// <summary>
        /// The identity has no Xbox user.
        /// </summary>
        NoUser = 0,

        /// <summary>
        /// The identity adds the default Xbox user, the user who started the game. The add shows no window.
        /// </summary>
        AddingUser = 1,

        /// <summary>
        /// The identity has an Xbox user, and it gives it to the PlayFab adapter.
        /// </summary>
        UserAdded = 2,

        /// <summary>
        /// The identity shuts down. It waits for the call of Unity's GDK package that it started.
        /// </summary>
        ShuttingDown = 3,

        /// <summary>
        /// The identity has shut down. The state does not change any more.
        /// </summary>
        ShutDown = 4,
    }
}
#endif
