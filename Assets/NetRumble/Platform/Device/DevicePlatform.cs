// The kind of device that runs the game: an XBOX console, or a PC or the Editor.
#nullable enable

using UnityEngine;

namespace NetRumble.Platform
{
    /// <summary>
    /// The kind of device that runs the game. Game code asks <see cref="IsConsole"/> at run time and names no define of
    /// the console module, so each assembly compiles the same code on every platform
    /// (docs/architecture.md#compile-defines).
    /// </summary>
    /// <remarks>It has its own assembly, because <c>NetRumble.Platform</c> has no engine references.</remarks>
    public static class DevicePlatform
    {
        /// <summary>
        /// True on an XBOX Series X|S or XBOX One console.
        /// False on PC and in the Editor, whatever the active build target.
        /// </summary>
        public static readonly bool IsConsole =
            Application.platform is RuntimePlatform.GameCoreXboxSeries or RuntimePlatform.GameCoreXboxOne;
    }
}
