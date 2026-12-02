using System.Runtime.CompilerServices;

// The development tools read the chat parts of the online screens,
// and the quick runs of the test hooks press the keys of the play flow's screens.
[assembly: InternalsVisibleTo("NetRumble.Development.Startup")]
[assembly: InternalsVisibleTo("NetRumble.Development.TestHooks")]