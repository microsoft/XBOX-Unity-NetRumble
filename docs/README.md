# NetRumble for Unity documentation

These pages explain how to build, run, configure and extend NetRumble for Unity on Windows PC and XBOX Series X|S.
It uses Unity 6, the Microsoft Game Development Kit (GDK) and PlayFab.
Start with the [README](../README.md) for what the sample is and how to run it in a few steps.

```text
docs/
├── README.md               this index
├── building.md             build and run
├── console.md              Series X|S access and compatibility
├── configuration.md        titles, sandbox and settings
├── troubleshooting.md      symptoms, causes and fixes
├── known-issues.md         known limits
├── walkthroughs.md         platform flows step by step
├── architecture.md         code layout and compile defines
├── platform-defines.md     shared and platform-specific code
├── playfab.md              PlayFab features and calls
├── platform-services.md    XBOX sign-in, saves and more
├── multiplayer.md          lobbies, Party and chat
├── matchmaking.md          Quick Match
├── leaderboards.md         score posts and reads
├── xr-compliance.md        XBOX Requirements in the code
├── sdk-maintenance.md      the PlayFab SDK copy
├── manual-test-plan.md     tests to run by hand
└── glossary.md             XBOX, GDK and PlayFab terms
```

## Get started

| Page | Read it when you want to |
|---|---|
| [Build and run](building.md) | Open the project, play in the Editor, and build, register and run a PC player |
| [Console development](console.md) | Get access to the console SDK and Unity plug-ins, check GDK editions and see what differs on Series X\|S |
| [Configuration](configuration.md) | Set the PC sandbox, understand the sample's titles, or use your own XBOX and PlayFab titles |
| [Troubleshooting](troubleshooting.md) | Fix a build, sign-in or online play problem |
| [Known issues](known-issues.md) | Check the limits that we know about before you file a bug |

## Learn the code

| Page | Read it when you want to |
|---|---|
| [Walkthroughs](walkthroughs.md) | Follow each platform flow from the button press to the API call, with what you should see |
| [Architecture](architecture.md) | See how the game starts, where the code lives, how the rules reach online services, and which compile defines the code uses |
| [Platform defines](platform-defines.md) | Decide whether to use shared code, a runtime platform check or a platform-specific assembly |
| [PlayFab in NetRumble](playfab.md) | Find each PlayFab feature, its files and its SDK calls |
| [Platform services](platform-services.md) | Learn how the game uses XBOX sign-in, saves, privileges, achievements, presence, invitations and the life cycle |
| [Multiplayer](multiplayer.md) | Learn how lobbies, Party networks, match messages and chat work |
| [Matchmaking](matchmaking.md) | Learn how Quick Match uses PlayFab matchmaking tickets and a group lobby |
| [Leaderboards](leaderboards.md) | Learn how the game posts and reads scores |
| [XBOX Requirements](xr-compliance.md) | Find the PC and console code related to each requirement; this is a source map, not a certification result |

## Maintain the sample

These pages are for contributors.

| Page | Read it when you want to |
|---|---|
| [PlayFab SDK maintenance](sdk-maintenance.md) | Update the repository's copy of the PlayFab SDK, or understand the allocation gate |
| [Manual test plan](manual-test-plan.md) | Test a change by hand before a pull request |
| [Repository checks](../tools/repository-checks.md) | Run `tools/build.ps1` and understand each check |
| [Editorless build](../tools/unity-build/README.md) | Compile the project without the Unity Editor |
| [PC package](../tools/package/README.md) | Make a PC package of a release build |
| [Console overlay](../tools/console-overlay/README.md) | Understand which parts of an authorized console checkout differ from the shared project |
| [Release check](../tools/release-check/README.md) | Check a release build before you share it |
| [Allocation gate](../tools/alloc-gate/README.md) | Understand how the build finds garbage on hot paths |
| [IL scanner](../tools/ilscan/README.md) | Understand the library that the allocation gate uses |

## Reference

| Page | Read it when you want to |
|---|---|
| [Glossary](glossary.md) | Look up an XBOX, GDK or PlayFab term |

## External documentation

- [Microsoft Game Development Kit on GitHub](https://github.com/microsoft/GDK): releases and product details
- [Get started with the Microsoft Game Development Kit](https://learn.microsoft.com/en-us/gaming/gdk/docs/gdk-dev/get-started/get-started-home): GDK documentation on Microsoft Learn
- [Sandboxes overview](https://learn.microsoft.com/en-us/gaming/gdk/docs/services/fundamentals/sandboxes/live-setup-sandbox) and [PC Sandbox Switcher](https://learn.microsoft.com/en-us/gaming/gdk/docs/tools/tools-services/live-pc-sandbox-switcher): how sandboxes work and how to set one on a PC
- [PlayFab documentation](https://learn.microsoft.com/en-us/xbox/playfab/): PlayFab services on Microsoft Learn
- [PlayFab SDK for Unity](https://github.com/PlayFab/PlayFabSDK_Unity): the SDK that this sample uses
- [Unity's Microsoft GDK package](https://docs.unity3d.com/Packages/com.unity.microsoft.gdk@1.7/manual/index.html): the Unity package that NetRumble calls the GDK through
- [XBOX Developer Program](https://developer.microsoft.com/en-us/games/partner): how to bring your game to XBOX
- [Getting started with Unity on Microsoft Learn](https://learn.microsoft.com/en-us/gaming/gdk/docs/gdk-dev/pc-dev/tutorials/get-started-with-unity-pc/gdk-unity-end-to-end-guide?view=gdk-2610): which GDK packages are public and how to get Unity middleware access for console
