// The seam between the start-up and the console's source of the process events, which only a console player compiles.
#nullable enable

using System;
using NetRumble.Platform;

namespace NetRumble.Startup
{
    /// <summary>
    /// The console's source of the platform's process events. It follows the events only from <see cref="Listen"/>.
    /// </summary>
    internal interface IConsoleLifecycle : IProcessLifecycle, IDisposable
    {
        /// <summary>
        /// Starts to follow the console's events. Call it once,
        /// at the end of the start-up, after every part of the suspend has joined.
        /// </summary>
        void Listen();
    }

    /// <summary>
    /// Makes the console's source of the process events. The <c>NetRumble.Console</c> assembly registers it.
    /// Only a console player compiles that assembly, because the source uses Unity's console module.
    /// </summary>
    internal static class ConsoleLifecycles
    {
        private static Func<IConsoleLifecycle>? s_create;

        /// <summary>
        /// Registers how to make the console's source. <c>NetRumble.Console</c> calls it before the first scene loads.
        /// </summary>
        public static void Register(Func<IConsoleLifecycle> create)
            => s_create = create ?? throw new ArgumentNullException(nameof(create));

        /// <summary>
        /// Makes the console's source, or gives null when no assembly registered one: on PC and in the Editor.
        /// </summary>
        public static IConsoleLifecycle? Create() => s_create?.Invoke();
    }
}
