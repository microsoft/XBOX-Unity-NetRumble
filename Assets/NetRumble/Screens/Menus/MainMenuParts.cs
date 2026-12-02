// What every main menu shows besides the player: the play modes, the build line, the connection and the options.
#nullable enable

using System;
using NetRumble.Core.Net;
using NetRumble.Platform;
using NetRumble.Platform.Networking;
using NetRumble.Screens.Options;

namespace NetRumble.Screens.Menus
{
    /// <summary>
    /// What every main menu of the game shows besides the signed-in player: the rows of the play
    /// modes, the build line, the device's connection, which turns the online rows off while
    /// the device is surely offline, and the options.
    /// </summary>
    /// <remarks>
    /// The start-up makes it once, and it checks every part then. So a missing part stops the
    /// start-up at once, and not later, when a player opens the menu.
    /// </remarks>
    public sealed class MainMenuParts
    {
        /// <param name="playModes">The play modes of this build.</param>
        /// <param name="build">This build's build ID, for the build line.</param>
        /// <param name="options">The player's settings and controls, for the rows of Options.</param>
        /// <exception cref="ArgumentException">The build ID is missing.</exception>
        public MainMenuParts(
            PlayModes playModes,
            BuildId build,
            (IConnectivity Connectivity, IPackageIdentity PackageIdentity) platform,
            PlayerOptions options)
        {
            var modes = playModes ?? throw new ArgumentNullException(nameof(playModes));
            var connectivity = platform.Connectivity
                ?? throw new ArgumentNullException(nameof(platform), "The menu needs the device's connection.");
            var packageIdentity = platform.PackageIdentity
                ?? throw new ArgumentNullException(nameof(platform), "The menu needs the package identity result.");
            var playerOptions = options ?? throw new ArgumentNullException(nameof(options));

            if (build.IsEmpty)
            {
                throw new ArgumentException("The main menu shows the build, so it needs its build ID.", nameof(build));
            }

            Build = build;
            PlayModes = modes;
            Connectivity = connectivity;
            PackageIdentity = packageIdentity;
            Options = playerOptions;
        }

        /// <summary>The play modes of this build, in the order of the rows.</summary>
        internal PlayModes PlayModes { get; }

        /// <summary>This build's build ID, for the build line.</summary>
        internal BuildId Build { get; }

        /// <summary>The device's connection, for the online rows.</summary>
        internal IConnectivity Connectivity { get; }

        internal IPackageIdentity PackageIdentity { get; }

        /// <summary>The player's settings and controls, for the rows of Options.</summary>
        internal PlayerOptions Options { get; }
    }
}
