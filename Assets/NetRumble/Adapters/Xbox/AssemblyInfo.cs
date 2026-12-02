using System.Runtime.CompilerServices;

// The build check reads the game configuration through GameConfigFile, so the build and the game read that file with
// the same rules. The build check is an Editor assembly, so no player contains it.
[assembly: InternalsVisibleTo("NetRumble.Editor.Build")]

// The Xbox part of the test hooks uses the record of a GDK call and its words.
[assembly: InternalsVisibleTo("NetRumble.Adapters.Xbox.Development")]