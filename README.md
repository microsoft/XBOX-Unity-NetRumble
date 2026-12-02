[![Latest release][badge-release]][link-release]
[![License: MIT][badge-license]][link-license]
[![Unity 6000.3][badge-unity]][link-unity]
[![Microsoft GDK supported][badge-gdk]][link-gdk]
[![PlayFab supported][badge-playfab]][link-playfab]
[![Visit our Blog][badge-blog]][link-blog]
[![Join us on Discord][badge-discord]][link-discord]
[![PRs welcome][badge-prs]][link-prs]
[![Join the XBOX Developer Program][badge-devprogram]][link-devprogram]

# XBOX Unity NetRumble

**A complete multiplayer XBOX game, built in Unity 6.**
NetRumble is a top-down space shooter.
Up to 4 players fight online, or one player fights up to 7 bots in Practice.
Fly your ship, dodge the asteroids, pick up weapons and power-ups, and score points against your friends or against bots.

Most platform samples show one API at a time.
NetRumble calls each Microsoft **GDK** and **PlayFab** service from the place where a shipping game calls it.
You can follow XBOX sign-in, saves, achievements, presence, invitations, PlayFab lobbies, matchmaking, Party networks, chat and leaderboards around a real game loop, and then play the result.
It is a working reference, **not a certified title**.

NetRumble for Unity is the Unity version of [XBOX Godot NetRumble](https://github.com/microsoft/XBOX-Godot-NetRumble).
Both games have the same rules and online flows, and they use the same XBOX and PlayFab titles.

The game's PlayFab code is in [`Assets/NetRumble/Adapters/PlayFab`](Assets/NetRumble/Adapters/PlayFab), with one folder for each feature.
Each feature keeps its PlayFab SDK calls in a calls file, such as [`LobbyCalls.cs`](Assets/NetRumble/Adapters/PlayFab/Lobby/LobbyCalls.cs), so you can find a call and reuse it in your game.
[PlayFab in NetRumble](docs/playfab.md) walks through each feature.

> [!IMPORTANT]
> **This is a source sample, not a shipping game.**
> NetRumble is MIT-licensed. The Microsoft GDK, PlayFab and the Unity packages need their own installs and license acceptance, as in other XBOX samples.
> There is no set update cadence for support or maintenance. We watch the repository, monitor issues, and improve the sample where it makes sense, but this is not a commercial release.
> We are excited to hear your feedback and to see community pull requests as we grow the sample together.
>
> **Every way to play needs the sample's sandbox and a test account.**
> Every build signs in an XBOX user before any play, also for Practice in the Editor.
> The sign-in and every online feature run against the title in the sandbox **XDKS.1**.
> That needs an XBOX publishing relationship and a test account from that sandbox.
> Without them you can still open the project, build it, run the repository checks and read the code.
> Join the [XBOX Developer Program](https://developer.microsoft.com/en-us/games/) to get access.

## What works where

Every platform feature of the sample, and where it runs.
This table says what the code is built to do. It is not a record of live test results. Service availability, title access and account policy still apply.
**XBOX on PC** means the Unity Editor or a PC player, signed in to a test account.
No build has an offline sign-in: every way to play needs a signed-in XBOX user and ready XBOX saves.

| Feature | XBOX on PC | XBOX Series X\|S |
|---|---|---|
| Practice against bots, also with no PlayFab connection | Yes | Yes |
| XBOX sign-in, then PlayFab sign-in with the XBOX account | Yes | Yes |
| XBOX saves | Yes | Yes |
| Privileges, achievements, presence and invitations | Yes | Yes |
| Host Match and Join Match: PlayFab lobbies and Party networks | Yes | Yes |
| Quick Match: PlayFab matchmaking | Yes | Yes |
| Voice and text chat | Subject to XBOX privacy | Subject to XBOX privacy |
| Leaderboards | Yes | Yes |

One PC is one XBOX player, because the sample uses the simplified user model of the GDK.
To play online with two players, use two PCs, or a PC and a console.

**Known issues:** some features have known limits.
For example, GDK 2610 in its default layout breaks the Editor's GDK setup and console builds.
Read [Known issues](docs/known-issues.md) before you file a bug.

## Requirements

- Windows 10 or 11, 64-bit.
- The [Microsoft GDK](https://github.com/microsoft/GDK/releases), edition 260400 (April 2026), the edition that the project builds with. For a console, you also need the console parts (GXDK). A GDK edition without a GRDK registry key, such as GDK 2610 in its default layout, breaks Unity's GDK Discovery package and console builds. Install GDK 2610 with its legacy layout instead. See [Troubleshooting](docs/troubleshooting.md#discovery-throws-a-null-reference-when-the-editor-opens).
- Unity Hub and **Unity 6000.3.25f1**, the version in [`ProjectSettings/ProjectVersion.txt`](ProjectSettings/ProjectVersion.txt), with Windows Build Support. The PC player uses Mono. Other versions can fail to build. See [Choose a Unity version](docs/building.md#choose-a-unity-version).
- Git, to clone the repository and to run the repository checks. The repository holds its own copy of the PlayFab SDK for Unity, so Unity needs no Git to get the SDK.
- PowerShell 7 and the .NET 8 SDK, to run the repository checks.
- To play, also Practice: a PC set to the sandbox `XDKS.1`, and a test account from that sandbox signed in to the Xbox app.
- For XBOX Series X|S: the GDK with its console parts, a devkit, and the Unity console modules from Unity's XBOX program. See [Console](docs/console.md).

## Quickstart

1. Clone the repository into a folder whose path has 75 characters or fewer, such as `C:\src\XBOX-Unity-NetRumble`.
2. In Unity Hub, choose **Add > Add project from disk**, and pick the repository root. Open it with Unity 6000.3.25f1. The first open fetches the packages and takes a few minutes.
3. Open a GDK command prompt as administrator (in the Start menu, under Microsoft GDK), and run `XblPCSandbox /set XDKS.1`.
4. Open the Xbox app, sign out, and sign in with your test account.
5. In Unity, open `Assets/NetRumble/Scenes/Start.unity` and press **Play**. The screen says "Press any key or button to continue".
6. Press any key. The game signs in your XBOX user and loads your XBOX saves, and then the main menu shows.
7. Choose **Practice**. Pick a ship, and press **Space**, or **X** on a gamepad, to get ready.

If something fails, see [Troubleshooting](docs/troubleshooting.md).
After the same sign-in, Host Match, Join Match, Quick Match and Leaderboards work in the Editor too.
[Build and run](docs/building.md) explains each step, the controls and the logs.

### Other run paths

- **PC player:** build a Windows player, register its folder with `wdapp register`, and start it from the Start menu. Then press any key or button to sign in. [Build and run](docs/building.md) gives the build commands, and [Why build a player?](docs/building.md#why-build-a-player) says when a player helps.
- **Console:** after the GDK and devkit setup, add the console packages to your copy and build from the console Editor. See [Console](docs/console.md).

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
  GamingRuntimeHost              starts and stops the Xbox Gaming Runtime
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

| Page | Contents |
|---|---|
| [Build and run](docs/building.md) | Open the project, play in the Editor, build a PC player and run it |
| [Configuration](docs/configuration.md) | The XBOX game configuration, the PlayFab settings, and how to use your own title |
| [Walkthroughs](docs/walkthroughs.md) | Step-by-step platform flows, with their source, expected results and failure paths |
| [Architecture](docs/architecture.md) | How the game starts, where the code lives, and how the rules reach online services |
| [PlayFab in NetRumble](docs/playfab.md) | Each PlayFab feature, its files and its SDK calls, and the settings asset |
| [Platform services](docs/platform-services.md) | Sign-in, saves, privileges, achievements, presence, invitations and the life cycle |
| [Multiplayer](docs/multiplayer.md) | Lobbies, Party networks, the match messages and chat |
| [Matchmaking](docs/matchmaking.md) | Quick Match, its tickets and its group lobby |
| [Leaderboards](docs/leaderboards.md) | Score posts and reads |
| [Console](docs/console.md) | Build and run on XBOX Series X\|S and XBOX One |
| [Platform defines](docs/platform-defines.md) | Which code compiles on PC and which on console |
| [XBOX Requirements](docs/xr-compliance.md) | Each XBOX Requirement that the code meets, and where |
| [PlayFab SDK maintenance](docs/sdk-maintenance.md) | Where the copy of the SDK comes from, how to update it, and the allocation gate |
| [Troubleshooting](docs/troubleshooting.md) | Symptoms, causes and fixes |
| [Known issues](docs/known-issues.md) | The limits that we know about |
| [Manual test plan](docs/manual-test-plan.md) | The checks to run by hand before a pull request |
| [Glossary](docs/glossary.md) | The XBOX, GDK and PlayFab terms of these pages |

## Repository layout

```text
Assets/NetRumble/                  the game
Assets/NetRumble/Adapters/PlayFab/ the PlayFab code, one folder for each feature
Assets/NetRumble/Tests/EditMode/   the unit tests
Assets/GameConfig/                 the XBOX game configuration and its shell images
Packages/manifest.json             the package versions
Packages/microsoft.playfab.sdk/     the copy of the PlayFab SDK for Unity
ProjectSettings/                   the Unity project settings
docs/                              these pages
tools/                             the repository checks, the Editorless build and the console overlay
```

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md).
Before you open a pull request, open the project in the Unity Editor and check that it compiles with no errors.
Then run the [repository checks](tools/repository-checks.md) with `pwsh -NoProfile -File tools/build.ps1`, and test your change by hand with the [manual test plan](docs/manual-test-plan.md).

- Security issues: [SECURITY.md](SECURITY.md)
- Getting help: [SUPPORT.md](SUPPORT.md)
- Expected conduct: [CODE_OF_CONDUCT.md](CODE_OF_CONDUCT.md)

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
[link-devprogram]: https://developer.microsoft.com/en-us/games/
