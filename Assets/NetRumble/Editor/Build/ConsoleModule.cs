// The seam between the console builds and Unity's console module settings, which only a console assembly compiles.
#nullable enable

using System;

namespace NetRumble.Editor.Build
{
    /// <summary>
    /// EDITOR ONLY. The build settings of the active console in
    /// Unity's console module: its Build Type and its Deploy Method.
    /// </summary>
    internal interface IConsoleModuleSettings
    {
        /// <summary>The Build Type: a value of the module's GameCoreBuildSubtarget.</summary>
        int BuildSubtarget { get; set; }

        /// <summary>The name of the Build Type, for a message.</summary>
        string BuildSubtargetName { get; }

        /// <summary>The name of the Deploy Method, for a message.</summary>
        string DeployMethod { get; }

        /// <summary>True when the Deploy Method makes a package after the build: Package or PackageStreaming.</summary>
        bool DeployMakesPackage { get; }
    }

    /// <summary>
    /// EDITOR ONLY. The build settings of Unity's console module. <c>NetRumble.Editor.Console</c>
    /// registers them for XBOX Series X|S, and <c>NetRumble.Editor.Console.XboxOne</c> for XBOX One.
    /// Only an Editor with that console's target active compiles each one,
    /// so this assembly names no define of the console module (docs/architecture.md#compile-defines).
    /// </summary>
    internal static class ConsoleModule
    {
        /// <summary>
        /// The settings of the console whose target is active, or null when no console's target is active.
        /// </summary>
        public static IConsoleModuleSettings? Settings { get; private set; }

        /// <summary>Registers the settings. A console Editor assembly calls it when the Editor loads.</summary>
        public static void Register(IConsoleModuleSettings settings)
            => Settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }
}
