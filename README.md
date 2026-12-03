# XBOX Unity NetRumble

[![Latest release][badge-release]][link-release]
[![License: MIT][badge-license]][link-license]
[![Unity 6000.3][badge-unity]][link-unity]
[![Microsoft GDK supported][badge-gdk]][link-gdk]
[![PlayFab supported][badge-playfab]][link-playfab]
[![Visit our Blog][badge-blog]][link-blog]
[![Join us on Discord][badge-discord]][link-discord]
[![PRs welcome][badge-prs]][link-prs]
[![Join the XBOX Developer Program][badge-devprogram]][link-devprogram]

**A complete multiplayer game for XBOX on PC, built in Unity 6 with the Microsoft Game Development Kit (GDK) and PlayFab.**
NetRumble is a top-down space shooter.
Up to 4 players fight online, or one player fights up to 7 bots in Practice.
Fly your ship, dodge the asteroids, pick up weapons and power-ups, and score points against your friends or against bots.

> [!IMPORTANT]
> **This is a source-only sample, not a product.**
> NetRumble is MIT-licensed. The Microsoft GDK, PlayFab and the Unity packages need their own installs and license acceptance, as in other XBOX samples.
> There is no set update cadence for support or maintenance. We watch the repository, monitor issues, and improve the sample where it makes sense, but this is not a commercial release.
> We are excited to hear your feedback and to see community pull requests as we grow the sample together.
>
> **This guide covers XBOX on PC.** For guidance on XBOX Series X\|S or XBOX One, contact your Microsoft representative.
>
> **To play, you need a test account in the title's sandbox, even for Practice in the Editor.**
> If you already have access to `XDKS.1`, use the sample as configured. Otherwise, [configure your own XBOX and PlayFab titles](docs/configuration.md#use-your-own-title) and use a test account in your own sandbox.
> To get started with publishing, join the [XBOX Developer Program](https://developer.microsoft.com/en-us/games/partner). Enrollment is not a test account for `XDKS.1`.
> Without a test account you can still read the code, open and build the project, and run the repository checks.

## Quick start

| I want to… | Start here |
|---|---|
| Run the sample in the Unity Editor | [**Run the sample**](#run-the-sample) |
| Set up the PC sandbox and a test account | [**Set the sandbox**](docs/configuration.md#set-the-sandbox) |
| Build, register and run a PC player | [**Build and run**](docs/building.md) |
| Use my own XBOX and PlayFab titles | [**Use your own title**](docs/configuration.md#use-your-own-title) |
| Find the PlayFab calls to reuse in my game | [**PlayFab in NetRumble**](docs/playfab.md) |
| Fix a build or sign-in error | [**Troubleshooting**](docs/troubleshooting.md) |
| Browse all the docs | [**Documentation index**](docs/README.md) |

## Overview

Most platform samples show one API at a time.
NetRumble calls each GDK and PlayFab service from the place where a shipping game calls it.
You can follow XBOX sign-in, saves, achievements, presence, invitations, PlayFab lobbies, matchmaking, Party networks, chat and leaderboards around a real game loop, and then play the result.
It is a working reference, **not a certified title**.

NetRumble for Unity is the Unity version of [XBOX Godot NetRumble](https://github.com/microsoft/XBOX-Godot-NetRumble).
Both games have the same rules and online flows, and they use the same XBOX and PlayFab titles.

The game's PlayFab code is in [`Assets/NetRumble/Adapters/PlayFab`](Assets/NetRumble/Adapters/PlayFab), with one folder for each feature.
Each feature keeps its PlayFab SDK calls in a calls file, such as [`LobbyCalls.cs`](Assets/NetRumble/Adapters/PlayFab/Lobby/LobbyCalls.cs), so you can find a call and reuse it in your game.
[PlayFab in NetRumble](docs/playfab.md) walks through each feature.

## What works

These features work in the Unity Editor or a Windows player with an authorized test account.
The table describes what the code supports, not certification or live test results. Service availability, title access and account policy still apply.
No build has an offline sign-in: every play mode needs a signed-in XBOX user and ready XBOX saves.

| Feature | XBOX on PC |
|---|---|
| Practice against bots, even with no PlayFab connection | Yes |
| XBOX sign-in, then PlayFab sign-in with the XBOX account | Yes |
| XBOX saves | Yes |
| Privileges, achievements, presence and invitations | Yes |
| Host Match and Join Match: PlayFab lobbies and Party networks | Yes |
| Quick Match: PlayFab matchmaking | Yes |
| Voice and text chat | Subject to XBOX privacy |
| Leaderboards | Yes |

One PC is one XBOX player, because the sample uses the simplified user model of the GDK.
To play online with two players, use two PCs.

Read [Known issues](docs/known-issues.md) before filing a bug.

## Requirements

- Windows 10 or 11, 64-bit.
- The [Microsoft GDK](https://github.com/microsoft/GDK/releases), [edition 260400](Assets/Plugins/GDK/GdkEdition.json) (April 2026). If you also have GDK 2610 installed, see the [GDK Discovery compatibility note](docs/known-issues.md#gdk-discovery-fails-with-a-gdk-edition-that-has-no-grdk-key).
- Unity Hub and **Unity 6000.3.25f1**, the version in [`ProjectSettings/ProjectVersion.txt`](ProjectSettings/ProjectVersion.txt), with Windows Build Support. The PC player uses Mono. Other versions can fail to build. See [Choose a Unity version](docs/building.md#choose-a-unity-version).
- Git, to clone the repository and to run the repository checks. The repository holds its own copy of the PlayFab SDK for Unity, so Unity needs no Git to get the SDK.
- PowerShell 7 and the .NET 8 SDK, to run the repository checks.
- To play: a PC set to the title's sandbox and a test account from that sandbox signed in to the XBOX app.

## Run the sample

1. Clone the repository into a folder whose path has 75 characters or fewer, such as `C:\src\XBOX-Unity-NetRumble`.
2. In Unity Hub, choose **Add > Add project from disk**, and pick the repository root. Open it with Unity 6000.3.25f1. The first open fetches the packages and takes a few minutes.
3. In a GDK command prompt opened as administrator, [set the PC sandbox](docs/configuration.md#set-the-sandbox). For the unmodified sample and an authorized sample account, run `XblPCSandbox /set XDKS.1`. For your own title, use your sandbox ID instead.
4. Open the XBOX app, sign out, and sign in with your test account.
5. In Unity, open `Assets/NetRumble/Scenes/Start.unity` and press **Play**. The screen says "Press any key or button to continue".
6. Press any key. The game signs in your XBOX user and loads your XBOX saves, and then the main menu shows.
7. Choose **Practice**. Pick a ship, and press **Space**, or **X** on a gamepad, to get ready.

If something fails, see [Troubleshooting](docs/troubleshooting.md).
After the same sign-in, Host Match, Join Match, Quick Match and Leaderboards work in the Editor too.
[Build and run](docs/building.md) explains each step, the controls and the logs.

To run a PC player instead, build a Windows player, register its folder with `wdapp register`, and start it from the Start menu.
Then press any key or button to sign in.
[Build and run](docs/building.md) gives the build commands, and [Why build a player?](docs/building.md#why-build-a-player) says when a player helps.

## What this sample demonstrates

Use this as a quick source map.
For step-by-step flows and failure paths, see [Walkthroughs](docs/walkthroughs.md).

| Feature | Source | Guide |
|---|---|---|
| Startup and service wiring | [`StartupHook.cs`](Assets/NetRumble/Startup/StartupHook.cs), [`GameBootstrap.cs`](Assets/NetRumble/Startup/GameBootstrap.cs) | [Architecture](docs/architecture.md) |
| XBOX identity and title checks | [`XboxUsers.cs`](Assets/NetRumble/Adapters/Xbox/XboxUsers.cs), [`TitleCheck.cs`](Assets/NetRumble/Adapters/Xbox/TitleCheck.cs) | [Platform services](docs/platform-services.md) |
| PlayFab sign-in with the XBOX user | [`OnlineAccount.cs`](Assets/NetRumble/Adapters/PlayFab/OnlineAccount.cs), [`SignIn/`](Assets/NetRumble/Adapters/PlayFab/SignIn) | [Platform services](docs/platform-services.md) |
| XBOX saves | [`XboxGameSaves.cs`](Assets/NetRumble/Adapters/Xbox/XboxGameSaves.cs) | [Platform services](docs/platform-services.md) |
| Lobbies and Party transport | [`PlayFabLobbies.cs`](Assets/NetRumble/Adapters/PlayFab/PlayFabLobbies.cs), [`PlayFabPartyNetworks.cs`](Assets/NetRumble/Adapters/PlayFab/PlayFabPartyNetworks.cs) | [Multiplayer](docs/multiplayer.md) |
| Voice and text chat with privacy checks | [`PlayFabMatchChat.cs`](Assets/NetRumble/Adapters/PlayFab/PlayFabMatchChat.cs), [`Chat/`](Assets/NetRumble/Adapters/PlayFab/Chat), [`Privacy/`](Assets/NetRumble/Adapters/PlayFab/Privacy) | [Multiplayer](docs/multiplayer.md) |
| Quick Match tickets and flow | [`PlayFabMatchTickets.cs`](Assets/NetRumble/Adapters/PlayFab/PlayFabMatchTickets.cs), [`QuickMatchFlow.cs`](Assets/NetRumble/Core/Matchmaking/QuickMatchFlow.cs) | [Matchmaking](docs/matchmaking.md) |
| Leaderboards | [`PlayFabLeaderboards.cs`](Assets/NetRumble/Adapters/PlayFab/PlayFabLeaderboards.cs), [`Leaderboards/`](Assets/NetRumble/Adapters/PlayFab/Leaderboards) | [Leaderboards](docs/leaderboards.md) |
| Lifecycle (suspend, resume, quit) | [`GameLifecycle.cs`](Assets/NetRumble/Startup/GameLifecycle.cs), [`QuitDrain.cs`](Assets/NetRumble/Startup/QuitDrain.cs) | [Architecture](docs/architecture.md) |

## Architecture at a glance

```text
StartupHook → GameBootstrap      starts the game in any scene, then builds every part once
  GamingRuntimeHost              starts and stops the Gaming Runtime
  PlayFabRuntimeHost             starts the PlayFab adapter and pumps it once a frame
  OnlineAccount                  title check → XBOX user → PlayFab sign-in → saves
Screens                          the menus, the lobby, the match HUD and the dialogs
Core                             the match rules, the simulation and the network messages
Platform                         small interfaces that the rules use to reach online services
Adapters/Xbox, Adapters/PlayFab  adapters that implement those interfaces with Unity's GDK package and the PlayFab SDK
```

The game rules never call the GDK or PlayFab directly.
They use the interfaces in `Assets/NetRumble/Platform`, so the same match code runs online over Party and in Practice on one device.
The development code compiles only in the Editor and development builds.
[Architecture](docs/architecture.md) gives the details.

## Where are the PlayFab calls?

The PlayFab integration is in [`Assets/NetRumble/Adapters/PlayFab`](Assets/NetRumble/Adapters/PlayFab).
It uses only the public C# API of the PlayFab SDK, and its own code makes no garbage on its hot paths.
For Party, it uses the SDK's lower-level Party layer, `PartyCSharpSDK.SDK`.
For the feature map and file-by-file call locations, see [PlayFab in NetRumble](docs/playfab.md).

The XBOX services live separately in [`Assets/NetRumble/Adapters/Xbox`](Assets/NetRumble/Adapters/Xbox), over `Unity.XGamingRuntime` from Unity's GDK package.

## Documentation

The [documentation index](docs/README.md) has the full list of guides. Start with the task you want to do:

- **Run the game:** [Build and run](docs/building.md), [Configuration](docs/configuration.md) and [Troubleshooting](docs/troubleshooting.md).
- **Learn the code:** [Architecture](docs/architecture.md) shows where features live; [Walkthroughs](docs/walkthroughs.md) follows each flow from the player's action to the API call.
- **Contribute:** [Repository checks](tools/repository-checks.md) and the [Manual test plan](docs/manual-test-plan.md) explain how to check a change.

## Additional documentation

- [**Microsoft Game Development Kit**](https://github.com/microsoft/GDK): Microsoft GDK releases and product details
- [**Microsoft GDK documentation**](https://learn.microsoft.com/en-us/gaming/gdk/docs/gdk-dev/get-started/get-started-home): getting started with the GDK on Microsoft Learn
- [**PlayFab documentation**](https://learn.microsoft.com/en-us/xbox/playfab/): PlayFab services on Microsoft Learn
- [**PlayFab SDK for Unity**](https://github.com/PlayFab/PlayFabSDK_Unity): the SDK that this sample uses
- [**Unity's Microsoft GDK package**](https://docs.unity3d.com/Packages/com.unity.microsoft.gdk@1.7/manual/index.html): the Unity package that NetRumble calls the GDK through
- [**XBOX Godot NetRumble**](https://github.com/microsoft/XBOX-Godot-NetRumble) and [**XBOX MonoGame NetRumble**](https://github.com/microsoft/XBOX-MonoGame-NetRumble): the same game in other engines
- [**XBOX Developer Program**](https://developer.microsoft.com/en-us/games/partner): how to bring your game to XBOX

## Repository layout

```text
Assets/NetRumble/                  the game
Assets/NetRumble/Adapters/PlayFab/ the PlayFab code, one folder for each feature
Assets/NetRumble/Tests/EditMode/   the unit tests
Assets/GameConfig/                 the XBOX game configuration and its shell images
Packages/manifest.json             the package versions
Packages/microsoft.playfab.sdk/     the copy of the PlayFab SDK for Unity
ProjectSettings/                   the Unity project settings
docs/                              these pages, starting with docs/README.md
tools/                             the repository checks, the Editorless build and the packaging tools
```

## Support and contributing

- [**Report a bug**](https://github.com/microsoft/XBOX-Unity-NetRumble/issues/new?template=bug-report.yml): file a bug report with repro steps, your Unity version and your GDK edition
- [`SUPPORT.md`](SUPPORT.md): how to file issues and get help
- [`CONTRIBUTING.md`](CONTRIBUTING.md): the CLA, what makes a good change, and the checks before a pull request
- [`SECURITY.md`](SECURITY.md): security vulnerability reporting (MSRC; please do **not** file security issues on GitHub)
- [`CODE_OF_CONDUCT.md`](CODE_OF_CONDUCT.md): the Microsoft Open Source Code of Conduct

Before you open a pull request, open the project in the Unity Editor and check that it compiles with no errors.
Then run the [repository checks](tools/repository-checks.md) with `pwsh -NoProfile -File tools/build.ps1`, and test your change by hand with the [manual test plan](docs/manual-test-plan.md).

## Trademarks

This project may contain trademarks or logos for projects, products, or services.
Authorized use of Microsoft trademarks or logos is subject to and must follow [Microsoft's Trademark & Brand Guidelines](https://www.microsoft.com/en-us/legal/intellectualproperty/trademarks/usage/general).
Use of Microsoft trademarks or logos in modified versions of this project must not cause confusion or imply Microsoft sponsorship.
Any use of third-party trademarks or logos is subject to those third parties' policies.
[Third-party notices](THIRD-PARTY-NOTICES.md) lists the licenses of the code and content that the game uses.

[badge-release]: https://img.shields.io/github/v/release/microsoft/XBOX-Unity-NetRumble?label=release&color=107C10
[link-release]: https://github.com/microsoft/XBOX-Unity-NetRumble/releases
[badge-license]: https://img.shields.io/badge/license-MIT-107C10
[link-license]: LICENSE
[badge-unity]: https://img.shields.io/badge/Unity-6000.3-000000?logo=unity&logoColor=white
[link-unity]: docs/building.md#choose-a-unity-version
[badge-gdk]: https://img.shields.io/badge/Microsoft%20GDK-%E2%9C%93-107C10
[link-gdk]: https://github.com/microsoft/GDK/releases
[badge-playfab]: https://img.shields.io/badge/PlayFab-%E2%9C%93-107C10
[link-playfab]: docs/playfab.md
[badge-blog]: https://img.shields.io/badge/Visit%20our-Blog-FFA500?logo=rss&logoColor=white
[link-blog]: https://developer.microsoft.com/en-us/games/articles/
[badge-discord]: https://img.shields.io/badge/Join%20us%20on-Discord-7289DA?logo=discord&logoColor=white
[link-discord]: https://aka.ms/msftgamedevdiscord
[badge-prs]: https://img.shields.io/badge/PRs-welcome-d6336c
[link-prs]: CONTRIBUTING.md
[badge-devprogram]: https://img.shields.io/badge/XBOX%20Developer%20Program-0B5D0B?logo=xbox&logoColor=white
[link-devprogram]: https://developer.microsoft.com/en-us/games/partner
