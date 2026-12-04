# Platform services

[Documentation index](README.md)

This page explains how NetRumble uses the XBOX platform and PlayFab outside a match.
It covers the Gaming Runtime, the sign-in, the saves, account changes, privileges, achievements, presence, invitations and the life cycle of the game.

Each section has three parts:

- **What the player sees.**
- **How the code does it:** the files and the key methods to read next to this page.
- **What to watch for:** the traps, and why the code has its shape.

See also: [Architecture](architecture.md) · [PlayFab in NetRumble](playfab.md) · [Configuration](configuration.md) · [Multiplayer](multiplayer.md) · [XBOX Requirements](xr-compliance.md) · [Troubleshooting](troubleshooting.md)

- [The ownership rule](#the-ownership-rule)
- [The Gaming Runtime and the title check](#the-gaming-runtime-and-the-title-check)
- [XBOX sign-in](#xbox-sign-in)
- [PlayFab sign-in](#playfab-sign-in)
- [The sign-in chain](#the-sign-in-chain)
- [Practice](#practice)
- [XBOX saves](#xbox-saves)
- [The PlayFab cloud copy](#the-playfab-cloud-copy)
- [Account changes](#account-changes)
- [Privileges, permissions and age group](#privileges-permissions-and-age-group)
- [Achievements](#achievements)
- [Rich presence](#rich-presence)
- [Multiplayer Activity and invitations](#multiplayer-activity-and-invitations)
- [Gamer pictures, names, friends and profile cards](#gamer-pictures-names-friends-and-profile-cards)
- [Constrain, suspend, resume and connectivity](#constrain-suspend-resume-and-connectivity)

---

## The ownership rule

Read this first. It explains most of the code on this page.

- **The game owns the XBOX side.** It starts the Gaming Runtime, adds the XBOX user, owns the user handle, and starts and cleans up XBOX services. The code is in [`Assets/NetRumble/Adapters/Xbox`](../Assets/NetRumble/Adapters/Xbox).
- **The PlayFab adapter owns the PlayFab side.** The code in [`Assets/NetRumble/Adapters/PlayFab`](../Assets/NetRumble/Adapters/PlayFab) signs the player in to PlayFab and runs the lobbies, the matchmaking, Party and the leaderboards. Each feature has a folder with its state and a calls file that holds its SDK calls. The adapter never starts or stops the Gaming Runtime. See [PlayFab in NetRumble](playfab.md).
- **Thin game services join the two.** The classes at the root of the PlayFab adapter, such as [`XboxIdentityBridge.cs`](../Assets/NetRumble/Adapters/PlayFab/XboxIdentityBridge.cs), lend the XBOX user to the features and turn their results into the game's types.
- **The game rules see only small interfaces**, in [`Platform`](../Assets/NetRumble/Platform) and [`Core`](../Assets/NetRumble/Core). They never call the Microsoft Game Development Kit (GDK) or PlayFab.

Two more rules hold for each XBOX adapter:

- It takes GDK results on the main thread, once a frame, because the GDK can call back on any thread.
- No log line holds a gamertag, an XBOX user ID, a token, a connection string, a picture or a save path.

The GDK calls compile only when **Build for Microsoft GDK** is on in the build profile.
In every other build, each XBOX adapter answers "unavailable".
See [Compile defines](architecture.md#compile-defines).

---

## The Gaming Runtime and the title check

### What the player sees

When all is well, nothing: the game opens on its sign-in screen.

When the device is in the wrong sandbox, the Editor and a development build say: "This device is not in the sandbox that NetRumble uses. Switch it to the XDKS.1 sandbox, then try again."

When the game cannot read its title identity, it says: "NetRumble could not get the identity of its title, so it cannot sign you in. Start NetRumble again from its own folder, which holds its MicrosoftGame.config file."

### How the code does it

[`GamingRuntimeHost.cs`](../Assets/NetRumble/Adapters/Xbox/GamingRuntimeHost.cs) starts the Gaming Runtime before any other XBOX work.

- It runs the GDK callbacks once a frame, in `DispatchCompletions`. So every GDK callback runs on the main thread.
- Each GDK call takes a record with `BeginCall`, which ends when its callback has run. `Stop` stops the runtime only after every record has ended, so the runtime never stops under a call.
- In the Editor, it locks script reloads while a GDK call runs.

[`TitleCheck.cs`](../Assets/NetRumble/Adapters/Xbox/TitleCheck.cs) checks that the game runs as the right title, before any XBOX sign-in call.

- `ReadGameConfig` reads [`MicrosoftGameConfig.mgc`](../Assets/GameConfig/MicrosoftGameConfig.mgc) once: the title ID, the service configuration ID (SCID), the sandbox `XDKS.1`, and `AdvancedUserModel`, which is `false`. See [MicrosoftGame.config](https://learn.microsoft.com/en-us/gaming/gdk/docs/features/common/game-config/microsoftgameconfig-overview) on Learn.
- `Check` and `Compare` run at the start of each sign-in attempt. The statuses are `WrongSandbox`, `NoPackageIdentity`, `Unavailable` and `Failed`.
- `ComparesSandbox` is true only in the Editor and in development builds. A release build compares the title only, because a certification lab runs the game in its own sandboxes.

[`XboxServicesHost.cs`](../Assets/NetRumble/Adapters/Xbox/XboxServicesHost.cs) starts XBOX services once, with the SCID (`XblInitialize`).
It makes the player's services context (`XblContextCreateHandle`) and cleans up at the end (`XblCleanup`).

[`PlatformHosts.cs`](../Assets/NetRumble/Startup/PlatformHosts.cs) holds the order of the end:

1. The PlayFab adapter stops.
2. XBOX services clean up.
3. The XBOX user goes.
4. The Gaming Runtime stops, after every GDK call has called back.

### What to watch for

- **Check the sandbox first.** A release build does not compare it, so a wrong sandbox fails later, with a less clear message.
- **Run the game from its own folder.** The title identity comes from the configuration next to the executable.

---

## XBOX sign-in

### What the player sees

Every build, even the Editor, waits for any key or button: "Press any key or button to continue".
Then it signs in the user of the XBOX app, with no account picker.
No build has another way to sign in.

While the sign-in runs, the screen names its step, such as "Signing in to XBOX".
When one step takes 25 seconds, the screen says: "{step} is taking longer than expected. Keep waiting, or go Back to abandon this attempt."
Back stops the sign-in at any time.

A failure shows "Profile not ready", with Retry when a retry can help, Back, and Quit where the platform offers it.

### How the code does it

NetRumble uses the **simplified user model**: `AdvancedUserModel` is `false` in the game configuration.
The platform starts the game for one signed-in user, and the game uses that user.

[`XboxUsers.cs`](../Assets/NetRumble/Adapters/Xbox/XboxUsers.cs) owns the XBOX user.

- `AddDefaultUserAsync` calls `XUserAddAsync` with `AddDefaultUserSilently`. The game never adds a user with UI.
- Then it reads the XBOX user ID, the classic gamertag (`XUserGetGamertag`) and the age group (`XUserGetAgeGroup`), and makes the game's `PlatformUser`.
- It owns the handle until `RemoveUser` or `Dispose`. It raises `UserClosing` first, so each borrower can let go.
- A failed add gives `NotSignedIn`, `NoPackageIdentity` or `Failed`. `Failed` includes `0x8015DC12`: the title is not allowed in the sandbox, or no signed-in user may use it.

[`OnlineAccount.cs`](../Assets/NetRumble/Adapters/PlayFab/OnlineAccount.cs) runs each sign-in attempt step by step.
The XBOX add has a time limit of 2 minutes (`XboxAddTimeLimit`).

[`AcquireUserScreen.cs`](../Assets/NetRumble/Screens/Menus/AcquireUserScreen.cs) shows the steps, the stall notice (`StallSeconds`), the failure, and the player's name before the main menu opens.

### What to watch for

- **The system can close the game when the sign-in starts.** With no user in the XBOX app, an account that needs attention, or the wrong sandbox, the system can close the game before the game can show anything. The log then stops at the XBOX sign-in step. See [Known issues](known-issues.md#the-game-closes-when-the-xbox-app-has-no-usable-user), and [Troubleshooting](troubleshooting.md#the-game-closes-right-after-sign-in-with-no-error) for the fix.
- **The game does not pick the user.** To test another account, sign in to the XBOX app with it first.
- **A sign-out of the game keeps the XBOX user**, so the next attempt signs the same user in. The account removes the user only when the user has signed out of the system.

---

## PlayFab sign-in

### What the player sees

After the XBOX step, the screen shows "Signing in to PlayFab", "Publishing your gamertag to PlayFab" and "Syncing your saved data".
The player never types a name or a password.
The PlayFab display name is the player's gamertag.

With no connection, or when PlayFab does not answer, the sign-in still works.
Practice, the match history and the options work.
An online choice signs in to PlayFab when the player picks it.

### How the code does it

[`PlayFabRuntimeHost.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabRuntimeHost.cs) starts the PlayFab adapter.

- It loads the settings asset, [`PlayFabAdapterSettings.asset`](../Assets/NetRumble/Adapters/PlayFab/Resources/NetRumble/PlayFabAdapterSettings.asset), from `Resources`. The asset holds the PlayFab title ID and the features that are on. See [The settings asset](playfab.md#the-settings-asset).
- It runs the adapter's callbacks through the Gaming Runtime's queue, and it pumps the adapter once a frame.

[`XboxIdentityBridge.cs`](../Assets/NetRumble/Adapters/PlayFab/XboxIdentityBridge.cs) lends the XBOX user handle to the PlayFab sign-in.

[`SignIn/PlayerSignIn.cs`](../Assets/NetRumble/Adapters/PlayFab/SignIn/PlayerSignIn.cs) does the PlayFab part, and [`SignIn/SignInCalls.cs`](../Assets/NetRumble/Adapters/PlayFab/SignIn/SignInCalls.cs) holds its SDK calls.

- `SignInWithXboxUser` signs in with the XBOX user. The SDK gets the XBOX token from the user handle, so the game never touches the token.
- `SetDisplayName` sets the display name, in printable ASCII only. `Refresh` signs the same player in again, `SignOut` ends the sign-in, and `Entity` gives the entity that other PlayFab calls need.
- `IsXboxUserInUse` says whether a PlayFab call still uses the XBOX user.
- Each operation has a time limit of 30 seconds (`DefaultOperationTimeoutSeconds`).

`OnlineAccount` runs these steps after the XBOX add:

| Step | Text on screen | On failure |
|---|---|---|
| `SigningInToPlayFab` | Signing in to PlayFab | The attempt goes on without PlayFab |
| `PublishingGamertag` | Publishing your gamertag to PlayFab | A warning in the log, and the attempt goes on |
| `SyncingSaves` | Syncing your saved data | The attempt fails |

The save step has a time limit of 5 minutes (`SaveSyncTimeLimit`), because the system's sync or conflict window can wait for the player.

When the device is surely offline, the account skips PlayFab.
When the player later picks an online choice, [`OnlineEntry.cs`](../Assets/NetRumble/Core/Online/OnlineEntry.cs) asks for the PlayFab sign-in once and waits for it.

### What to watch for

- **One attempt, one result.** Each attempt ends exactly once. A failed attempt releases the saves and signs out of PlayFab, so Retry starts clean.
- **No sign-in starts by itself.** When the connection comes back, nothing happens until the next online choice.
- **PlayFab may not make an account.** For a child or an unknown age group, the game lets PlayFab sign in only to an account that exists. Without one, the online choices say "Online play is unavailable." See [Privileges, permissions and age group](#privileges-permissions-and-age-group).
- **Remove the XBOX user last.** The account keeps the XBOX user while `PlayerSignIn.IsXboxUserInUse` is true. A late PlayFab answer can still hold the handle.

---

## The sign-in chain

```text
Player      AcquireUserScreen   OnlineAccount          XBOX (GDK)             PlayFab adapter
  |-- any key -->|                  |                       |                       |
  |              |-- sign in ------>|                       |                       |
  |              |                  |-- TitleCheck.Check, Compare                   |
  |              |<- "Signing in to XBOX"                   |                       |
  |              |                  |-- XboxUsers.AddDefaultUserAsync -->|          |
  |              |                  |   XUserAddAsync(AddDefaultUserSilently)       |
  |              |                  |<- user, gamertag, age group -------|          |
  |              |<- "Signing in to PlayFab"                |                       |
  |              |                  |-- PlayerSignIn.SignInWithXboxUser ----------->|
  |              |                  |   (handle lent by XboxIdentityBridge)         |
  |              |                  |<- entity, or none: go on without PlayFab -----|
  |              |                  |-- SetDisplayName(gamertag), best effort ----->|
  |              |<- "Syncing your saved data"              |                       |
  |              |                  |-- XboxGameSaves.PrepareAsync ----->|          |
  |              |                  |   XGameSaveFilesGetFolderWithUiAsync          |
  |              |                  |<- saves bound, files read ---------|          |
  |              |<- signed in -----|                       |                       |
  |<- name, then main menu          |                       |                       |
```

When a step fails, the account undoes the attempt: it releases the saves and signs out of PlayFab.
The screen then offers Retry, Back or Quit.

---

## Practice

### What the player sees

**Practice** is a choice of the main menu in every build.
It is a match against bots on this device, with no network.
When Host Match cannot go online, the game offers it: "Play a practice match offline instead?"
No build has an offline sign-in, so Practice starts only after the [XBOX sign-in](#xbox-sign-in).

### How the code does it

[`PlayGate.cs`](../Assets/NetRumble/Startup/PlayGate.cs) starts every play mode, in every build.
It starts one only for a player whose saves are ready.

[`SignInServices.cs`](../Assets/NetRumble/Startup/SignInServices.cs) gives the sign-in screen one way to sign in: the online account, with the XBOX user and the XBOX saves.
When PlayFab cannot be reached, that sign-in goes on with the XBOX user and the saves alone, so Practice still starts.
In a development build, `--practice` starts that sign-in, and then Practice, for the player ([`DevelopmentStartup.cs`](../Assets/NetRumble/Development/Startup/DevelopmentStartup.cs)).

### What to watch for

- **Practice still needs a signed-in player.** It counts toward achievements and the match history, so it needs ready saves. It does not need a network.
- **Every test uses the XBOX sign-in.** The Editor and development builds sign in the XBOX user too, so a test of Practice also needs a test account in the title's sandbox.

---

## XBOX saves

### What the player sees

After sync, settings, match history and achievement counters follow the same signed-in account between Windows and XBOX Series X|S when both players use the same title and sandbox.
A first run starts with defaults.
The system can show its own sync window, or its conflict window when two devices disagree.
When a save fails, the game says: "Your changes have not been saved. Try saving again before leaving this profile."

### How the code does it

[`XboxGameSaves.cs`](../Assets/NetRumble/Adapters/Xbox/XboxGameSaves.cs) stores the saves as XGameSave files.
[Game Saves](https://learn.microsoft.com/en-us/gaming/gdk/docs/features/common/game-save/game-saves-overview) on Learn explains the API and the system's sync and conflict windows.

- `PrepareAsync` calls `XGameSaveFilesGetFolderWithUiAsync` with the SCID. The game cannot cancel this call.
- The call uses a copy of the user handle (`XUserDuplicateHandle`), so the game can remove its own handle while the call runs.
- `PrepareAsync` binds the saves to the player, and `Release` unbinds them. A read or a write while unbound ends `Stale`, so one account's write never lands in another account's folder.
- Every file is in the `NetRumbleUnity` subfolder, never in the folder itself.

| File | What it holds |
|---|---|
| `profile.json` | The settings |
| `history.json` | The match history |
| `stats.json` | The lifetime achievement counters |

Each file has a second slot, with the `.alt` suffix.
[`SaveEnvelope.cs`](../Assets/NetRumble/Adapters/Xbox/SaveEnvelope.cs) wraps each record as `payload`, `sequence` and `sha256`.
The sequence rises with each write.
The hash is the SHA-256 of the sequence, a newline and the payload, in lowercase hex.

[`SaveFolder.cs`](../Assets/NetRumble/Adapters/Xbox/SaveFolder.cs) reads and writes the slots:

- A read takes the newest record whose hash is right.
- A write goes to the other slot. Then the game reads it back and compares. So a broken write leaves the older slot as it was.
- A missing file means a first run.

[`SavePayloads.cs`](../Assets/NetRumble/Adapters/Xbox/SavePayloads.cs) checks each payload.
[`SaveJson.cs`](../Assets/NetRumble/Platform/Storage/SaveJson.cs) is a strict JSON reader, so a missing member or a wrong type is an error, not a default.

[`SaveCommit.cs`](../Assets/NetRumble/Startup/SaveCommit.cs) writes any change that still waits: at a suspend, when the account starts to sign out, and at a quit.

### What to watch for

- **Bind the saves to the account.** Release them before the user changes, and refuse writes while they are released.
- **Do not trust a save file.** Check its hash, its shape and its types, and keep the older slot.
- **Write at once, commit at the edges.** The commits at a suspend, a sign-out and a quit only catch a change that a failed write left behind.

---

## The PlayFab cloud copy

### What the player sees

Nothing more. The cloud copy is a second copy of the saves in PlayFab. It merges in when the main menu opens.

### How the code does it

[`PlayFabCloudSaves.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabCloudSaves.cs) stores each file as PlayFab player data.
Its key starts with `NetRumbleUnity.`, and its value is Base64 text of at most 750 bytes (1,000 characters).

[`GameCloudSaves.cs`](../Assets/NetRumble/Startup/GameCloudSaves.cs) starts the sync when the main menu opens.
[`CloudSaveSync.cs`](../Assets/NetRumble/Game/Profile/CloudSaveSync.cs) merges the copies:

- The settings take the cloud copy only when the device has none.
- The history adds the matches that it lacks.
- The counters merge so that none goes down.

The XBOX saves stay the main copy.

The cloud copy runs only when the `PlayerData` feature is on in the PlayFab settings asset ([Configuration](configuration.md#the-playfab-settings-asset)).
The asset in this repository has it off, so the sample runs on the XBOX saves alone.

### What to watch for

- **Merge, do not replace.** Each kind of data has its own merge rule, so no progress is lost.
- **Keep the payloads small.** A value of PlayFab player data has a size limit.

---

## Account changes

### What the player sees

- **Sign-out:** the play ends, and the sign-in screen says "Your XBOX profile signed out. Sign in again to play."
- **Gamertag change:** the main menu shows the new name. A lobby or a match that runs keeps its names.
- **Privilege change:** nothing that the player can see. The chat checks the communications privilege again.

### How the code does it

`XboxUsers` registers with `XUserRegisterForChangeEvent`.
`TryTakeChange` gives each change on the main thread:

| Change | What happens |
|---|---|
| `SigningOut` | The game commits its saves while the account still exists, and closes the options. |
| `SignedOut` | The account releases the saves and signs out of PlayFab. The play ends, and the sign-in screen opens. |
| `SignedInAgain` | The gamer pictures are forgotten. The chat checks the communications privilege again. |
| `PrivilegesChanged` | The chat checks the communications privilege again, and the gamer pictures are forgotten. |
| `GamertagChanged` | Raised only when the classic gamertag really changed. |

`OnlineAccount` reacts first.
Then [`AccountReactions.cs`](../Assets/NetRumble/Startup/AccountReactions.cs) does the game's part.
The invitations, the activity and the presence each forget the old account.

### What to watch for

- **Commit at `SigningOut`.** At `SignedOut` the account is gone, and a save can fail.
- **On PC, the system can end the game first.** A sign-out in the XBOX app while the game runs can close the game before its reaction runs. See [Known issues](known-issues.md#the-game-closes-when-the-xbox-app-has-no-usable-user). Do not rely on the sign-out reaction to save progress. Write each change at once.

---

## Privileges, permissions and age group

### What the player sees

When a profile may not play online, the online choices say why, for example "This profile needs an active XBOX subscription to play online."
When the platform can fix the denial, its own window opens first.
When a profile may not chat, the match still starts, and the chat is off for that session.

### How the code does it

[`XboxPrivileges.cs`](../Assets/NetRumble/Adapters/Xbox/XboxPrivileges.cs) checks **Multiplayer** and **Communications**.

- `Check` asks the GDK each time and keeps no answer, because privileges change while the game runs.
- `Resolve` opens `XUserResolvePrivilegeWithUiAsync`.
- The reasons of a denial are `PurchaseRequired`, `Restricted`, `Banned` and `Other`.
- `NotChecked` (no GDK, no runtime or no user) lets the player go on. `CheckFailed` counts as a denial for multiplayer, so the game fails closed.

[`OnlineEntry.cs`](../Assets/NetRumble/Core/Online/OnlineEntry.cs) runs one check before every online session, in this order:

1. **Connectivity.** Only a device that is surely offline is refused.
2. **The PlayFab sign-in.** The entry asks for it once when the player has none.
3. **Multiplayer.** A denial or a failed check refuses.
4. **Communications.** It never refuses. A denial or a failed check turns the chat off for the session.
5. **Earlier online work.** No other online session may still run or clean up.

The messages are in [`EnglishText.cs`](../Assets/NetRumble/Text/EnglishText.cs).

**Text from other players.** [`XboxStringVerifier.cs`](../Assets/NetRumble/Adapters/Xbox/XboxStringVerifier.cs) checks each chat text with `XblStringVerifyStringAsync`, and it fails closed.
The PlayFab adapter checks the XBOX privacy settings for voice and text with each other player.
See [Chat](multiplayer.md#chat).

**Age group.** `OnlineAccount.AccountCreationOfXboxUser` uses the age group from `XboxUsers`:

- For a teen or an adult, PlayFab may create an account (`CreateWhenMissing`).
- For a child or an unknown age group, PlayFab may only sign in to an account that exists (`ExistingAccountOnly`).

A child needs parental consent through the publisher's own flow.
NetRumble has no such flow, so it creates no account for those players.
See [XBOX Requirements](xr-compliance.md).

### What to watch for

- **Check at the door.** Check a privilege when the player picks an online mode, not once at start-up.
- **Fail closed on a failed check.** A check that cannot reach the service is not a "yes".
- **Do not block a match for the chat.** Turn the chat off instead.

---

## Achievements

### What the player sees

Ten achievements unlock in Practice and in online matches.

| ID | Name | Rule |
|---|---|---|
| 1 | Shakedown Cruise | Finish a match |
| 2 | Space Debris | Get destroyed |
| 3 | First Blood | Destroy an enemy ship |
| 4 | Rumble Champion | Win a match with 2 or more players (bots count) |
| 5 | Untouchable | Win a match with no death in it |
| 6 | Arms Dealer | Fire each weapon type |
| 7 | Fully Buffed | Collect each buff type |
| 8 | Rock Breaker | Destroy 250 asteroids |
| 9 | Full House | Finish a match in each game mode, with 3 or more human players |
| 10 | Centurion | Destroy 100 enemy ships |

### How the code does it

[`AchievementId.cs`](../Assets/NetRumble/Game/Profile/AchievementId.cs) holds the IDs that the title publishes, so they never change.
[`AchievementTracker.cs`](../Assets/NetRumble/Game/Profile/AchievementTracker.cs) turns the lifetime counters into a percent for each achievement.
It knows nothing of the platform.
The counters come from the player's own device, so a host never reports for another player.

[`XboxAchievementReporter.cs`](../Assets/NetRumble/Adapters/Xbox/XboxAchievementReporter.cs) sends each percent in one of two ways. [Achievements](https://learn.microsoft.com/en-us/gaming/gdk/docs/services/player-data/achievements/live-achievements-nav) on Learn explains both.

1. **The plain call**, `XblAchievementsUpdateAchievementAsync`, until the Achievements Manager has synced the player.
2. **The Achievements Manager**, through [`XboxAchievementsManager.cs`](../Assets/NetRumble/Adapters/Xbox/XboxAchievementsManager.cs). Its first sync needs the internet, and the reporter waits at most 30 seconds for it. After the sync, the reporter reads the manager's cache first. It makes no call when the cache already holds the percent.

What else the reporter does:

- XBOX services keep the highest percent, so a repeated report changes nothing.
- It reports each achievement above 0 again after the sync, and when the connection comes back.
- It reports again, at the end of each match, each achievement whose last report failed.
- It takes the player out of the manager before the handle closes (`XboxUsers.UserClosing`).

### What to watch for

- **Report percents, and repeat freely.** The highest value wins, so a retry is safe. Never report for a remote player.

---

## Rich presence

### What the player sees

Friends see what the player does:

| Game state | String ID | Text |
|---|---|---|
| In the menus | `RP_IN_MENU` | Browsing the menus |
| In a lobby or a matchmaking group | `RP_IN_LOBBY` | In a Lobby |
| In Practice, or in a match that runs | `RP_IN_GAME` | Playing a Game |

### How the code does it

[`PlayerPresence.cs`](../Assets/NetRumble/Startup/PlayerPresence.cs) takes the state from the play flow and the online flows.
[`XboxPresence.cs`](../Assets/NetRumble/Adapters/Xbox/XboxPresence.cs) writes it with `XblPresenceSetPresenceAsync`, only on a change.

### What to watch for

- **The string IDs must exist** in the rich presence settings of the title. See [Rich presence](configuration.md#rich-presence).
- **Write only changes**, never in every frame.

---

## Multiplayer Activity and invitations

### What the player sees

- While a lobby takes players, friends can join from the player's profile.
- An empty lobby slot shows "Invite To Game...", which opens the system's invite window.
- An invitation can start the game, or reach a game that runs. If nobody is signed in, the sign-in screen says "Press any key or button to sign in and join your friend's match".
- During a match, a pending invitation asks: "Leave the current match and join your friend's match?"
- **Join Friend** in the main menu lists the friends whose match the player can join now.
- The players of each match go to the player's recent players.

### How the code does it

[`XboxActivity.cs`](../Assets/NetRumble/Adapters/Xbox/XboxActivity.cs) covers Multiplayer Activity.

- `XblMultiplayerActivitySetActivityAsync` sends the connection string, the join restriction, the player counts and a group ID. The group ID is a SHA-256 hash of the connection string, so every member sends the same value. A connection string has at most 511 characters.
- `XGameUiShowMultiplayerActivityGameInviteAsync` opens the invite window.
- `XblSocialGetSocialRelationshipsAsync` reads the people whom the player follows. One read of them and their activities serves Join Friend and the friends' profile cards.
- `XblMultiplayerActivityUpdateRecentPlayers` and `XblMultiplayerActivityFlushRecentPlayersAsync` record the recent players. They use only XBOX user IDs that the services confirmed.

[`PlayerActivity.cs`](../Assets/NetRumble/Startup/PlayerActivity.cs) decides what to offer:

- Host Match and Join Match offer the lobby to followers while the host takes new players.
- Quick Match offers its group to followers while it gathers.
- Practice and the menus offer nothing, and a locked lobby offers no join.

[`XboxInvitations.cs`](../Assets/NetRumble/Adapters/Xbox/XboxInvitations.cs) receives the requests to join.

- `Start` runs before the first screen, so an invitation that started the game is not lost.
- It registers for the GDK's activation event through [`GameActivationEvents.cs`](../Assets/NetRumble/Adapters/Xbox/GameActivationEvents.cs), the game's own binding, because Unity's GDK package does not wrap it. When the event is missing, the adapter uses the package's invitation and protocol events.
- A callback only stores the address. `Update` reads it once, on the main thread, with [`JoinAddress.cs`](../Assets/NetRumble/Adapters/Xbox/JoinAddress.cs).

[`InviteRouter.cs`](../Assets/NetRumble/Startup/InviteRouter.cs) keeps each request until the game can act on it:

- It waits for a signed-in player, ready saves and the end of earlier online work.
- For a request that names only a player, it looks up that player's match.
- It answers a pending invitation first. When no play runs, it accepts the invitation at once.
- It ends the current play with no more questions, because the player chose to join.
- A sign-out, a change of account or a quit drops the request. A suspend stops a look-up, and the request asks again after the resume.

The join passes the same [online entry check](#privileges-permissions-and-age-group) as every online session.

### What to watch for

- **Register before the first screen**, or the game misses the invitation that started it.
- **Store in the callback, act on the main thread.**
- **Treat the address as private.** It is a way into a match. Never log it.
- **Keep the activity true.** Offer a join only while the match can take a player.

---

## Gamer pictures, names, friends and profile cards

### What the player sees

Lists of players show gamertags and gamer pictures.
The actions of a player can offer **Mute Player**, **Report Player** and **View Profile**, which opens the system's profile card.

### How the code does it

[`XboxGamerPictures.cs`](../Assets/NetRumble/Adapters/Xbox/XboxGamerPictures.cs) reads the pictures:

- The player's own picture comes from `XUserGetGamerPictureAsync`, at 64 by 64 pixels.
- For other players, it reads their profiles (`XblProfileGetUserProfilesAsync`), 30 players at most. Then it downloads each HTTPS picture address as a 64 by 64 PNG, at most four at once.
- Each picture read has a time limit of 10 seconds (`OnlineTimeBudgets.GamerPictureSeconds`).
- [`GamerPictureShelf.cs`](../Assets/NetRumble/Adapters/Xbox/GamerPictureShelf.cs) keeps the pictures in memory only, and reads a player again after 30 minutes.
- A sign-out, another account, a sign-in again and a change of privileges forget every picture.

[`XboxProfiles.cs`](../Assets/NetRumble/Adapters/Xbox/XboxProfiles.cs) reads the names of other players in batches.
It asks only for XBOX user IDs that the PlayFab adapter confirmed for players whom Party authenticated.
So a made-up ID never shows a real gamertag.

[`XboxProfileCards.cs`](../Assets/NetRumble/Adapters/Xbox/XboxProfileCards.cs) opens a card with `XGameUiShowPlayerProfileCardAsync`.
[`XboxPlayerReports.cs`](../Assets/NetRumble/Adapters/Xbox/XboxPlayerReports.cs) sends a report with `XblSocialSubmitReputationFeedbackAsync`.
Unity's GDK package does not wrap that call, so the class imports it.
When the call is missing, the screens open the profile card in place of a report.

The screens are [`FriendListScreen.cs`](../Assets/NetRumble/Screens/Online/FriendListScreen.cs), [`FriendProfilesScreen.cs`](../Assets/NetRumble/Screens/Online/FriendProfilesScreen.cs) and [`PlayerActionsScreen.cs`](../Assets/NetRumble/Screens/Online/PlayerActionsScreen.cs).

### What to watch for

- **Use confirmed IDs only.** Show a name or a picture only for an ID that a service confirmed.
- **Forget on an account change**, and keep the pictures in memory.

---

## Constrain, suspend, resume and connectivity

### What the player sees

- **Constrained** (the PC window lost focus or the console Guide opened): audio mutes and Practice pauses. An online match continues.
- **PC Sleep or Hibernate:** Practice resumes where it left off. An online match ends.
- **XBOX Series X|S suspend:** both Practice and online matches end. On resume the game reloads saves; the menu shows "Match Ended" if the player was in a match.
- **Connection lost:** the main menu shows "No connection - online play unavailable", then "Connection restored". A short drop does not end a match.
- **Controller lost:** "Please reconnect your controller to continue." shows over every screen.
- **Quit:** the PC menu has a Quit option. On console the player leaves through the Guide instead.

### How the code does it

[`GameLifecycle.cs`](../Assets/NetRumble/Startup/GameLifecycle.cs) owns the process flow.
Parts join it with `OnConstrain`, `OnSuspend` and `OnResume`, and [`GameBootstrap.cs`](../Assets/NetRumble/Startup/GameBootstrap.cs) joins them.

The events come from:

- [`ConsoleLifecycle.cs`](../Assets/NetRumble/Console/ConsoleLifecycle.cs), which forwards console events to the shared lifecycle. See [Console development](console.md) for access to the console SDK and Unity plug-ins.
- [`PcLifecycle.cs`](../Assets/NetRumble/Startup/PcLifecycle.cs), with [`FocusLifecycle.cs`](../Assets/NetRumble/Startup/FocusLifecycle.cs) for the focus and [`WindowsSleepNotices.cs`](../Assets/NetRumble/Startup/WindowsSleepNotices.cs) for Sleep and the wake. When no wake notice comes within 15 seconds of frames, the game resumes by itself.
- **F9**, in development builds and the Editor. Unity's GDK package gives no suspend event on PC, so F9 runs a full suspend, and F9 again resumes it. After the resume, every match has ended, the sign-in screen loads the saves again, and the main menu shows "Match Ended" when a match was left. The key is in [`SuspendTestKey.cs`](../Assets/NetRumble/Development/Practice/SuspendTestKey.cs).

A suspend runs its steps at once, with no waits, because the platform can end a suspended game.
The steps are in [`LifecycleSteps.cs`](../Assets/NetRumble/Startup/LifecycleSteps.cs):

1. **Commit the saves.**
2. **End the matches:** the online sessions, an invitation look-up, the activity writes and the play. After Sleep, Practice only pauses.
3. **Suspend the PlayFab adapter.** Each of its parts drops its online sessions.
4. **End the sign-in.** `OnlineAccount.Suspend` releases the saves and ends a running attempt. The PlayFab sign-in and the XBOX user stay. After Sleep, `OnlineAccount.Sleep` keeps the saves bound.
5. **Stop the audio.**

The resume runs in the first update after the PlayFab adapter's first pump:

1. Check that the XBOX user is still signed in (`OnlineAccount.Resume`).
2. Start the audio again.
3. Show the screens, with [`ResumeRoute.cs`](../Assets/NetRumble/Startup/ResumeRoute.cs).

[`GameAudio.cs`](../Assets/NetRumble/Startup/GameAudio.cs) mutes on a constrain, and [`PlayFlowRunner.cs`](../Assets/NetRumble/Screens/Flow/PlayFlowRunner.cs) pauses Practice.

[`KitConnectivity.cs`](../Assets/NetRumble/Adapters/PlayFab/KitConnectivity.cs) reads the PlayFab adapter's connectivity gate ([`Runtime/ConnectivityGate.cs`](../Assets/NetRumble/Adapters/PlayFab/Runtime/ConnectivityGate.cs)) once a second.
It gives the result as [`IConnectivity`](../Assets/NetRumble/Platform/Networking/IConnectivity.cs).
It says "offline" only when the platform is sure.
Otherwise the player may try, and the online call reports its own failure.
The Party network ends a session only after some seconds of sure offline.

[`QuitDrain.cs`](../Assets/NetRumble/Startup/QuitDrain.cs) runs the quit in stages, within one deadline of 8 seconds:

1. Stop the audio.
2. Commit the saves.
3. End the online work.
4. Retire the activity.
5. End the chat and leave Party.

[`ControllerWatch.cs`](../Assets/NetRumble/Startup/ControllerWatch.cs) follows the controllers of the XBOX user, and [`ControllerNotice.cs`](../Assets/NetRumble/Screens/ControllerNotice.cs) shows the notice.

### What to watch for

- **Never wait in a suspend.** Do each step at once, and leave the rest for the resume.
- **Rebuild after a suspend.** The network sessions are gone, so start again from the sign-in.
- **A constrain is not a suspend.** A constrained game still runs, so only offline play pauses.
- **Fail open on connectivity.** A wrong "offline" blocks a player who could play.
- **Test both paths.** F9 tests the full suspend. A real Sleep tests the Sleep path.
