# Troubleshooting

This page lists problems that people hit when they open, play, build or run NetRumble for Unity.
Each entry gives the **symptom** you see, its likely **cause**, and the **fix**.
The entries follow the order of your work: open the project, play in the Editor, build, start and sign in, and play online.
A section near the end helps you when you build your own game on the GDK and PlayFab.

Start with the logs. [Where to find the logs](#where-to-find-the-logs) says where they are and what to search for.
For limits that have no fix in this sample, see [Known issues](known-issues.md).

## Opening the project

### Git says "Filename too long"

**Symptom.** `git clone`, `git pull` or `git checkout` says "Filename too long" for files in `Packages/microsoft.playfab.sdk`.

**Cause.** Some files of the PlayFab SDK copy have paths of up to 177 characters in the repository.
Git for Windows cannot write a file whose full path is longer than about 256 characters, so the path of the clone folder must have 75 characters or fewer.

**Fix.**

1. Delete the clone.
2. Clone the repository again into a folder with a short path, such as `C:\src\XBOX-Unity-NetRumble`.

### The PlayFab SDK copy or GDK Discovery is not the one of the commit

**Symptom.** The repository checks say that `Packages/microsoft.playfab.sdk` has a change that no commit has, or they refuse a copy of GDK Discovery.
Or, after `git pull`, `git status` lists files in `Packages/microsoft.playfab.sdk`.

**Cause.** The folder `Packages/microsoft.playfab.sdk` holds files that are not the files of the commit, such as the files of another copy of the SDK.
A folder `Packages/com.unity.microsoft.gdk.discovery` takes the place of Discovery from the Unity registry.

**Fix.**

1. Close Unity.
2. Move the folder `Packages/com.unity.microsoft.gdk.discovery` out of the repository.
3. If you changed files in `Packages/microsoft.playfab.sdk` on purpose, copy them out of the repository. The next two steps delete your changes.
4. Run `git restore --staged --worktree -- Packages/microsoft.playfab.sdk`. Git gives back the files of the commit.
5. Run `git clean -fdx -- Packages/microsoft.playfab.sdk`. Git deletes the files that are not in the commit.
6. Open the project again.

To test an SDK change on purpose, see [PlayFab SDK maintenance](sdk-maintenance.md#how-to-test-a-change-to-the-sdk).

### Discovery throws a null reference when the Editor opens

**Symptom.** The Console shows a `NullReferenceException` in `GdkRegistryData.GetGDKData`.
Then the PlayFab SDK's Editor tool logs "Error getting GDK path", "No GDK installations found on this machine" and "GDK path is null or empty".
A console build can also fail with "The required GDK for the platform extension Xbox Series X|S is not installed", even when that edition is installed.

**Cause.** A GDK edition without a GRDK registry key is installed, such as GDK 2610 in its default layout.
GDK 2610 in its default, simplified layout has `PCDev` and `XboxDev` keys in the registry and no `GRDK` key, with or without the XBOX extensions.
GDK Discovery 1.3.0 then reads a registry key that is not there, and throws.
Unity's console module has its own copy of Discovery with the same fault.
The SDK's message does not mean that no GDK is installed.
Pinning the edition in `Assets/Plugins/GDK/GdkEdition.json` does not help, because Unity's GDK package always reads the list of editions.

**Fix.** Run [`tools/gdk-setup/Test-GdkSetup.ps1`](../tools/gdk-setup/Test-GdkSetup.ps1). It names each edition without a `GRDK` key.
Opt into the legacy layout when installing GDK 2610. This adds the `GRDK` key.
Microsoft removes that option in April 2027.
Or uninstall that edition. Adding the XBOX extensions without the legacy layout does not help.
A fixed Discovery package fixes the Editor and PC builds only.
Console builds also need a Unity version whose console module has the fix.

See [Known issues](known-issues.md#gdk-discovery-fails-with-a-gdk-edition-that-has-no-grdk-key).

### The NetRumble code does not compile with the GDK

**Symptom.** XBOX features are missing in Play Mode, or the log says "This build was made without Unity's GDK support (MICROSOFT_GDK_SUPPORT)."

**Cause.** The game's XBOX code compiles only with the define `MICROSOFT_GDK_SUPPORT` ([Platform defines](platform-defines.md)).
Unity's GDK tools add it only when a GDK settings asset is active and **Build for Microsoft GDK** is on.
A new project has no GDK settings asset.

**Fix.**

1. Open **Project Settings > Microsoft GDK**.
2. In a new project, choose **Create GDK Settings Asset**, and make it the active one. This project already has [`Assets/GDKSettings.asset`](../Assets/GDKSettings.asset).
3. Turn on **Build for Microsoft GDK** for Windows, and name the game configuration.
4. Check that the scripting defines of the Windows player hold `MICROSOFT_GDK_SUPPORT`.

### Files change in `Assets/Plugins/GDK`

**Symptom.** Files that you put in `Assets/Plugins/GDK` change or disappear.

**Cause.** Unity's GDK package and the PlayFab SDK's Editor tool copy the real GDK libraries into that folder each time the Editor loads the project.

**Fix.** Keep your own files out of `Assets/Plugins/GDK`.

### The build uses another GDK edition than you expect

**Symptom.** The build log says "Building for GDK edition:" with an edition that you did not choose.
Or `git status` shows `Assets/Plugins/GDK/GdkEdition.json` as changed, or the step "GDK setup" of `tools/build.ps1` shows `WARN`.

**Cause.** `Assets/Plugins/GDK/GdkEdition.json` names the edition of the project, 260400, and Git tracks it.
When that edition is not installed, the PlayFab SDK changes the file to another installed edition.
The SDK also copies a library only when it is missing, so a change of edition can leave libraries of the old edition.

**Fix.** Run `.\tools\gdk-setup\Test-GdkSetup.ps1`, and do the steps of each warning.
[The GDK edition](building.md#the-gdk-edition) explains how to build with another edition on purpose.
After each build, check the edition line of the build log.

### Old GDK libraries stay after a pull

**Symptom.** After a pull, `.\tools\gdk-setup\Test-GdkSetup.ps1` or the step "GDK setup" of `tools/build.ps1` says that library files in `Assets\Plugins\GDK` are not the files of GDK edition 260400.

**Cause.** The pull changed or added `Assets/Plugins/GDK/GdkEdition.json`.
At the next Editor load, Unity's GDK package replaces its own libraries, such as `XCurl.dll`.
The PlayFab SDK copies a library only when it is missing, so `libHttpClient.dll` and `xgameruntime.dll` stay from the old edition.

**Fix.** Do the steps for a pull in [The GDK edition](building.md#the-gdk-edition).

## Playing in the Editor

### The Gaming Runtime does not start in the Editor

**Symptom.** The sign-in fails at once in the Editor.
The Console says that Play Mode has no active game configuration, because the active GDK settings name no Microsoft Game Config for the active build target.

**Cause.** In the Editor, Unity's GDK package starts the Gaming Runtime with the game configuration of the **active build target**.
The project has GDK settings for Windows and XBOX Series X|S only.
When another platform is active, Play Mode has no game configuration.

**Fix.**

1. Open **File > Build Profiles**, select **Windows**, and choose **Switch Platform**.
2. Open **Project Settings > Microsoft GDK**. Check that the Windows entry has **Build for Microsoft GDK** on and names `MicrosoftGameConfig.mgc`.
3. Press Play again.

In your own code, the same setup can make the start of the Gaming Runtime throw `ArgumentException`, because the path of the game configuration is empty.
NetRumble checks for the configuration first, and reports a failed start ([`GamingRuntimeHost.cs`](../Assets/NetRumble/Adapters/Xbox/GamingRuntimeHost.cs)).

Every play mode, Practice too, needs the XBOX sign-in, so you cannot play in the Editor until the Gaming Runtime starts.

### Play Mode does not start after you stop it

**Symptom.** You press Play, and nothing happens.
The Console says that Play Mode does not start yet, because the Gaming Runtime of the last session cannot stop yet.

**Cause.** The game stops the Gaming Runtime only when no GDK call of the last session still runs.
A save sync can wait for its system window.
Entering Play Mode while a call runs could reload the scripts that its callback needs, so the game holds Play Mode back.

**Fix.** Close the system window of a save sync, or wait a few seconds, then press Play again.
The Console says "the Xbox Gaming Runtime has stopped" when it is ready.
If that line never comes, restart the Editor.

### A script reload leaves the Gaming Runtime open

**Symptom.** The Console says that a script reload came while GDK calls of the game had not called back. Later Play sessions cannot sign in.

**Cause.** Unity reloaded the scripts while a GDK call still waited for its callback. The code of that callback is gone.
The PlayFab SDK has the same limit: it cannot cancel a call, and its callback can run after the call's task ends.

**Fix.** Restart the Editor.
Avoid script changes while a Play session signs in, syncs saves or plays online.

### A later session cannot start the XBOX services

**Symptom.** The Console says that a runtime of the PlayFab adapter still holds this process, so this session does not start the Gaming Runtime.
The message calls the adapter "NetRumble's PlayFab adapter", its old name.

**Cause.** The PlayFab adapter of the last session can still wait for its native work after Play Mode stopped.
The new session must not start the Gaming Runtime under it.

**Fix.** Wait until the log says that the adapter has ended its shutdown, then press Play again. Or restart the Editor.

### A start of the Gaming Runtime fails after a stop

**Symptom.** In one Editor process, the Gaming Runtime started and stopped before. Now every start fails.

**Cause.** The Gaming Runtime keeps the options of its first start in a process.
A start with other options can fail until the Editor restarts.
A stop that fails while runtime objects are open makes every later start fail.

**Fix.** Restart the Editor.
In your own code, start and stop the Gaming Runtime only through Unity's GDK package in the Editor. Do not mix it with another start in the same Editor process.
Close your GDK handles before the stop.

## Building

### The build stops with "NetRumble build check"

**Symptom.** A build fails, and the Console says:
"NetRumble build check: the build stops, because the XBOX and PlayFab settings have N problems."
A list of problems follows.

**Cause.** Before every GDK player build, [`ConfigurationBuildCheck.cs`](../Assets/NetRumble/Editor/Build/ConfigurationBuildCheck.cs) checks the settings that the game needs at run time.
A player built with a wrong setting would fail only later, at sign-in.
The check runs these rules ([Configuration](configuration.md#the-build-check)):

- The active GDK settings name a game configuration.
- The game configuration has its identity, Store ID, title ID, MSA app ID, SCID and sandbox, with no placeholder of the GDK tools ([`GameConfigRules.cs`](../Assets/NetRumble/Editor/Build/GameConfigRules.cs)).
- `AdvancedUserModel` is `true` or `false`, and `false` has `configVersion="1"`.
- The importer's copy in the `.meta` file matches the `.mgc` file ([`ImporterCopy.cs`](../Assets/NetRumble/Editor/Build/ImporterCopy.cs)).
- `Assets/NetRumble` holds exactly one PlayFab settings asset, and its values are valid ([`PlayFabSettingsRule.cs`](../Assets/NetRumble/Editor/Build/PlayFabSettingsRule.cs)).

**Fix.** Fix each problem in the list:

- For the game configuration, select `Assets/GameConfig/MicrosoftGameConfig.mgc`, edit it in the Inspector, and press **Apply**.
- For the PlayFab settings, select `Assets/NetRumble/Adapters/PlayFab/Resources/NetRumble/PlayFabAdapterSettings.asset`, and fix it in the Inspector.
- If the list names two settings assets, delete the extra one.

### The build check says that the importer's copy differs

**Symptom.** The build check lists a field, such as `storeId`, with "the importer's copy differs from the game configuration", or says that the copy is empty.

**Cause.** Unity's GDK tools keep a copy of the identifiers in `MicrosoftGameConfig.mgc.meta`.
An edit of the `.mgc` file in a text editor or through a script does not update that copy.

**Fix.** Select `MicrosoftGameConfig.mgc` in the Project window, set the value in the Inspector, and press **Apply**. This saves the importer and its copy.
Never edit the `.meta` file by hand.
After an edit outside the Inspector, read the diff of the `.meta` file before you commit.

### The development or release build method refuses to build

**Symptom.** A build from the command line ends with exit code 1, and the log lists problems.

**Cause.** The build methods check more than the build check: the build target, the scripting defines, the GDK settings, the scenes, the product name and the output folder.
The release build also refuses development defines, a Debug configuration of IL2CPP, and a build with no Git commit.

**Fix.** Fix each problem that the log lists. [The batch command](building.md#with-a-batch-command) and [the release build](building.md#build-a-release-player) list every rule.
Leave `-quit` out of the command line. It ends the Editor before the build, with no player and exit code 0.

### The Editor ends with exit code 198

**Symptom.** A build from the command line ends after about 10 seconds with exit code 198. The log says "No valid Unity Editor license found".

**Cause.** The Editor takes its license from Unity Hub. With no Unity Hub running, it finds no license.

**Fix.** Start Unity Hub, sign in, and run the build again.

### A batch build fails while Unity imports assets

**Symptom.** In a new worktree, a batch build fails with "Shutdown worker was forced killed because it kept running".

**Cause.** Unity Search makes its first index of the project on the asset import workers.
A build that ends while a worker imports fails.

**Fix.** Use the build methods of the project. They wait until the indexes are ready, and until the GDK libraries in `Assets/Plugins/GDK` stay the same for 15 seconds.
In your own build script, wait for `SearchService.IsIndexReady` for each index of `SearchService.EnumerateDatabases` before you build.

### A new `Assets/GDKSettings.cs` file appears

**Symptom.** After a build, a new file `Assets/GDKSettings.cs` is in the project. The repository checks, or the Editorless build, stop on it.

**Cause.** Unity's GDK tools write the title ID and the SCID into this script at each GDK player build.

**Fix.** Delete `Assets/GDKSettings.cs` and its `.meta` file after the build. Git ignores the file. Do not commit it.
If your own game does not use the script, turn off **Regenerate On Build** in **Project Settings > Microsoft GDK**.

### `wdapp register` refuses the build folder

**Symptom.** You build a PC player. Then `wdapp register` refuses its folder, because shell images are missing.

**Cause.** The `ShellVisuals` element of the game configuration names five images.
Registration needs them and `Resources.pri` next to the `.exe`.
Unity's GDK tools copy them into the build folder only when **Shell Visuals Mode** is on.

**Fix.**

1. Open **Project Settings > Microsoft GDK**.
2. Set **Shell Visuals Mode** to **Copy Only** for Windows. NetRumble already does.
3. Keep the images, `Priconfig.xml`, `Resources.pri` and the `en-US` folder in [`Assets/GameConfig`](../Assets/GameConfig).
4. After you change `Resources.resw` or an image name, make a new `Resources.pri` with the Game Config editor of the GDK tools.
5. Build again, and register the new folder ([Register the PC player](building.md#register-the-pc-player)).

### The Submission Validator fails a PC package

**Symptom.** The Submission Validator fails a PC package because of a `.pdb` file.

**Cause.** Unity puts `.pdb` debug symbol files in two folders of the PC player:

- A Burst `.pdb` file in the native plug-in folder, `XBOX-Unity-NetRumble_Data\Plugins\x86_64`.
- A `.pdb` file for each C# assembly in `XBOX-Unity-NetRumble_Data\Managed`. Only a Mono player has this folder.

**Fix.** Keep only DLL files in these two folders of the package. The package tools of this project filter the layout this way (`Remove-DoNotShipGroups` in [`PackageSteps.ps1`](../tools/package/PackageSteps.ps1)).

### A console shader build fails

**Symptom.** A console build fails in the shader compiler.

**Cause.** The shader compiler of Unity's console module finds its compiler through the environment variable `GameDKCoreLatest`.
An install of GDK 2610 in its default layout sets that variable to its own folder, which has no `GXDK\bin\Scarlett\dxcompiler_xs.dll`.

**Fix.** Set `GameDKCoreLatest` to the folder of the full GDK edition that the project tracks, for the Unity process only.
See [Console](console.md).

## Starting and signing in

### The game closes right after sign-in, with no error

**Symptom.** The sign-in starts, and the game closes at once. It shows no message.

**Cause.** NetRumble uses the GDK's **simplified user model** (`AdvancedUserModel` is `false` in the game configuration).
Under this model, the game adds the user of the Xbox app, with no account picker ([`XboxUsers.cs`](../Assets/NetRumble/Adapters/Xbox/XboxUsers.cs)).
The system can close the game in these cases:

- No user is signed in to the Xbox app.
- The account needs attention, such as a new agreement or a sign-in prompt.
- The sandbox of the PC does not match the game's sandbox, or the Xbox app's account does not work in that sandbox.

The system closes the game before the game can show an error.

**Fix.**

1. Open PowerShell as administrator.
2. Set the PC to the game's sandbox. The game configuration names it in `SandboxIds`, which is `XDKS.1` here:

   ```powershell
   & "C:\Program Files (x86)\Microsoft GDK\bin\XblPCSandbox.exe" /set XDKS.1
   ```

   `/get` shows the current sandbox. Only a GDK command prompt has the tool on the PATH, so use the full path in a plain PowerShell window.
3. Open the Xbox app. Sign out, then sign in again with a test account of that sandbox.
   Do this after every sandbox change.
4. Start the game again.

If the game still closes, read `Player.log` ([Where to find the logs](#where-to-find-the-logs)).
The last `NR-OUTCOME account` lines show the step where the sign-in stopped.

### The sign-in screen says that the device is not in the sandbox

**Symptom.** The sign-in screen says: "This device is not in the sandbox that NetRumble uses. Switch it to the XDKS.1 sandbox, then try again."

**Cause.** In the Editor and in development builds, the game compares the sandbox of the device with the sandboxes of the game configuration before it calls XBOX services ([`TitleCheck.cs`](../Assets/NetRumble/Adapters/Xbox/TitleCheck.cs)).
This check gives a clear message instead of a closed game.
A release build checks the title only.

**Fix.** Set the sandbox, and sign in to the Xbox app again, as in [the entry above](#the-game-closes-right-after-sign-in-with-no-error).

### The sign-in screen says that NetRumble could not get the identity of its title

**Symptom.** The sign-in screen says: "NetRumble could not get the identity of its title, so it cannot sign you in. Start NetRumble again from its own folder, which holds its MicrosoftGame.config file."

**Cause.** One of these:

- `MicrosoftGame.config` is not beside the executable.
- The running title does not match the game configuration.
- The title ID or the MSA app ID is missing, malformed, or not the pair of one product. The GDK reports these with the codes `0x89245112` to `0x89245115` ([`XboxUsers.cs`](../Assets/NetRumble/Adapters/Xbox/XboxUsers.cs)).

**Fix.**

1. Start the game from its own build folder, which holds `MicrosoftGame.config`. For a registered copy, start it from the Start menu.
2. Check the title ID and the MSA app ID of the game configuration against Partner Center ([Configuration](configuration.md#the-game-configuration)).
3. Build again.

### The main menu says that this copy is not registered

**Symptom.** The main menu of a PC player shows "XBOX features may be limited" and "This copy is not registered. XBOX profiles and invites may not work."
Or the same notice shows after a profile card fails, or after an invite window closes without an invitation.
A close of a profile card by the player gives no notice ([`UnregisteredCopyNotice.cs`](../Assets/NetRumble/Screens/Dialogs/UnregisteredCopyNotice.cs)).

**Cause.** The game started without package identity. A loose build folder has none until you register it.
A direct start of the `.exe` can lack it even after registration.

**Fix.** Close the game. Run `Start NetRumble.cmd` in the game folder, if the PC zip supplies it. It registers the folder when it needs to, and then it starts the game.
Or register the folder with `wdapp register "<game folder>"` in a GDK command prompt, and then start NetRumble for Unity from the Start menu ([Register the PC player](building.md#register-the-pc-player)).
You can also go on without registration. Only the XBOX social features may not work.

### A registration replaced another game

**Symptom.** After you register NetRumble for Unity, Godot NetRumble no longer starts from the Start menu, or the other way round.

**Cause.** This sample uses Godot NetRumble's package identity. One identity can have only one registration on a PC.

**Fix.** Before you register, check `wdapp list /d /JSON` for the identity. Register the game that you want to run now.

### A sign-in step takes a long time

**Symptom.** The sign-in screen says that a step "is taking longer than expected", for example "Signing in to PlayFab".

**Cause.** A service is slow or cannot be reached. The steps are "Starting the Microsoft GDK", "Looking for a signed-in XBOX profile", "Signing in to XBOX", "Signing in to PlayFab", "Publishing your gamertag to PlayFab" and "Syncing your saved data".

**Fix.** Keep waiting, or go **Back** to stop the attempt. Check the network, then sign in again.

### Windows Defender Firewall asks about the game

**Symptom.** At the first start of a new build, Windows Defender Firewall asks whether to allow the game on networks.

**Cause.** Windows asks for each new program path that opens network ports. Online play opens ports for the match network.

**Fix.** Allow the game on private networks. Each new build folder can ask again.

### The game stops responding when you quit

**Symptom.** A PC player does not end after you quit.

**Cause.** The task queue thread of Unity's GDK package runs until the queue closes.
An IL2CPP player waits for every managed thread at its end, with no time limit.
When a GDK call or a shutdown still keeps the queue open, the process never ends.

**Fix.** NetRumble ends its process at once after its own end when the runtime stays open.
In your own game, close the default task queue of the GDK package before the end. If you must keep it open, end the process yourself after your game's end.

## Online play

### A GDK error code appears in the log

**Symptom.** The log has a line like `<call> returned HRESULT 0x89245102.` ([`GdkCallText.cs`](../Assets/NetRumble/Adapters/Xbox/GdkCallText.cs)).

**Cause.** A GDK call failed. These codes come up most often:

| Code | Meaning | What to do |
|---|---|---|
| `0x89245102` | The account of the Xbox app needs attention (`E_GAMEUSER_RESOLVE_USER_ISSUE_REQUIRED`). | See [the game closes right after sign-in](#the-game-closes-right-after-sign-in-with-no-error). |
| `0x8015DC12` | The title is not allowed in the device's sandbox, or no user who may use that sandbox is signed in. The code does not tell the two apart. | Check the sandbox, and the account of the Xbox app. |
| `0x89245112` | The MSA app ID is not valid for sign-in. | Check the MSA app ID against Partner Center. |
| `0x89245113` | The MSA app ID is neither 16 characters nor a GUID. | Fix the MSA app ID. |
| `0x89245114` | The MSA app ID and the title ID are not the pair of one product. | Check both against Partner Center. |
| `0x89245115` | The game configuration has no MSA app ID. | Set it. |

Unity's GDK package does not name the last four codes, so [`XboxUsers.cs`](../Assets/NetRumble/Adapters/Xbox/XboxUsers.cs) names them from `XGameErr.h` of the GDK.

**Fix.** Follow the table. Search the log for the lines just before the code. They show the step that failed.

### Online play says "Online play is unavailable."

**Symptom.** Every online choice says "Online play is unavailable."

**Cause.** One of these:

- The PlayFab adapter or its multiplayer services did not start in this session of the game.
- The player has no PlayFab account, and PlayFab may not make one. The game lets PlayFab make an account only for a teen or an adult ([`AccountCreation.cs`](../Assets/NetRumble/Adapters/PlayFab/SignIn/AccountCreation.cs)). A child, or a user whose age group is unknown, signs in only to an account that exists.
- The multiplayer cleanup could not end safely. Then the message also asks you to restart the game.

**Fix.**

1. Search the log for the `NR-OUTCOME` lines of the start-up and of the account. They show the step that failed.
2. For the age group, use a test account of a teen or an adult.
3. Restart the game.

### Online play is not available yet

**Symptom.** An online choice says that an earlier step "has not finished, so online play is not available yet", or "The previous multiplayer operation is still finishing. Please try again."

**Cause.** The game ends one multiplayer operation before it starts the next. A slow leave or cleanup holds the next one.

**Fix.** Wait a few seconds, and try again. If the message stays, restart the game.

### The network goes away

**Symptom.** The main menu says "No connection - online play unavailable", or an online choice says "NetRumble cannot reach the network. Check your network connection, then try again."

**Cause.** The game reads the device's connection once a second ([`KitConnectivity.cs`](../Assets/NetRumble/Adapters/PlayFab/KitConnectivity.cs)). When the device is surely offline, the game starts no online attempt.

**Fix.** Check the network. Practice, the match history and the options still work without it.
When the connection comes back, the main menu says "Connection restored", and online play works again.

### Quick Match says that no queue is configured

**Symptom.** Quick Match says "Matchmaking is unavailable: no matchmaking queue is configured."

**Cause.** The matchmaking of the PlayFab adapter did not start in this session. Then the game has no queue, and Quick Match refuses each start ([`OnlinePlay.cs`](../Assets/NetRumble/Startup/OnlinePlay.cs)).

**Fix.** Check that **Matchmaking** is on in the PlayFab settings asset ([Configuration](configuration.md#the-playfab-settings-asset)).
Then search the start-up log for the step that failed, and restart the game.

### A score is not posted

**Symptom.** After an online match, the game says "Score N could not be posted.", or the board never shows your score.

**Cause.** One of these:

- The title does not let clients call `UpdateLeaderboardEntries`. The call fails with `0x89235472`, and the adapter reports `ClientAccessDenied`.
- The title has no leaderboard `GlobalScore`, or its settings differ.
- The score is not higher than your best. Then the game says so, and does not post it. This is by design.
- The match was Practice. Practice never posts a score.

**Fix.** In Game Manager, allow `UpdateLeaderboardEntries` in **Title settings > API Features**, and check the board ([Configuration](configuration.md#the-leaderboard)).

### Achievement reports fail

**Symptom.** The log shows failed reports for every achievement, with `0x8000FFFF` or `0x8000000B`.

**Cause.** The title's achievements are not published to the sandbox of the device. The player's achievement list is then empty, and every report fails. It looks like a code error, but it is not.

**Fix.** In Partner Center, publish the achievements of the title to the sandbox. Then sign in again.

### The friend list or the leaderboard does not change when you choose Refresh

**Symptom.** **Refresh** is turned off, or it shows the same rows again.

**Cause.** The game waits 30 seconds between two reads of the friend list, and between two reads of the leaderboard ([`FriendJoins.cs`](../Assets/NetRumble/Core/Online/FriendJoins.cs), [`PlayFabLeaderboards.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabLeaderboards.cs)).
XBOX services limit how often a game may call them.

**Fix.** Wait 30 seconds, then choose **Refresh** again.

### An XBOX profile card or invite window says "Something went wrong when loading this section"

**Symptom.** On a PC, the profile card of another player shows "Something went wrong when loading this section".
Or the XBOX window that invites friends shows the same error, or its search shows no one.

**Cause.** The PC copy is not registered, or it started from its `.exe` file and not from the Start menu.

**Fix.** Close the game.
Then register the folder and start the game, as [The main menu says that this copy is not registered](#the-main-menu-says-that-this-copy-is-not-registered) says.

## Building your own game with these patterns

These problems come from the GDK or the PlayFab SDK. NetRumble avoids them, but your own code can hit them.

| Symptom | Cause | Fix |
|---|---|---|
| The user add fails with `E_INVALIDARG`. | Under the simplified user model, the add refuses the option that allows UI. | Add the user only with `AddDefaultUserSilently`. |
| A PlayFab request with text outside ASCII fails. | The PlayFab Core, Services and Game Save calls of the sample take only printable ASCII text. | Give these calls only ASCII text. Check text from players first. |
| The main thread freezes for about 3 seconds after the main menu shows. | On a PC, the first load of a native library or the first start of a thread in a launch can wait. | Load the library on a thread that starts at start-up, and wait for it before the first call. |
| PlayFab services stay started after a script reload. | The SDK cannot cancel a call, and a reload removes the code of its callback. | Hold the reload with `EditorApplication.LockReloadAssemblies` until every call has ended. |

For more:

- [Configuration](configuration.md) for title and sandbox setup.
- [PlayFab SDK maintenance](sdk-maintenance.md) for the copy of the SDK.
- [Architecture](architecture.md) and [PlayFab in NetRumble](playfab.md) for the boundaries of the code.

## Where to find the logs

| Log | Where | What it holds |
|---|---|---|
| Editor log | The **Console** window, or `%LOCALAPPDATA%\Unity\Editor\Editor.log` | Play Mode, the build check and every build. |
| PC player log | `%USERPROFILE%\AppData\LocalLow\DefaultCompany\XBOX-Unity-NetRumble\Player.log` | Everything the player logs. The previous run is in `Player-prev.log`. |

The folder name comes from **Company Name** and **Product Name** in **Project Settings > Player**.
If you change them, the folder changes too.

Each step of an online flow writes one `NR-OUTCOME` line, such as `NR-OUTCOME account playfab-sign-in failed status=TimedOut`.
When a GDK call fails, the log line names its HRESULT.
Search the log for `NR-OUTCOME`, warnings and errors first. The last lines before a problem usually show the step that failed.

## Found something that is not here?

Check [Known issues](known-issues.md) for the limits of the sample.
If it is not there either, open an issue with the log lines around the problem and the steps to make it happen again.
