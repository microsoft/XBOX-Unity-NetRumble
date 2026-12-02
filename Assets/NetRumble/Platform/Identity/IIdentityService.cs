// Ported from XBOX-MonoGame-NetRumble src/NetRumble.Platform/Identity/IIdentityService.cs at ff49202 (MIT).
#nullable enable

using System;
using System.Threading.Tasks;

namespace NetRumble.Platform.Identity
{
    /// <summary>Sign-in, and the player whom the game acts for.</summary>
    /// <remarks>
    /// <para>
    /// NetRumble owns this interface. In every build, the online account of the PlayFab adapter
    /// implements it over the PlayFab adapter and Unity's GDK packages: the launching XBOX user, then
    /// the PlayFab sign-in, as in Godot. Every kind of play, Practice too, needs a signed-in
    /// player and loaded saves. Online play also needs the PlayFab sign-in. When the device had
    /// no connection, or PlayFab could not be reached, that sign-in comes at the first online
    /// choice (<see cref="IOnlineSignIn"/>).
    /// An <see cref="ISignInProgress"/> that comes with the service reports the steps
    /// of its sign-in.
    /// </para>
    /// <para>
    /// <b>Threads and tasks.</b> These rules hold for every implementation of this interface
    /// and of <see cref="Storage.IGameSaveService"/>:
    /// </para>
    /// <list type="bullet">
    /// <item>The adapter completes every task, and raises every event, on the game's main
    /// thread, from its own update. It never raises an event while a call into the service
    /// runs, as for <c>IMatchTransport</c>.</item>
    /// <item>A returned task never faults and is never cancelled. Every failure comes back as
    /// a result.</item>
    /// <item>NetRumble code never uses <c>ConfigureAwait(false)</c>, <c>Task.Run</c>,
    /// <c>async void</c> or <c>TaskCreationOptions.RunContinuationsAsynchronously</c>.</item>
    /// </list>
    /// </remarks>
    public interface IIdentityService
    {
        /// <summary>The signed-in player, or null.</summary>
        PlatformUser? CurrentUser { get; }

        /// <summary>
        /// The signed-in player changed: a sign-in, a sign-out, or an account change in the
        /// system. Null means that nobody is signed in. The game ends the session and releases
        /// the saves.
        /// </summary>
        event Action<PlatformUser?>? UserChanged;

        /// <summary>
        /// The system changed the account of the signed-in player, and the value says how. The
        /// service raises it only for the account of its own signed-in player, after it has
        /// taken its own steps for that change, and before it takes the next change. So during
        /// <see cref="AccountChange.SigningOut"/>, the player is still signed in, also when the
        /// sign-out has come in the same update. After <see cref="AccountChange.SignedOut"/>,
        /// <see cref="CurrentUser"/> is null, and <see cref="UserChanged"/> follows in the same
        /// update. A service whose player has no system account never raises it.
        /// </summary>
        event Action<AccountChange>? AccountChanged;

        /// <summary>Signs the player in.</summary>
        /// <returns>
        /// A task that ends with Ok when <see cref="CurrentUser"/> holds the player, with
        /// Canceled when <see cref="SignOut"/> stopped the sign-in, or with a failure status.
        /// The screens word each status from the string table. One sign-in runs at a time: a
        /// call while one runs gets the same task. A call while a player is signed in ends with
        /// Ok.
        /// </returns>
        Task<PlatformResult> SignInAsync();

        /// <summary>
        /// Signs the player out of the game, not out of the system. <see cref="CurrentUser"/>
        /// is null when this returns, and a sign-in that runs ends with Canceled.
        /// <see cref="UserChanged"/> follows from the adapter's update.
        /// </summary>
        void SignOut();
    }
}
