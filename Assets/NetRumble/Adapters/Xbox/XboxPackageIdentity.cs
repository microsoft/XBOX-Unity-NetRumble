#nullable enable

#if MICROSOFT_GDK_SUPPORT && UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using System.Runtime.InteropServices;
#endif
using NetRumble.Platform;

namespace NetRumble.Adapters.Xbox
{
    public sealed class XboxPackageIdentity : IPackageIdentity
    {
#if MICROSOFT_GDK_SUPPORT && UNITY_STANDALONE_WIN && !UNITY_EDITOR
        private const int ErrorInsufficientBuffer = 122;
        private const int AppModelErrorNoPackage = 15700;

        public PackageIdentityState State { get; } = ReadState();

        private static PackageIdentityState ReadState()
        {
            uint length = 0;
            return GetCurrentPackageFullName(ref length, IntPtr.Zero) switch
            {
                ErrorInsufficientBuffer => PackageIdentityState.Present,
                AppModelErrorNoPackage => PackageIdentityState.Missing,
                _ => PackageIdentityState.Unavailable,
            };
        }

        [DllImport("kernel32.dll")]
        private static extern int GetCurrentPackageFullName(ref uint packageFullNameLength, IntPtr packageFullName);
#else
        public PackageIdentityState State => PackageIdentityState.NotApplicable;
#endif
    }
}
