// The player's online sign-in: online play needs it and Practice does not, so it can come after the game's sign-in.
#nullable enable

namespace NetRumble.Platform.Identity
{
    /// <summary>The state of the signed-in player's sign-in to the online service.</summary>
    /// <remarks>Zero is <see cref="NoPlayer"/>, so an unset value never says that a player is signed in.</remarks>
    public enum OnlineSignInState : byte
    {
        /// <summary>No player is signed in to the game.</summary>
        NoPlayer = 0,

        /// <summary>The player is signed in to the online service, so online play can start.</summary>
        SignedIn = 1,

        /// <summary>A sign-in of the player to the online service runs.</summary>
        SigningIn = 2,

        /// <summary>
        /// The player has no sign-in to the online service: the sign-in of the game went on without it,
        /// because the device had no connection or the service did not answer,
        /// or a later sign-in failed. <see cref="IOnlineSignIn.BeginSignIn"/> tries again,
        /// except after a refusal with <see cref="PlatformStatus.Unavailable"/>.
        /// </summary>
        NotSignedIn = 3,
    }

    /// <summary>
    /// The signed-in player's sign-in to the online service. Online play needs it. Practice, the match history and the
    /// options need only the platform's player and loaded saves.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A sign-in of the game goes on without the online service when the device
    /// has no connection or the service fails, so the player can play offline.
    /// The first online choice then asks for the sign-in with <see cref="BeginSignIn"/>,
    /// and reads <see cref="State"/> until it is no longer <see cref="OnlineSignInState.SigningIn"/>.
    /// The state leaves <see cref="OnlineSignInState.SigningIn"/> only when <see cref="LastFailure"/>
    /// already gives the status of that sign-in, so the words of a refusal name its own failure.
    /// </para>
    /// <para>
    /// Use it on the main thread only. The implementation changes <see cref="State"/> only from its own update and from
    /// <see cref="BeginSignIn"/>, and it raises no event.
    /// </para>
    /// </remarks>
    public interface IOnlineSignIn
    {
        /// <summary>The state of the signed-in player's sign-in to the online service. Allocates nothing.</summary>
        OnlineSignInState State { get; }

        /// <summary>
        /// The status of the last sign-in to the online service that ended without success,
        /// for the words of a refusal. Ok after a sign-in that worked, and while none has ended yet.
        /// </summary>
        PlatformStatus LastFailure { get; }

        /// <summary>
        /// Starts the sign-in of the signed-in player to the online service, when <see cref="State"/> is
        /// <see cref="OnlineSignInState.NotSignedIn"/>. A sign-in that cannot start leaves the state as it was,
        /// with its reason in <see cref="LastFailure"/>. Does nothing in every other state. After a sign-in that ended
        /// with <see cref="PlatformStatus.Unavailable"/>, such as an account that the service may not make for the
        /// player, none starts until the player signs in to the game again: no new sign-in can change that refusal.
        /// </summary>
        void BeginSignIn();
    }
}
