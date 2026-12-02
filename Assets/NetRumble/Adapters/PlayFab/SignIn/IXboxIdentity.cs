using NetRumble.Adapters.PlayFab.Runtime;
using XUserHandle = Unity.XGamingRuntime.XUserHandle;

namespace NetRumble.Adapters.PlayFab.SignIn
{
    /// <summary>
    /// The game's identity: it gives the PlayFab adapter the Xbox user who plays, for PlayFab sign-in.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The game owns its Xbox users. It adds them with Unity's GDK package, for example with <c>SDK.XUserAddAsync</c>,
    /// and it handles the sign-in user interface, privileges and sign-out.
    /// NetRumble implements this interface with Unity's GDK package.
    /// In the Editor and in development builds, <c>DevelopmentXboxIdentity</c> is a simple implementation
    /// for development runs.
    /// </para>
    /// <para>
    /// <see cref="PlayerSignIn"/> reads <see cref="XboxUser"/> on the main thread, when the game starts an Xbox
    /// sign-in or a refresh. The Party owner reads it through the sign-in, in <c>PartyOwner.AddXboxPlayer</c>.
    /// A refresh and the Party owner refuse a user who is not the user who signed in.
    /// </para>
    /// </remarks>
    public interface IXboxIdentity
    {
        /// <summary>
        /// Gets the signed-in Xbox user, or null when the game has none.
        /// </summary>
        /// <remarks>
        /// Keep the handle open while <see cref="PlayerSignIn.IsXboxUserInUse"/> is true:
        /// a PlayFab call that started with the handle can still run after its operation has ended.
        /// The PlayFab adapter reads it in steady state, so an implementation must not allocate.
        /// </remarks>
        XUserHandle XboxUser
        {
            [HotPath]
            get;
        }
    }
}
