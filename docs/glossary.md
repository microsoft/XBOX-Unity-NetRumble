# Glossary of GDK, PlayFab, XBOX and Unity terms

[Documentation index](README.md)

The other pages assume a Unity developer, not an XBOX developer.
This page defines each XBOX, Microsoft Game Development Kit (GDK) and PlayFab term that they use, in one or two lines, so you can read them without stopping to search.
It also defines the words that this sample gives its own meaning, such as **Practice**, **adapter** and **hot path**.

You do not need to read this page from start to end. Skim it once, then come back to it.

## Start here: the three products

| Term | Meaning |
|---|---|
| **Microsoft Game Development Kit (GDK)** | Microsoft's development kit for games on XBOX and Windows PCs. It gives sign-in, privileges, achievements, saves, presence and packaging. It is a separate download. It is not part of Unity. See [Get started with the Microsoft Game Development Kit](https://learn.microsoft.com/en-us/gaming/gdk/docs/gdk-dev/get-started/get-started-home). |
| **GDKX** | The Microsoft Game Development Kit with XBOX Extensions, the NDA SDK needed for console development. Unity's console Editor add-on and plug-ins require separate middleware access; see [Console development](console.md#who-can-build-for-console). |
| **GRDK** | The PC folder and registry key of the GDK's legacy layout. GDK Discovery reads the `GRDK` key of each installed edition, and fails with an edition that has none. See [GDK header and library directory structure](https://learn.microsoft.com/en-us/gaming/gdk/docs/gdk-dev/pc-dev/overviews/gdk-new-layout) and [Known issues](known-issues.md#gdk-discovery-fails-with-a-gdk-edition-that-has-no-grdk-key). |
| **`PCDev`** | A registry key that an installed GDK edition can have. Unity's GDK Discovery package accepts an edition that has it. GDK 2610 in its default, simplified layout has a `PCDev` key and no `GRDK` key. |
| **Gaming Runtime** | The part of the GDK that runs on the player's PC. The game starts it before any other GDK call, and every XBOX feature goes through it. In the sample, [`GamingRuntimeHost.cs`](../Assets/NetRumble/Adapters/Xbox/GamingRuntimeHost.cs) starts and stops it. |
| **XBOX services** | The online layer behind an XBOX account: gamertags, friends, privacy, achievements, presence, Multiplayer Activity and saves. The GDK is how a game talks to it. |
| **PlayFab** | Microsoft's hosted game backend. The sample uses it for lobbies, matchmaking, the Party network, chat and the leaderboard. It has its own accounts and its own titles. |
| **PlayFab SDK for Unity** | The C# package `microsoft.playfab.sdk` that calls PlayFab from Unity. The repository holds its own copy of it in [`Packages/microsoft.playfab.sdk`](../Packages/microsoft.playfab.sdk). See [SDK maintenance](sdk-maintenance.md). |
| **PlayFab adapter** | NetRumble's PlayFab code, in [`Assets/NetRumble/Adapters/PlayFab`](../Assets/NetRumble/Adapters/PlayFab). It is the glue between the game and the PlayFab SDK: sign-in, lobbies, matchmaking, Party, chat and leaderboards. Its own code makes no garbage on its hot paths. See [PlayFab](playfab.md). |
| **Unity's GDK packages** | `com.unity.microsoft.gdk` and `com.unity.microsoft.gdk.tools`. They give C# access to the GDK (the `Unity.XGamingRuntime` API), the GDK settings and the GDK build steps. [`Packages/manifest.json`](../Packages/manifest.json) pins them. |

## Certification and requirements

| Term | Meaning |
|---|---|
| **XBOX Requirement (XR)** | One of the rules that a game must meet before it ships on XBOX. Each has a number, such as XR-045. [XBOX Requirements](xr-compliance.md) maps each tested XR to the code that serves it. |
| **test case** | One check of an XR in the certification test, such as 001-01. One XR can have several test cases. |
| **certification** | Microsoft's review of a game against the XRs before release. |
| **UGC** | User-generated content: text that a player writes and other players can see, such as a chat message. The game checks typed text with the XBOX text check. |

## Accounts, identity and privacy

| Term | Meaning |
|---|---|
| **sandbox** | A closed copy of the XBOX services, so development never touches retail data. This sample's `.mgc` file names the sandbox **XDKS.1**. The PC's sandbox applies to the whole PC, and you need administrator rights to change it. See [Configuration](configuration.md). |
| **test account** | An XBOX account that Partner Center creates for one sandbox. It signs in only in that sandbox. Use it for the XBOX app on the PC. |
| **Microsoft account (MSA)** | The account a player signs in with. An XBOX account is a Microsoft account with XBOX services on it. |
| **XBOX user ID (XUID)** | The number that names an XBOX account. The game gives the XBOX user to PlayFab, and PlayFab finds the player's PlayFab account from it. |
| **gamertag** | The name that players see on the XBOX network. The game gives the gamertag to PlayFab as the display name. |
| **simplified user model** | The user model of a game whose `MicrosoftGame.config` has `AdvancedUserModel` set to `false`, as this sample's does. The game has one XBOX user: the user who started it. The game adds that user silently and never shows a user picker. |
| **advanced user model** | The other user model, where the game can add several users and show a picker. This sample does not use it. |
| **age group** | The account's age bracket, which the GDK reads at sign-in. The sample lets PlayFab create an account silently only for a teen or an adult ([`PlatformAgeGroup.cs`](../Assets/NetRumble/Platform/Identity/PlatformAgeGroup.cs)). |
| **privilege** | A permission that the XBOX services give an account, such as "may play online" or "may talk to others". A game must check it, not assume it. The sample checks it with `XUserCheckPrivilege` in [`XboxPrivileges.cs`](../Assets/NetRumble/Adapters/Xbox/XboxPrivileges.cs). |
| **mute and block** | Privacy choices of a player. The XBOX services decide who can talk to whom, and the game follows that decision for voice and text. |
| **PlayFab title** | One game in PlayFab. It has a short title ID, such as `17C9B6`, and holds the game's lobbies, queues, leaderboards and accounts. It is not the same as the XBOX title. |
| **PlayFab entity** | A PlayFab identity: an entity ID plus an entity type. A player has a **title player account** entity (`title_player_account`). Lobbies, Party and the leaderboard name players by it. |

## Multiplayer and communication

| Term | Meaning |
|---|---|
| **PlayFab Lobby** | The PlayFab service that lists a match and carries what a player needs to join it. Host Match, Join Friend, Lobby Code and the Quick Match group each use a lobby. |
| **lobby owner** | The member who can change the lobby's properties. In a hosted match, the host owns the lobby. |
| **search key** | One of PlayFab's reserved lobby properties, such as `string_key1`. PlayFab indexes only these, so a search can filter on them. The join code uses `string_key1` by default ([`LobbySettings.cs`](../Assets/NetRumble/Adapters/PlayFab/Lobby/LobbySettings.cs)). |
| **join code** | The short code that finds a lobby. The menu calls it **Lobby Code**. |
| **PlayFab Matchmaking** | PlayFab's service of queues and tickets. The game puts a ticket in a queue, and the service groups matching tickets into a match. |
| **queue** | A matchmaking setting on the PlayFab title: its name, the smallest and largest match, and its rules. Quick Match uses `unitynr_q`, which makes matches of 2 to 4 players ([`OnlinePlay.cs`](../Assets/NetRumble/Startup/OnlinePlay.cs)). |
| **ticket** | One matchmaking request. It names the queue and the players of a group, and it ends as matched, cancelled or failed. |
| **group** | Players who search together in Quick Match. They gather in a group lobby first. A full group of 4 starts a private match and makes no ticket. |
| **arranged lobby** | The lobby of a match that matchmaking made. Each player joins it on their own. |
| **PlayFab Party** | The PlayFab service that carries the game's messages, voice and text between players. |
| **Party network** | One group of connected players in Party. Each match has one network. |
| **Party descriptor** | The text that names a Party network. The host puts it in the lobby property `party_descriptor`, and a joining player reads it and connects. |
| **invitation ID** | The name of the invitation that lets a player into a Party network. |
| **chat control** | One player's voice and text end point in Party. A player needs one before chat can flow. |
| **captions** | Text of other players' speech, and speech of a player's typed text. The game turns them on with the option **Voice Chat Transcription**. |
| **host** | The player whose device runs the match. The host runs the full match rules and sends the state to the others. |
| **peer** | One player's device in a match. A client peer shows the state that the host sends. |
| **protocol version** | The number of the game's network messages. A lobby of another version is refused before its network connects. |
| **Multiplayer Activity** | The XBOX record of what a player plays and whether others can join. Friends see it, and the XBOX system uses it for invitations. |
| **join restriction** | Who may join through Multiplayer Activity: anyone who follows the player, or only invited players. |
| **invitation** | A message from one player that asks a friend to join. On PC, Windows can start the game for it through protocol activation. |
| **protocol activation** | Starting or waking the game through a URI. The `MultiplayerProtocol` entry of `MicrosoftGame.config` turns it on for invitations on PC. |
| **rich presence** | The short text that friends see, such as "Playing a Game". The game picks one of the strings that Partner Center holds. |
| **recent players** | The XBOX list of players that a player met in a match. |
| **leaderboard** | A ranked list on the PlayFab title. The sample uses one board for each XBOX sandbox, for example `GlobalScore_XDKS_1`. |

## Saves

| Term | Meaning |
|---|---|
| **Connected Storage** | The XBOX save service. The game writes files, and the XBOX services keep them in the cloud for the player. |
| **XGameSave** | The GDK save API. The sample uses `XGameSaveFiles`, which gives a folder of normal files for the user ([`XboxGameSaves.cs`](../Assets/NetRumble/Adapters/Xbox/XboxGameSaves.cs)). |
| **save folder** | The folder that holds the player's saves. NetRumble for Unity uses the subfolder `NetRumbleUnity`. |
| **ready saves** | The saves of a signed-in player after they load and pass their checks. The game starts play only for a player with ready saves. |

## Packaging and identity

| Term | Meaning |
|---|---|
| **`MicrosoftGame.config`** | The GDK file that names the game: its identity, title ID, Store ID, MSA app ID, sandbox and user model. The Gaming Runtime reads it when the game starts. See [MicrosoftGame.config](https://learn.microsoft.com/en-us/gaming/gdk/docs/features/common/game-config/microsoftgameconfig-overview). |
| **`.mgc` file** | How Unity's GDK package keeps `MicrosoftGame.config` in the project. The sample's file is [`Assets/GameConfig/MicrosoftGameConfig.mgc`](../Assets/GameConfig/MicrosoftGameConfig.mgc). Each GDK build writes it next to the game as `MicrosoftGame.config`. |
| **Title ID** | The XBOX identifier of the game: 8 hexadecimal digits, such as `62EFE1CD`. It is not the PlayFab title ID. |
| **SCID** | Service configuration ID: the identifier of the title's XBOX service settings. |
| **MSA app ID** | The identifier of the title's Microsoft account app. It goes with the title ID at sign-in. |
| **Store ID** | The Microsoft Store identifier of the product. |
| **package identity** | The name and publisher that Windows knows the game by. Partner Center gives them. |
| **Partner Center** | Where you create the product, its identifiers, its achievements, its presence strings, its test accounts and its sandbox. |
| **achievement** | A goal that the XBOX services show and that gives gamerscore. The sample has ten, with the IDs `1` to `10` ([`AchievementId.cs`](../Assets/NetRumble/Game/Profile/AchievementId.cs)). |
| **gamerscore** | The points that achievements give. Partner Center sets the points of each achievement. |
| **HRESULT** | A 32-bit Windows result code. GDK and PlayFab calls return them, so failures show as hexadecimal values. |

## GDK command-line tools

These come with the GDK, in its `bin` folder.

| Tool | What it does |
|---|---|
| **`XblPCSandbox.exe`** | Shows or sets the PC's sandbox. Run it as administrator to set it. See [PC Sandbox Switcher](https://learn.microsoft.com/en-us/gaming/gdk/docs/tools/tools-services/live-pc-sandbox-switcher). |
| **`makepkg`** | Makes a package from a build. See [makepkg](https://learn.microsoft.com/en-us/gaming/gdk/docs/features/common/packaging/deployment/makepkg). |

## Unity and this repository

| Term | Meaning |
|---|---|
| **GDK settings** | The asset [`Assets/GDKSettings.asset`](../Assets/GDKSettings.asset). It says which platforms build with the GDK and which `.mgc` each uses. Edit it in **Project Settings > Microsoft GDK**. |
| **Build for Microsoft GDK** | The switch in the GDK settings that makes Unity build with the GDK. It adds the `MICROSOFT_GDK_SUPPORT` define. See [Compile defines](architecture.md#compile-defines). |
| **scripting define** | A name that turns code on or off at compile time, such as `MICROSOFT_GDK_SUPPORT` or `DEVELOPMENT_BUILD`. |
| **Build Profiles** | Unity's window for builds: **File > Build Profiles**. You pick the Windows profile there. See [Build and run](building.md). |
| **development build** | A build with **Development Build** on. It has the development command-line options, such as `--practice`, and more logs. A release build has none of them, because the development assemblies compile only in the Editor and in development builds. |
| **IL2CPP** | Unity's scripting back end that turns C# into C++ and then into native code. NetRumble uses it for XBOX Series X\|S and Windows release builds. |
| **Mono** | Unity's other scripting back end, which runs C# with a just-in-time compiler. The PC player uses it. |
| **assembly definition (`.asmdef`)** | A Unity file that makes a folder its own assembly and lists what it may reference. The sample uses them to keep game rules away from services. See [Architecture](architecture.md). |
| **PlayFab settings asset** | The settings asset of the PlayFab adapter ([`KitSettings.cs`](../Assets/NetRumble/Adapters/PlayFab/Runtime/KitSettings.cs)), in `Assets/NetRumble/Adapters/PlayFab/Resources/NetRumble`. It holds the PlayFab title ID, the features and the pool sizes. See [Configuration](configuration.md). |
| **build check** | The NetRumble step that checks the configuration before a build, and stops the build when something is wrong ([`ConfigurationBuildCheck.cs`](../Assets/NetRumble/Editor/Build/ConfigurationBuildCheck.cs)). |
| **repository checks** | The static checks that [`tools/build.ps1`](../tools/build.ps1) runs before a pull request. See [Repository checks](../tools/repository-checks.md). |
| **Practice** | The play mode against bots on one device, with no network. The lobby has room for the local player and up to seven bots. It never posts a score. Like every play mode, it needs a signed-in XBOX user with ready saves. |
| **Quick Match** | The play mode that uses PlayFab Matchmaking to find other players. The menu calls it **Matchmaking**. |
| **Host Match** | The play mode where the player makes a lobby and others join it. |
| **play gate** | The code that starts every play mode ([`PlayGate.cs`](../Assets/NetRumble/Startup/PlayGate.cs)). It starts a mode only for a player with ready saves. |
| **interface (seam)** | A small C# interface in [`Assets/NetRumble/Platform`](../Assets/NetRumble/Platform) that names one online job, such as saves or presence. Game rules call only these interfaces. |
| **adapter** | A thin class that does an interface's job with one service: XBOX or PlayFab. The adapters live in [`Assets/NetRumble/Adapters`](../Assets/NetRumble/Adapters). |
| **pump** | A call, once a frame, that lets a service do its work and deliver its results. The game pumps the Gaming Runtime and the PlayFab adapter from its frame loop. |
| **hot path** | Code that runs every frame or for every message. It must make no garbage, because garbage makes the garbage collector pause the game. |
| **`[HotPath]` attribute** | The PlayFab adapter's marker for a hot-path method ([`HotPathAttribute.cs`](../Assets/NetRumble/Adapters/PlayFab/Runtime/HotPathAttribute.cs)). The static allocation gate checks each marked method. |
| **garbage** | Memory that code allocates on the managed heap and drops. The garbage collector must clean it up, and that can cause a hitch. |
| **static allocation gate** | A check in [`tools/build.ps1`](../tools/build.ps1) that reads the compiled code of each `[HotPath]` method and fails when it can reach garbage that its allow list does not permit. See [SDK maintenance](sdk-maintenance.md). |
| **SDK call** | A call from a hot path into the PlayFab SDK's C# code. The allocation gate lists each one, and it does not fail it. |
| **Godot NetRumble** | The sibling sample: the same game written with Godot. NetRumble for Unity follows its design. |
| **MonoGame NetRumble** | Another sibling sample: the same game written with MonoGame. |
