// Gives the PlayFab adapter the handle of NetRumble's XBOX user for PlayFab sign-in. It borrows the handle; XboxUsers
// owns it. The PlayFab sign-in with that user follows Godot NetRumble identity_service.gd.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.SignIn;
using NetRumble.Adapters.Xbox;
using XUserHandle = Unity.XGamingRuntime.XUserHandle;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// NetRumble's identity for the PlayFab adapter. It gives the PlayFab sign-in the handle of the XBOX
    /// user that <see cref="XboxUsers"/> added.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The bridge only borrows the handle. <see cref="XboxUsers"/> owns it and closes it, so the
    /// bridge never closes it and keeps no copy. The PlayFab adapter reads the handle when the game starts
    /// an XBOX sign-in or a refresh, and it needs the handle until that sign-in or refresh has
    /// ended. So at the end the PlayFab adapter stops first, and only then does <see cref="XboxUsers"/>
    /// close the handle.
    /// </para>
    /// <para>
    /// Only a build with "Build for Microsoft GDK" on has an XBOX user. In every other build the
    /// bridge gives no user, and such a build has no XBOX sign-in in the PlayFab adapter either.
    /// </para>
    /// <para>The PlayFab adapter reads it on the main thread. The read makes no garbage.</para>
    /// </remarks>
    internal sealed class XboxIdentityBridge : IXboxIdentity
    {
        private readonly XboxUsers _users;

        /// <param name="users">The XBOX user of the game, which owns the handle.</param>
        public XboxIdentityBridge(XboxUsers users)
        {
            _users = users ?? throw new ArgumentNullException(nameof(users));
        }

        /// <inheritdoc />
        public XUserHandle? XboxUser
        {
            get
            {
#if MICROSOFT_GDK_SUPPORT
                return _users.UserHandle;
#else
                return null;
#endif
            }
        }
    }
}
