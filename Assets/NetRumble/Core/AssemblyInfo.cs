using System.Runtime.CompilerServices;

// The unit tests damage ships and give shots an owner through internal members.
[assembly: InternalsVisibleTo("NetRumble.Tests.EditMode")]

// The autopilot of the test hooks flies the local ship with the bot logic of Practice.
[assembly: InternalsVisibleTo("NetRumble.Development.TestHooks")]