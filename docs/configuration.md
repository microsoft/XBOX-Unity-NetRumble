# Configuration: GDK, PlayFab and sandbox setup

[Documentation index](README.md)

NetRumble connects to XBOX services through the Microsoft Game Development Kit (GDK) and uses PlayFab for online play.
Unity NetRumble ships with its own XBOX and PlayFab titles. The PC sandbox selects the XBOX services environment. This guide maps the title IDs and settings to their files and shows how to verify them in the Editor.

**Already have a test account in `XDKS.1`?** Follow the [quick path for the sample titles](#quick-path-for-the-sample-titles).
**No access to that sandbox?** Follow [Use your own title](#use-your-own-title) to configure your XBOX title, PlayFab title and test accounts in your own sandbox. The [XBOX Developer Program](https://developer.microsoft.com/en-us/games/partner) is the starting point for publishing, not a way to sign in to the sample's sandbox.

For the build steps, see [Build and run](building.md).
For how the code reads these settings, see [Architecture](architecture.md) and [PlayFab in NetRumble](playfab.md).

On this page:

- [Quick path for the sample titles](#quick-path-for-the-sample-titles)
- [Requirements](#requirements)
- [Before you start](#before-you-start)
- [What you change for your own title](#what-you-change-for-your-own-title)
- [The game configuration](#the-game-configuration)
- [The GDK settings](#the-gdk-settings)
- [The PlayFab settings asset](#the-playfab-settings-asset)
- [PlayFab title settings](#playfab-title-settings)
- [Lobby search properties](#lobby-search-properties)
- [Partner Center settings](#partner-center-settings)
- [Use your own title](#use-your-own-title)
- [How the Editor catches mistakes](#how-the-editor-catches-mistakes)
- [Configuration checklist](#configuration-checklist)
- [Set the sandbox](#set-the-sandbox)

## Quick path for the sample titles

If you only want to run this repository as it is:

1. Install Unity, the GDK and Git ([Requirements](#requirements)).
2. Set the sandbox of the PC to `XDKS.1` ([Set the sandbox](#set-the-sandbox)).
3. Sign in to the XBOX app with a test account of `XDKS.1`.
4. Open the project, press **Play**, and press any key.

You need a test account of the sample's sandbox for step 3.
Every build signs in an XBOX user before any play, so Practice needs it too ([What works without the full set](#what-works-without-the-full-set)).

## Requirements

- Windows 10 or 11, 64-bit.
- The Unity Editor that [`ProjectSettings/ProjectVersion.txt`](../ProjectSettings/ProjectVersion.txt) names: 6000.3.25f1, with Windows Build Support.
  A PC player uses Mono by default. Add Windows Build Support (IL2CPP) and the Visual Studio C++ tools only for an IL2CPP player.
- The [GDK edition pinned by the project](../Assets/Plugins/GDK/GdkEdition.json): 260400 (April 2026). If you also have GDK 2610 installed, see the [GDK Discovery compatibility note](known-issues.md#gdk-discovery-fails-with-a-gdk-edition-that-has-no-grdk-key).
- Git on the PATH, to clone the repository.
- Unity Hub, running and signed in, for a build from the command line. The Editor takes its license from it.

[`Packages/manifest.json`](../Packages/manifest.json) pins each package, such as Unity's GDK packages: `com.unity.microsoft.gdk`, `com.unity.microsoft.gdk.tools` and `com.unity.microsoft.gdk.discovery`.
The manifest does not name the PlayFab SDK for Unity (`microsoft.playfab.sdk`), because the repository holds its own copy in [`Packages/microsoft.playfab.sdk`](../Packages/microsoft.playfab.sdk).
[Build and run](building.md#open-the-project) gives the first steps after a clone.

## Before you start

Online play needs three setups outside this repository:

1. The GDK on the PC, for the Gaming Runtime, the GDK tools and XBOX sign-in: [Microsoft GDK releases](https://github.com/microsoft/GDK/releases).
2. A PlayFab title, for lobbies, matchmaking, Party, chat and the leaderboard: [PlayFab Game Manager](https://learn.microsoft.com/en-us/xbox/playfab/live-service-management/gamemanager/quickstart).
3. An XBOX title and its sandbox in Partner Center, for sign-in, saves, achievements, presence and invitations: join the [XBOX Developer Program](https://developer.microsoft.com/en-us/games/partner).

The project holds only the PlayFab **title ID**.
Never put a PlayFab secret key in the repository.
The settings asset has no field for one ([`KitSettings.cs`](../Assets/NetRumble/Adapters/PlayFab/Runtime/KitSettings.cs)).

### What works without the full set

| What you have | What works |
|---|---|
| Unity and the GDK, no test account | You can open, build and check the project. You cannot play: the sign-in needs an XBOX user. |
| Plus a PC in `XDKS.1` and a test account of that sandbox | The full flow with the sample's titles: sign-in, saves, Practice, achievements, presence, online play and the leaderboard. |
| Your own titles, set up as this page says | The full flow with your titles. |

No build has an offline sign-in, and no start-up argument skips the XBOX sign-in ([`SignInServices.cs`](../Assets/NetRumble/Startup/SignInServices.cs)).
So in every build, every play mode needs a signed-in XBOX player whose saves have loaded.
Practice, the match history and the options need only that player and the saves, so they work when PlayFab cannot be reached.
Online play needs PlayFab.

## What you change for your own title

Three files hold every identifier of the game:

| File | What it holds | Where you edit it |
|---|---|---|
| [`Assets/GameConfig/MicrosoftGameConfig.mgc`](../Assets/GameConfig/MicrosoftGameConfig.mgc) | The XBOX identity: title ID, SCID, Store ID, MSA app ID, sandbox, package identity and user model | The Inspector of the asset, or **Project Settings > Microsoft GDK** |
| [`Assets/GDKSettings.asset`](../Assets/GDKSettings.asset) | Which platforms build for the GDK, and which game configuration each one uses | **Project Settings > Microsoft GDK** |
| [`PlayFabAdapterSettings.asset`](../Assets/NetRumble/Adapters/PlayFab/Resources/NetRumble/PlayFabAdapterSettings.asset) | The PlayFab title ID and the features of the PlayFab adapter | The Inspector of the asset |

The names of the matchmaking queue, the leaderboard, the save folder, the achievements and the presence strings are in code.
If your titles use other names, change them where the sections below point.

## The game configuration

[`MicrosoftGameConfig.mgc`](../Assets/GameConfig/MicrosoftGameConfig.mgc) is the game's `MicrosoftGame.config`.
Unity's GDK tools keep it as an asset with the `.mgc` extension.
Each GDK build writes it next to the game's `.exe` as `MicrosoftGame.config`.
The Gaming Runtime reads it when the game starts, so it decides which title the game is.

| Field | Sample value | What it means |
|---|---|---|
| `Identity` `Name` | `41336MicrosoftATG.UnityNetRumble` | The package identity from Partner Center. |
| `Identity` `Publisher` | `CN=A4954634-DF4B-47C7-AB70-D3215D246AF1` | The publisher of that identity. |
| `Identity` `Version` | `1.0.0.0` | The package version: four numbers, and the last one is 0. |
| `StoreId` | `9MW5FD4TJCZD` | The Store ID of the product. |
| `MSAAppId` | `000000004DA76708` | The Microsoft account app ID of the title. |
| `TitleId` | `62EFE1CD` | The XBOX title ID: 8 hexadecimal digits. |
| `Scid` (extended attribute) | `00000000-0000-0000-0000-000062efe1cd` | The service configuration ID. Saves use it to find the title's storage. |
| `SandboxIds` (extended attribute) | `XDKS.1` | The sandboxes of the title, with commas between them. |
| `AdvancedUserModel` | `false` | The simplified user model. |
| `ShellVisuals` | `NetRumble for Unity`, `Xbox ATG`, and the images in the same folder | The game name, publisher and images shown by Windows and the console. `PublisherDisplayName` must match the publisher display name in Partner Center. |

The images are the default shell visuals of Unity's GDK tools. They are placeholders: replace them for your own game.

### The simplified user model

`AdvancedUserModel` is `false`, so the game uses the simplified user model.
The game has one XBOX user: the user of the XBOX app.
It adds that user with no account picker ([`XboxUsers.cs`](../Assets/NetRumble/Adapters/Xbox/XboxUsers.cs)).
This model needs `configVersion="1"` on the `Game` element, a `TitleId` and an `MSAAppId`.

When no user is signed in to the XBOX app, or the account needs attention, the system can close the game.
It does so before the game can show an error.
[Troubleshooting](troubleshooting.md#the-game-closes-right-after-sign-in-with-no-error) gives the fix.

One process has one user, so two copies of the game on one PC cannot sign in as two XBOX players.
To test two players, use separate devices and accounts in the same sandbox. A Windows player and an [XBOX Series X|S player](console.md) can join the same match.

### `MultiplayerProtocol`

The `DesktopRegistration` element sets `MultiplayerProtocol` to `true` for `XBOX-Unity-NetRumble.exe`.
On a PC, this lets Windows start the game when the player accepts an invitation, and pass the invitation to it.
The name must match the `.exe` that Unity builds.
Unity names the `.exe` after the **Product Name** in **Project Settings > Player**.
If you change the product name, change this value too. The release build refuses a mismatch.

### The importer's copy in the `.meta` file

Unity's GDK tools keep a copy of the identifiers in `MicrosoftGameConfig.mgc.meta`.
The Inspector of the asset edits that copy, and its **Apply** button writes the copy into the `.mgc` file.
An edit of the `.mgc` in a text editor, or through a script, does not update the copy.
Then a later **Apply** can write the old values back, and an empty value in the copy can clear a value in the file.

So follow these rules:

- Edit the identifiers in the Inspector of the asset, or in **Project Settings > Microsoft GDK**, then press **Apply**.
- Never edit the `.meta` file by hand.
- If you edit the `.mgc` file in another way, check the diff of the `.meta` file before you commit.

The [build check](#the-build-check) compares the copy with the file and stops the build when they differ.

### How the game reads the configuration

[`GameConfig.cs`](../Assets/NetRumble/Adapters/Xbox/GameConfig.cs) holds the title ID, the SCID and the sandboxes.
[`GameConfigFile.cs`](../Assets/NetRumble/Adapters/Xbox/GameConfigFile.cs) reads the file, with the same rules as the build check.
In the Editor, the game reads the configuration that the GDK tools give to Play Mode.
A player reads `MicrosoftGame.config` next to the game.

Before the first XBOX call of a sign-in, [`TitleCheck.cs`](../Assets/NetRumble/Adapters/Xbox/TitleCheck.cs) compares the running title with the configuration.
In the Editor and in development builds, it also checks that the device is in one of the configuration's sandboxes.
A mismatch stops the sign-in with a message, before the platform can close the game.

## The GDK settings

[`GDKSettings.asset`](../Assets/GDKSettings.asset) configures two targets:

| Setting | Windows | XBOX Series X\|S |
|---|---|---|
| Build for Microsoft GDK | On | On |
| Game configuration | `Assets/GameConfig/MicrosoftGameConfig.mgc` | Same file |
| Shell Visuals Mode | Copy Only | Disabled |
| Create package | Off | Off |
| Sideload package | Off | Off |

**Build for Microsoft GDK** makes Unity's GDK tools add the `MICROSOFT_GDK_SUPPORT` define, because **Create scripting define** is on.
The game's XBOX code compiles only with that define ([Platform defines](platform-defines.md)). The Series X|S settings do not install the SDK or enable a console build by themselves; see [console prerequisites](console.md#who-can-build-for-console).

Create package and Sideload package are off, so a PC build is a loose folder, not an installed package.
To run it with its identity, register the folder ([Register the PC player](building.md#register-the-pc-player)).

**Shell Visuals Mode** Copy Only makes the build copy `Resources.pri` and the shell images from `Assets/GameConfig` next to the game.
`wdapp register` needs them.
`Resources.pri` indexes the images and the resource files in `Assets/GameConfig` and its `en-US` folder.
When you replace an image, keep its name.

The asset also has **Create GDK platform settings** on.
So each GDK player build writes `Assets/GDKSettings.cs`, a script with the title ID and the SCID.
Git ignores that file. Delete it and its `.meta` file after the build ([Troubleshooting](troubleshooting.md#a-new-assetsgdksettingscs-file-appears)).

## The PlayFab settings asset

The game's PlayFab adapter reads its settings from one `KitSettings` asset ([`KitSettings.cs`](../Assets/NetRumble/Adapters/PlayFab/Runtime/KitSettings.cs)).
The game loads it from the `Resources` path `NetRumble/PlayFabAdapterSettings`.
So the asset is [`Assets/NetRumble/Adapters/PlayFab/Resources/NetRumble/PlayFabAdapterSettings.asset`](../Assets/NetRumble/Adapters/PlayFab/Resources/NetRumble/PlayFabAdapterSettings.asset).
[`PlayFabRuntimeHost.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabRuntimeHost.cs) loads it.
Select the asset to edit it in the Inspector.
To make a new one, use **Assets > Create > The PlayFab adapter > Settings**.

| Field | Sample value | What it means |
|---|---|---|
| Title Id | `17C9B6` | Your PlayFab title ID: 1 to 63 ASCII letters and digits. Never a secret key. |
| Log Level | Warning | How much the adapter writes to the log: Off, Error, Warning, Info or Verbose. |
| Enabled Features | See the next table | Which features the adapter may start. |
| Operation Capacity | 32 | The size of the pool of operations. |
| Listener Capacity | 8 | The size of the pool of event listeners. |
| Log Message Capacity | 64 | The size of the pool of log messages. |
| Diagnostics | None | Extra diagnostics. They allocate memory, so keep them off for play. |

The adapter checks the values once, when it starts (`KitSettings.TryCreateConfiguration`).
A missing asset, or a value that is not valid, stops the adapter, and online play is then unavailable.
The build check runs the same test before a GDK build.

The sample turns on these features ([`KitFeatures.cs`](../Assets/NetRumble/Adapters/PlayFab/Runtime/KitFeatures.cs)):

| Feature | On | What it is for |
|---|---|---|
| XBOX sign-in | Yes | The player signs in to PlayFab with the XBOX user. It is the only PlayFab sign-in of the adapter. |
| Lobby | Yes | Host Match, Join Friend, Lobby Code and the Quick Match group. |
| Matchmaking | Yes | Quick Match. |
| Party network | Yes | The network of a match. |
| Party chat | Yes | Voice and text chat. |
| Party accessibility | Yes | Captions and text-to-speech. |
| Leaderboards | Yes | The global score board. |
| Game Save | No | The game keeps its saves with the XBOX save API, not PlayFab Game Save. |
| Player data | No | The game does not use it. |

The adapter makes its pools once, when it starts, so its hot paths make no garbage.
A feature that is off refuses to start, and its calls return an error.

## PlayFab title settings

Set these on the PlayFab title in [Game Manager](https://learn.microsoft.com/en-us/xbox/playfab/live-service-management/gamemanager/quickstart).

| Setting | Where in Game Manager | Value |
|---|---|---|
| The XBOX add-on | **Add-ons** | Installed for your Partner Center product, with your XBOX title ID |
| Lobby | **Multiplayer > Lobby** | On |
| Party | **Multiplayer > Party** | On |
| Matchmaking queue | **Multiplayer > Matchmaking** | [The queue](#the-matchmaking-queue) |
| Leaderboard | **Leaderboards** | [The leaderboard](#the-leaderboard) |
| Client API access | **Title settings > API Features** | `UpdateLeaderboardEntries` allowed |

### Accounts

XBOX sign-in creates the PlayFab account the first time a player signs in.
The game lets PlayFab create an account only for a teen or an adult ([`AccountCreation.cs`](../Assets/NetRumble/Adapters/PlayFab/SignIn/AccountCreation.cs)).
A child, or a user whose age group the game cannot read, signs in only to an account that exists.
When that player has no account, Practice still works, but online play says "Online play is unavailable."

### The matchmaking queue

[`OnlinePlay.cs`](../Assets/NetRumble/Startup/OnlinePlay.cs) names the queues.
Quick Match uses `unitynr_q` in every build:

```json
{
  "Name": "unitynr_q",
  "MinMatchSize": 2,
  "MaxMatchSize": 4,
  "ServerAllocationEnabled": false,
  "Rules": []
}
```

The queue has no rules, no teams and no servers. The match runs on a Party network between the players.
A ticket searches for at most 600 seconds.
A group of four is already a full match, so it starts a private match and makes no ticket.

A second queue, `unitynr_q4`, needs exactly 4 players and is otherwise the same.
The game never chooses it. It is for tests of four players, so leave it out of your own title unless you run those tests.

When the game has no queue, Quick Match says "Matchmaking is unavailable: no matchmaking queue is configured."
See [Matchmaking](matchmaking.md) and [PlayFab matchmaking queues](https://learn.microsoft.com/en-us/xbox/playfab/multiplayer/matchmaking/config-queues).

### The leaderboard

The game uses one board for each XBOX sandbox. [`ScoreBoardNames.cs`](../Assets/NetRumble/Adapters/PlayFab/ScoreBoardNames.cs) makes its name from the sandbox ID of the device: `GlobalScore_`, then the sandbox ID with each character that is not a letter or a digit changed to `_` ([The board name](leaderboards.md#the-board-name)).
Create a board for each sandbox where the game runs. The unmodified sample needs `GlobalScore_XDKS_1`, `GlobalScore_CERT` and `GlobalScore_RETAIL`.
Give each board these settings:

| Setting | Value |
|---|---|
| Name | `GlobalScore_` and the sandbox ID, for example `GlobalScore_XDKS_1` |
| Source | Standalone. No statistic feeds it. |
| Entity type | `title_player_account` |
| Columns | One column, `Score` |
| Sort | Descending |
| Reset | Manual |
| Size | 1000 rows |

The game reads the top 10 rows, best first, at most once every 30 seconds.
Only a finished online match posts a score. Practice never posts one.
The board keeps the last score written, so the game posts a score only when it beats the player's best ([`PlayFabScorePosts.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabScorePosts.cs)).

The game writes with the client call `UpdateLeaderboardEntries`, so allow it in **Title settings > API Features**.
Otherwise the call fails with `0x89235472`, and the adapter reports `ClientAccessDenied`.
See [Leaderboards](leaderboards.md) and [PlayFab Leaderboards](https://learn.microsoft.com/en-us/xbox/playfab/community/leaderboards/).

### Party and chat

The Party network and chat need no setting beyond **Party** on ([PlayFab Party](https://learn.microsoft.com/en-us/xbox/playfab/multiplayer/networking/)).
Captions are an option: **Options > Accessibility > Voice Chat Transcription** has the values **Platform Default**, **On** and **Off** ([`OptionsRows.cs`](../Assets/NetRumble/Screens/Options/OptionsRows.cs)).
The default is **Platform Default**. The game cannot read the platform's setting, so that value turns captions on ([`ProfileDefaults.cs`](../Assets/NetRumble/Core/Types/ProfileDefaults.cs)).

## Lobby search properties

PlayFab indexes only its reserved search keys, so the game puts each search property in one of them ([PlayFab Lobby](https://learn.microsoft.com/en-us/xbox/playfab/multiplayer/lobby/)).
[`LobbySearch.cs`](../Assets/NetRumble/Core/Net/LobbySearch.cs) defines them. They need no setting on the title.

| Key | What it holds |
|---|---|
| `string_key1` | The join code, so that Lobby Code can find the lobby. |
| `string_key2` | The game mode, `DEATHMATCH`. |
| `string_key3` | The protocol version, so that two builds that cannot play together refuse early. |
| `string_key4` | The kind of a Quick Match lobby: `matchmaking_staging`, `arranged` or `private_group`. A hosted match has no kind. |
| `string_key5` | The game ID, `netrumble-unity`, so that the game skips the lobbies of other games on the same PlayFab title. |
| `string_key6` | The build ID, for the log of a refusal. |

[`NetProtocol.cs`](../Assets/NetRumble/Core/Net/NetProtocol.cs) holds the game ID and the protocol version.
The lobby property `party_descriptor` holds the descriptor of the match's Party network, so that a new member can connect to it.
A lobby has room for 4 players, and the owner moves to another member when the owner leaves.
The game checks each lobby before its network connects. A lobby of another game or another version shows a message and never connects.

## Partner Center settings

These settings belong to the XBOX title in Partner Center.
They must match the IDs in the code, or the calls fail.
[XBOX services configuration IDs](https://learn.microsoft.com/en-us/gaming/gdk/docs/services/fundamentals/portal-config/live-service-config-ids-mp) explains the title's IDs and where Partner Center shows them.

### Achievements

[`AchievementId.cs`](../Assets/NetRumble/Game/Profile/AchievementId.cs) names the ten achievements by their IDs, `1` to `10`.
The game reports progress through the XBOX achievements manager ([`AchievementReports.cs`](../Assets/NetRumble/Adapters/Xbox/AchievementReports.cs)).

| ID | Name | Gamerscore | Unlocks when the player |
|---|---|---|---|
| 1 | Shakedown Cruise | 25 | Finishes a match |
| 2 | Space Debris | 25 | Gets destroyed |
| 3 | First Blood | 25 | Destroys an enemy ship |
| 4 | Rumble Champion | 100 | Wins a match with 2 or more players. Bots count. |
| 5 | Untouchable | 150 | Wins a match without being destroyed |
| 6 | Arms Dealer | 125 | Fires each weapon type |
| 7 | Fully Buffed | 100 | Collects each buff type |
| 8 | Rock Breaker | 100 | Destroys 250 asteroids |
| 9 | Full House | 150 | Finishes a match in each mode with 3 or more human players |
| 10 | Centurion | 200 | Destroys 100 enemy ships |

The total is 1000 gamerscore.
Publish the achievements to your sandbox. Otherwise the player's list is empty, and every report fails.
See [Platform services](platform-services.md).

### Rich presence

[`XboxPresence.cs`](../Assets/NetRumble/Adapters/Xbox/XboxPresence.cs) sets one of three rich presence strings.
Create them in Partner Center with these IDs.

| ID | Text | When |
|---|---|---|
| `RP_IN_MENU` | Browsing the menus | The player is in the menus. |
| `RP_IN_LOBBY` | In a Lobby | The player is in the lobby of an online match, or waits in a Quick Match group. |
| `RP_IN_GAME` | Playing a Game | The player is in a running match, or in Practice and its lobby. |

### Multiplayer Activity

The game publishes its joinable state with Multiplayer Activity ([`XboxActivity.cs`](../Assets/NetRumble/Adapters/Xbox/XboxActivity.cs)).
It needs no session template.
The game sets the join restriction to **Followed** or **Invite only**.

### Saves

The game keeps its saves with the XBOX save API ([`XboxGameSaves.cs`](../Assets/NetRumble/Adapters/Xbox/XboxGameSaves.cs)).
Turn on **Title Storage** for Connected Storage in the title's settings.
The game opens its storage with the SCID of the game configuration.

| Item | Value |
|---|---|
| Folder | `NetRumbleUnity` |
| Files | `profile.json`, `history.json` (the newest 50 matches), `stats.json` and `profile-migration.json` |

Each file has a second copy, a sequence number and a SHA-256 hash, so a failed write keeps the last good save.
See [Game save debugging](https://learn.microsoft.com/en-us/gaming/gdk/docs/features/common/game-save/game-saves-debugging).

### Test accounts and privileges

Create test accounts in Partner Center, in the title's sandbox ([Sandboxes](https://learn.microsoft.com/en-us/gaming/gdk/docs/services/fundamentals/sandboxes/live-setup-sandbox)).

The game checks XBOX privileges before it uses a feature, with `XUserCheckPrivilege`.
It checks typed text with the XBOX text check ([`XboxStringVerifier.cs`](../Assets/NetRumble/Adapters/Xbox/XboxStringVerifier.cs)).
These checks need no setting in Partner Center.

## Use your own title

Use these steps when you don't have an authorized account for the sample sandbox or want to use your own titles.

1. In Partner Center, make the product and its XBOX title. Note its title ID, SCID, MSA app ID, Store ID, package identity and sandbox.
2. In Partner Center, add the [achievements](#achievements) and the [rich presence strings](#rich-presence), turn on [Title Storage](#saves), and publish them to your sandbox.
3. Make test accounts in that sandbox.
4. In Game Manager, make a PlayFab title, install the XBOX add-on for your product, and set it up as [PlayFab title settings](#playfab-title-settings) says.
5. In Unity, select `MicrosoftGameConfig.mgc`. In its Inspector, set your identity, Store ID, MSA app ID, title ID, SCID and sandbox. Press **Apply**.
6. If you change the **Product Name**, change the `Executable` of `MultiplayerProtocol` to match.
7. Replace the shell images in `Assets/GameConfig` with your own, under the same names.
8. Select `PlayFabAdapterSettings.asset`, and set **Title Id** to your PlayFab title ID.
9. If your names differ, change the queue name in `OnlinePlay.cs`, the board name prefix in `ScoreBoardNames.cs`, the presence IDs in `XboxPresence.cs` and the achievement IDs in `AchievementId.cs`.
10. Set the PC to your sandbox, and sign in to the XBOX app with a test account ([Set the sandbox](#set-the-sandbox)).
11. Restart the Editor, then press **Play** and press any key.
12. Build a player. The [build check](#the-build-check) stops the build if a value is missing or does not match.

Keep the identity of this sample out of your title, and keep your own identity out of a public fork.

## How the Editor catches mistakes

### At Play Mode and sign-in

[`GamingRuntimeHost.cs`](../Assets/NetRumble/Adapters/Xbox/GamingRuntimeHost.cs) starts the Gaming Runtime for Play Mode.
When the active GDK settings name no game configuration for the active build target, it logs that, and the XBOX services do not start.
The PlayFab adapter starts only after the Gaming Runtime runs.
When its settings asset is missing or a value is not valid, it does not start, and the log says that its start failed ([`PlayFabRuntimeHost.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabRuntimeHost.cs)).
At sign-in, [`TitleCheck.cs`](../Assets/NetRumble/Adapters/Xbox/TitleCheck.cs) checks the title and, outside a release build, the sandbox.

### The build check

[`ConfigurationBuildCheck.cs`](../Assets/NetRumble/Editor/Build/ConfigurationBuildCheck.cs) runs before each GDK player build.
It runs before the GDK tools prepare the build, so a stopped build leaves none of their files.
It changes no file.

It checks these things:

1. The active GDK settings name a game configuration for the build target.
2. The game configuration follows the rules of [`GameConfigRules.cs`](../Assets/NetRumble/Editor/Build/GameConfigRules.cs):
   - The identity has a name, a publisher and a version.
   - The Store ID, the title ID of 8 hexadecimal digits, the MSA app ID, the SCID and at least one sandbox are there.
   - No value is a placeholder of the GDK tools: `FFFFFFFF`, `PleaseChangeMe` or the SCID `00000000-0000-0000-0000-0000FFFFFFFF`.
   - `AdvancedUserModel` is `true` or `false`, and `false` has `configVersion="1"`.
3. The importer's copy in the `.meta` file matches the `.mgc` file ([`ImporterCopy.cs`](../Assets/NetRumble/Editor/Build/ImporterCopy.cs)).
4. `Assets/NetRumble` holds exactly one PlayFab settings asset, and the adapter accepts its values ([`PlayFabSettingsRule.cs`](../Assets/NetRumble/Editor/Build/PlayFabSettingsRule.cs)).

When a check fails, the build stops with one message that lists every problem.
A build that does not target the GDK skips the check, and the log says that it did not run.
The development and release build methods add their own checks ([Build and run](building.md#with-a-batch-command)).

## Configuration checklist

| Item | Where | Sample value |
|---|---|---|
| XBOX title ID | `.mgc` `TitleId` | `62EFE1CD` |
| SCID | `.mgc` extended attribute `Scid` | `00000000-0000-0000-0000-000062efe1cd` |
| MSA app ID | `.mgc` `MSAAppId` | `000000004DA76708` |
| Store ID | `.mgc` `StoreId` | `9MW5FD4TJCZD` |
| Package identity | `.mgc` `Identity` | `41336MicrosoftATG.UnityNetRumble` |
| Sandbox | `.mgc` extended attribute `SandboxIds`, and the PC | `XDKS.1` |
| User model | `.mgc` `AdvancedUserModel` | `false` |
| Invitation protocol | `.mgc` `MultiplayerProtocol` | `XBOX-Unity-NetRumble.exe` |
| Build for Microsoft GDK | `GDKSettings.asset` | On for Windows and XBOX Series X\|S |
| Shell Visuals Mode | `GDKSettings.asset` | Copy Only for Windows |
| PlayFab title ID | `PlayFabAdapterSettings.asset` | `17C9B6` |
| XBOX add-on | Game Manager | Installed for your XBOX title |
| Lobby and Party | Game Manager | On |
| Quick Match queue | Game Manager | `unitynr_q` |
| Leaderboards | Game Manager | One for each sandbox, for example `GlobalScore_XDKS_1` |
| Client leaderboard writes | Game Manager, API Features | `UpdateLeaderboardEntries` allowed |
| Achievements | Partner Center | IDs `1` to `10`, published to the sandbox |
| Rich presence | Partner Center | `RP_IN_MENU`, `RP_IN_LOBBY`, `RP_IN_GAME` |
| Saves | Partner Center | Connected Storage Title Storage on |
| Test accounts | Partner Center | One account for each player, in the sandbox |

## Set the sandbox

The sandbox of the PC decides which version of the XBOX services the game reaches.
A test account signs in only in its own sandbox, so the PC, the game configuration and the account must agree.
The unmodified sample uses `XDKS.1`. For your own title, substitute the ID of your authorized sandbox in the command below.

In a GDK command prompt opened **as administrator**, run:

```cmd
XblPCSandbox /set XDKS.1
XblPCSandbox /get
```

The second command should print the sandbox you selected. Sign out of the XBOX app and sign in with a test account for that sandbox.
The setting affects the whole PC. When you're done, `XblPCSandbox /set RETAIL` restores the retail environment.
See [PC Sandbox Switcher](https://learn.microsoft.com/en-us/gaming/gdk/docs/tools/tools-services/live-pc-sandbox-switcher) and [Sandboxes](https://learn.microsoft.com/en-us/gaming/gdk/docs/services/fundamentals/sandboxes/live-setup-sandbox).

## Reference links

- [Microsoft GDK releases](https://github.com/microsoft/GDK/releases)
- [Microsoft GDK documentation](https://learn.microsoft.com/en-us/gaming/gdk/)
- [PlayFab documentation](https://learn.microsoft.com/en-us/xbox/playfab/)
- [PlayFab matchmaking queues](https://learn.microsoft.com/en-us/xbox/playfab/multiplayer/matchmaking/config-queues)
- [Sandboxes](https://learn.microsoft.com/en-us/gaming/gdk/docs/services/fundamentals/sandboxes/live-setup-sandbox)
- [PC Sandbox Switcher](https://learn.microsoft.com/en-us/gaming/gdk/docs/tools/tools-services/live-pc-sandbox-switcher)
- [XBOX Developer Program](https://developer.microsoft.com/en-us/games/partner)
- [PlayFab in NetRumble](playfab.md)
