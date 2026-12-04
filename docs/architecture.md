# NetRumble architecture

[Documentation index](README.md)

> **You do not need this page to run the sample.** It is a map of the code for people who read or change it.

NetRumble keeps its game rules apart from the platform services.
The game rules call small interfaces in `Assets/NetRumble/Platform`.
Adapters implement those interfaces over Unity's Microsoft Game Development Kit (GDK) package and the PlayFab SDK.
Only the start-up code makes both sides and joins them.

See also: [Configuration](configuration.md) · [Platform services](platform-services.md) · [PlayFab in NetRumble](playfab.md) · [Multiplayer](multiplayer.md) · [Glossary](glossary.md)

```text
Screens (uGUI) and game rules
            |
            v
  NetRumble.Platform interfaces
            |
     ---------------
     |             |
     v             v
XBOX adapter  PlayFab adapter
```

- [How the game starts](#how-the-game-starts)
- [The frame loop](#the-frame-loop)
- [Folders and assemblies](#folders-and-assemblies)
- [Compile defines](#compile-defines)
- [Interfaces and adapters](#interfaces-and-adapters)
- [The PlayFab adapter](#the-playfab-adapter)
- [Development code](#development-code)
- [Screens](#screens)
- [Process lifecycle](#process-lifecycle)
- [Logs](#logs)
- [Zero-garbage hot paths](#zero-garbage-hot-paths)

---

## How the game starts

The game starts from code, not from a scene.
The start scene, [`Start.unity`](../Assets/NetRumble/Scenes/Start.unity), holds no game object.

```text
StartupHook -> GameBootstrap.Awake -> sign-in screen
```

### StartupHook

[`StartupHook.cs`](../Assets/NetRumble/Startup/StartupHook.cs) runs once, after the first scene loads.
This happens when Play starts in the Editor, and when a player starts.
It makes one `NetRumble` GameObject, marks it `DontDestroyOnLoad`, and adds `GameBootstrap`.
It leaves a scene alone when that scene already has a game or starts its own services.

### GameBootstrap

[`GameBootstrap.cs`](../Assets/NetRumble/Startup/GameBootstrap.cs) makes and owns the long-lived services.
It has `[DefaultExecutionOrder(-100)]`, so its `Awake` runs early.
`Awake` also sets `Application.runInBackground`, so the PlayFab pump and online play go on when the window loses focus.

`Awake` makes the parts in this order. Each part comes after the parts that it uses.

1. **The development tools**, in development builds and the Editor only. See [Development code](#development-code).
2. **The Gaming Runtime, the XBOX user and the PlayFab adapter.** [`PlatformHosts.cs`](../Assets/NetRumble/Startup/PlatformHosts.cs) starts [`GamingRuntimeHost`](../Assets/NetRumble/Adapters/Xbox/GamingRuntimeHost.cs) first. Then it makes [`XboxUsers`](../Assets/NetRumble/Adapters/Xbox/XboxUsers.cs) and [`PlayFabRuntimeHost`](../Assets/NetRumble/Adapters/PlayFab/PlayFabRuntimeHost.cs).
3. **The quit drain and the PlayFab start.** [`QuitDrain`](../Assets/NetRumble/Startup/QuitDrain.cs) comes first, and then the PlayFab adapter starts.
4. **The connectivity**, through [`KitConnectivity`](../Assets/NetRumble/Adapters/PlayFab/KitConnectivity.cs).
5. **The build stamp, the fonts, the input actions, the UI root and the audio.**
6. **XBOX services, online play and the sign-in services.** [`XboxServicesHost`](../Assets/NetRumble/Adapters/Xbox/XboxServicesHost.cs), [`OnlinePlay`](../Assets/NetRumble/Startup/OnlinePlay.cs) and [`SignInServices`](../Assets/NetRumble/Startup/SignInServices.cs). XBOX services start with the SCID that the sign-in services give.
7. **The screens and the player's services.** The screen stack, the [play gate](../Assets/NetRumble/Startup/PlayGate.cs), the match history, the settings, the achievements, the save commit, the leaderboards, the cloud copy of the saves, the play flow, the presence and the invitations.
8. **The process lifecycle**, through [`GameLifecycle`](../Assets/NetRumble/Startup/GameLifecycle.cs).

The sign-in screen comes last.
When the Gaming Runtime or the PlayFab adapter cannot start, the log says why.
The sign-in screen still shows, but the sign-in fails, so no play mode starts ([`OnlineAccount.SignIn.cs`](../Assets/NetRumble/Adapters/PlayFab/OnlineAccount.SignIn.cs)).

### The sign-in chain

[`OnlineAccount.cs`](../Assets/NetRumble/Adapters/PlayFab/OnlineAccount.cs) runs each sign-in attempt in this order:

```text
title check -> XBOX user -> PlayFab sign-in -> display name -> XBOX saves -> main menu
```

[`PlayGate.cs`](../Assets/NetRumble/Startup/PlayGate.cs) starts a play mode only for a player whose saves are ready.
[Platform services](platform-services.md#the-sign-in-chain) shows the chain step by step.

---

## The frame loop

Unity calls `GameBootstrap.Update` once a frame.
It runs the parts in a fixed order:

| Stage | Main calls | Why it matters |
|---|---|---|
| 1 | The settings' window step, `QuitDrain.Update`, `PcLifecycle.Update` | These run even while the game is suspended. |
| 2 | The suspend check | While the game is suspended, the rest of the frame does not run. |
| 3 | `GamingRuntimeHost.DispatchCompletions` | GDK callbacks run here, on the main thread. |
| 4 | `XboxUsers.Update`, `PlayFabRuntimeHost.Pump`, `KitConnectivity.Update` | The XBOX user and the PlayFab adapter move forward in one known place. |
| 5 | The achievement reports, the lifecycle, online play, the sign-in services, the leaderboards, the cloud saves | These read the results of stage 4. |
| 6 | The controllers, the invitations, the play flow, the presence and the notices | The game's own flows run last. |

[`ScreenStackRunner.cs`](../Assets/NetRumble/Screens/Stack/ScreenStackRunner.cs) has `[DefaultExecutionOrder(100)]`.
So the screens update after the services in the same frame.

---

## Folders and assemblies

The game code is in [`Assets/NetRumble`](../Assets/NetRumble).
Assembly definition files (`.asmdef`) split it into assemblies, so each part can use only the parts that it names.

| Folder | Assembly | What it holds |
|---|---|---|
| `Platform` | `NetRumble.Platform` | The service interfaces and the shared value types |
| `Platform/Device` | `NetRumble.Platform.Device` | Reports whether the running player is on console without a console SDK dependency in game rules |
| `Core` | `NetRumble.Core` | The match rules and the simulation |
| `Text` | `NetRumble.Text` | The string table and the text IDs |
| `Game` | `NetRumble.Game` | Rendering, input, effects, audio, the profile and the achievement counters |
| `Screens` | `NetRumble.Screens` | Every screen, the UI root and the screen stack |
| `Startup` | `NetRumble.Startup` | The start-up, the wiring, the frame loop and the lifecycle |
| `Console` | `NetRumble.Console` | Adapts the Series X\|S player's lifecycle events to the shared game lifecycle |
| `Adapters/Xbox` | `NetRumble.Adapters.Xbox` | XBOX services over Unity's GDK package |
| `Adapters/PlayFab` | `NetRumble.Adapters.PlayFab` | PlayFab services over the PlayFab SDK |
| `Adapters/PlayFab/Editor` | `NetRumble.Adapters.PlayFab.Editor` | The PlayFab adapter's Editor code |
| `Development/Practice`, `Development/Startup` | `NetRumble.Development.Practice`, `NetRumble.Development.Startup` | The development tools (development only) |
| `Game/Editor` | `NetRumble.Game.Editor` | The texture importer and the shader check (Editor only) |
| `Editor/Build` | `NetRumble.Editor.Build` | The build check of the XBOX and PlayFab settings, and the build methods (Editor only) |
| `Tests/EditMode` | `NetRumble.Tests.EditMode` | The unit tests, in NUnit (Editor only) |

The assembly files enforce these rules:

- `Platform`, `Core` and `Text` set `noEngineReferences`, so they cannot use `UnityEngine`. `Core` references only `Platform`.
- `Screens` references no adapter, no PlayFab SDK and no GDK package.
- Only `NetRumble.Adapters.PlayFab` references the PlayFab SDK's assembly, `PlayFabAssembly`.
- Only the XBOX and PlayFab adapters reference the run-time assembly of Unity's GDK package, `Unity.Microsoft.GDK`. The Editor build code uses the package's tools.
- The development assemblies have the define constraint `UNITY_EDITOR || DEVELOPMENT_BUILD`, so a release build does not contain them.
- The tests have the define constraint `UNITY_INCLUDE_TESTS`.

[Compile defines](#compile-defines) explains each define.

---

## Compile defines

These four defines control the shared and Windows build paths. See [Platform defines](platform-defines.md) for console assemblies and runtime checks.
The goal is code that reads the same in every build, with few `#if` blocks.

| Define | What it means here |
|---|---|
| `MICROSOFT_GDK_SUPPORT` | The GDK APIs are available. It is the one define for "the code can call the Gaming Runtime". `ProjectSettings/ProjectSettings.asset` gives it to `Standalone`. At each build, Unity's GDK tools add or remove it, based on the build target's entry in the GDK settings. |
| `UNITY_STANDALONE_WIN` | A Windows player or the Windows Editor. The code uses it only for Windows APIs. For example, [`Startup/WindowsSleepNotices.cs`](../Assets/NetRumble/Startup/WindowsSleepNotices.cs) handles Sleep notices. |
| `UNITY_EDITOR` | The Editor. Its usual Unity meaning. |
| `DEVELOPMENT_BUILD` | A development player. Its usual Unity meaning. NetRumble's development tools compile only with it or in the Editor. |

Check 1 of [`tools/build.ps1`](../tools/build.ps1) rejects a reserved platform symbol in C# sources under `Assets`; it does not enforce a general allowlist.
[Repository checks](../tools/repository-checks.md#the-build-checks-buildps1) lists every check.

---

## Interfaces and adapters

The game rules use the interfaces in [`Assets/NetRumble/Platform`](../Assets/NetRumble/Platform), not the service SDKs.
Each adapter implements some of those interfaces.
It turns the game's types into the service's calls, and the answers back into the game's types.

| Area | Interfaces (examples) | Adapters (examples) |
|---|---|---|
| Identity and sign-in | `IIdentityService`, `ISignInProgress`, `IOnlineSignIn` | `OnlineAccount` |
| Saves and connectivity | `IGameSaveService`, `ICloudSaves`, `IConnectivity` | `XboxGameSaves`, `PlayFabCloudSaves`, `KitConnectivity` |
| Lobbies, matchmaking and transport | `ILobbies`, `IMatchTickets`, `IPartyNetworks`, `IMatchTransport` | `PlayFabLobbies`, `PlayFabMatchTickets`, `PlayFabPartyNetworks`, `PartyMatchTransport` |
| Chat | `IMatchChat`, `ICaptionSource` | `PlayFabMatchChat`, `PlayFabCaptions` |
| Social and invitations | `IJoinRequests`, `IPresenceWriter`, `IActivityWriter`, `IFriendActivities`, `IRecentPlayers`, `IInviteWindow` | `XboxInvitations`, `XboxPresence`, `XboxActivity` |
| Profiles and system UI | `IPlayerPictures`, `IProfileCards`, `IPlayerReports`, `IPlayerPrivileges`, `ISystemKeyboard` | `XboxGamerPictures`, `XboxProfileCards`, `XboxPlayerReports`, `XboxPrivileges`, `XboxSystemKeyboard` |
| Leaderboards | `ILeaderboardReader`, `IScorePoster` | `PlayFabLeaderboards`, `PlayFabScorePosts` |

When a service is not available, the start-up can give a stand-in instead.
Examples are [`UnavailableLeaderboardReader`](../Assets/NetRumble/Platform/Leaderboards/UnavailableLeaderboardReader.cs) and [`NoScorePosts`](../Assets/NetRumble/Platform/Leaderboards/NoScorePosts.cs).

---

## The PlayFab adapter

The PlayFab adapter is in [`Assets/NetRumble/Adapters/PlayFab`](../Assets/NetRumble/Adapters/PlayFab).
It is the only game code that calls the PlayFab SDK, and it uses only the SDK's public C# API.
It covers sign-in, cloud saves, lobbies, matchmaking, Party networks, chat and leaderboards.

| Folder | What it holds |
|---|---|
| The root | The game services, such as `OnlineAccount`, `PlayFabLobbies` and `PlayFabLeaderboards`. They implement the game's interfaces. |
| `SignIn`, `CloudSaves`, `Lobby`, `Matchmaking`, `Networking`, `Chat`, `Leaderboards` | One folder for each feature: its state and its calls file, which holds the feature's SDK calls |
| `Privacy` | The XBOX privacy checks of the chat |
| `Multiplayer` | The start and stop of the PlayFab Multiplayer library, which the lobbies and the matchmaking share |
| `Runtime` | What the features share: the runtime, the pump, the settings, the results, the pools, the log and the `[HotPath]` attribute |
| `Resources/NetRumble` | The settings asset |
| `Editor` | Editor code (Editor only) |

Some names in the adapter start with `Kit`, such as `KitRuntime` and `KitConnectivity`.
They are parts of the PlayFab adapter.

`PlayFabRuntimeHost` loads the settings from `Resources/NetRumble/PlayFabAdapterSettings`, starts the adapter's runtime and pumps it once a frame.
[PlayFab in NetRumble](playfab.md) maps each feature to its files and its SDK calls.

---

## Development code

Development code is in development assemblies, behind hooks that the game owns.
The game files have no `DEVELOPMENT_BUILD` blocks for it.

- [`DevelopmentStartups.cs`](../Assets/NetRumble/Startup/DevelopmentStartups.cs) is the hook of the start-up. `NetRumble.Development.Startup` registers its tools there before the first scene loads. `GameBootstrap` calls the tools at fixed points of the start, the frame and the end. A release build has no development assembly, so the hook stays empty.
- The development tools add the [options for development players](building.md#options-for-development-players), the font check, the F9 key and the development outcome lines.
- Another development assembly can register its own tools at the same hook. A later registration replaces an earlier one.
- No build has an offline sign-in. Even the Editor and development builds sign in an XBOX user and load the XBOX saves before any play ([`SignInServices.cs`](../Assets/NetRumble/Startup/SignInServices.cs)).
- In a development build, `--practice` starts that sign-in for you, and then Practice ([`DevelopmentStartup.cs`](../Assets/NetRumble/Development/Startup/DevelopmentStartup.cs)).

---

## Screens

The UI uses uGUI and the TextMeshPro that is part of `com.unity.ugui`.
Code builds the screens. They are not scene prefabs.

- [`UiRoot`](../Assets/NetRumble/Screens/UiRoot.cs) makes the canvas, the layer of the notices and the EventSystem.
- [`ScreenStack`](../Assets/NetRumble/Screens/Stack/ScreenStack.cs) decides which screen has the focus and the input, and what Back does.
- [`GameScreens`](../Assets/NetRumble/Screens/GameScreens.cs) makes the screens.
- [`PlayFlow`](../Assets/NetRumble/Screens/Flow/PlayFlow.cs) leads the player from the lobby to the match and to the results.

---

## Process lifecycle

[`GameLifecycle`](../Assets/NetRumble/Startup/GameLifecycle.cs) owns the constrain, the suspend and the resume.
[`PcLifecycle`](../Assets/NetRumble/Startup/PcLifecycle.cs) gives it the window's focus and the PC's Sleep.
[`ConsoleLifecycle`](../Assets/NetRumble/Console/ConsoleLifecycle.cs) supplies the console's constrain, suspend and resume events to the same flow.

| Event | What happens, in order |
|---|---|
| Suspend | Commit the saves, end the matches, suspend the PlayFab adapter, end the sign-in that runs, stop the audio |
| Resume | Check the XBOX account, start the audio again, show the right screens |
| Quit on PC | Stop the audio, commit the saves, end the online work, retire the activity, end the chat and Party |

A suspend does each step at once and never waits, because the platform can end a suspended game.
The resume runs in the first update after the PlayFab adapter's first pump.
[Platform services](platform-services.md#constrain-suspend-resume-and-connectivity) gives the details.

`GameBootstrap.OnDestroy` ends the game's flows and the screens first.
Then it ends the sign-in services, so a running sign-in still gets its one result.
Then [`PlatformHosts`](../Assets/NetRumble/Startup/PlatformHosts.cs) stops the PlayFab adapter, then XBOX services and the XBOX user.
The Gaming Runtime stops last, only after every GDK call that the game made has called back.

---

## Logs

NetRumble writes its logs with `Debug.Log`, `Debug.LogWarning` and `Debug.LogError`.
A line starts with `NetRumble` and its area, such as `NetRumble lifecycle:`.
The game logs changes of state and failures, not a line in every frame.

The start-up also writes outcome lines: one fixed line for each event of the start, the sign-in, the screens and the end.
[`PlatformOutcomes.cs`](../Assets/NetRumble/Startup/PlatformOutcomes.cs) writes them.
An outcome line holds status names, codes, counts and times.
It never holds a player's name or the raw detail of a failure, which can name a title, a sandbox or a path.

---

## Zero-garbage hot paths

The PlayFab adapter marks each method that runs every frame or in a steady state with `[HotPath]`.
The attribute is in [`HotPathAttribute.cs`](../Assets/NetRumble/Adapters/PlayFab/Runtime/HotPathAttribute.cs), and it does nothing at run time.
A static allocation gate starts its scan at each marked method.
It fails the build when a marked method can reach an allocation that its allow list does not permit.
It lists a call into the PlayFab SDK as an SDK call, and it does not fail for it.
The adapter does not work around the SDK's own garbage.
[SDK maintenance](sdk-maintenance.md#the-allocation-gate) explains the gate, and [Repository checks](../tools/repository-checks.md#the-build-checks-buildps1) explains how to run it.
