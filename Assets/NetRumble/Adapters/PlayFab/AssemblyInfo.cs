using System.Runtime.CompilerServices;

// The unit tests use the internal PlayerTextQueue.
[assembly: InternalsVisibleTo("NetRumble.Tests.EditMode")]

// The PlayFab part of the test hooks uses the PlayFab calls, their results,
// the multiplayer start and the hold of the saves request.
[assembly: InternalsVisibleTo("NetRumble.Adapters.PlayFab.Development")]