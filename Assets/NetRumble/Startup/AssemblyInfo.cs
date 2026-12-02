using System.Runtime.CompilerServices;

// The console's source of the process events registers itself and writes its outcome lines.
[assembly: InternalsVisibleTo("NetRumble.Console")]

// The start-up's development tools register themselves and use the start-up's parts.
[assembly: InternalsVisibleTo("NetRumble.Development.Startup")]
[assembly: InternalsVisibleTo("NetRumble.Development.TestHooks")]