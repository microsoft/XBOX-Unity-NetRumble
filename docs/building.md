# Build and run NetRumble for Unity

This page takes you from a fresh clone to a running game.
You open the project in the Unity Editor, set up the PC for XBOX sign-in, play Practice and online, and then build and run a PC player.
Every step on this page uses the Unity Editor and the Windows desktop.
[Console](console.md) covers XBOX Series X|S and XBOX One.

- [What you need](#what-you-need)
- [Open the project](#open-the-project)
- [Set up the PC for XBOX sign-in](#set-up-the-pc-for-xbox-sign-in)
- [Play in the Editor](#play-in-the-editor)
- [Play online in the Editor](#play-online-in-the-editor)
- [Why build a player?](#why-build-a-player)
- [Build a PC player](#build-a-pc-player)
- [Run the PC player](#run-the-pc-player)
- [Register the PC player](#register-the-pc-player)
- [Build a release player](#build-a-release-player)
- [The build record](#the-build-record)
- [Check each change](#check-each-change)
- [Build for console](#build-for-console)
- [Make a package](#make-a-package)

## What you need

| What | Why |
|---|---|
| Windows, 64-bit | The GDK and the PC player run on Windows only. |
| The [Microsoft GDK](https://github.com/microsoft/GDK/releases), edition 260400 (April 2026), with the PC parts (the GRDK). | Unity's GDK packages and the PlayFab SDK copy their native libraries from the installed GDK. The project builds with this edition only ([The GDK edition](#the-gdk-edition)). Read [GDK editions without a GRDK registry key](#gdk-editions-without-a-grdk-registry-key) before you install GDK 2610 or a later edition. |
| [Unity Hub](https://unity.com/download) and Unity **6000.3.25f1**, with Windows Build Support | [`ProjectSettings/ProjectVersion.txt`](../ProjectSettings/ProjectVersion.txt) names this version. See [Choose a Unity version](#choose-a-unity-version). |
| Windows Build Support (IL2CPP) | For IL2CPP players, and for the [checks of each change](#check-each-change), which read its class libraries. A [release player](#build-a-release-player) is always an IL2CPP player. |
| The Visual Studio C++ tools | Only for IL2CPP players. |
| Git, on the `PATH` | To clone the repository, and for the [checks of each change](#check-each-change). The repository holds its own copy of the PlayFab SDK for Unity, so the Package Manager needs no Git. |
| PowerShell 7 or Windows PowerShell 5.1, and the .NET 8 SDK, 8.0.400 or later | Only for the [checks of each change](#check-each-change). [`global.json`](../global.json) selects the SDK. |
| A PC set to the sandbox `XDKS.1`, and an XBOX test account of that sandbox | Every build signs in an XBOX user before any play, also in the Editor and for Practice. The sign-in, online play, saves, achievements and leaderboards use the sample title in that sandbox. |

NetRumble for Unity is the Unity version of [XBOX Godot NetRumble](https://github.com/microsoft/XBOX-Godot-NetRumble).
It uses the same XBOX title and the same game rules.
To use your own title, follow [Configuration](configuration.md).

### Choose a Unity version

- Use Unity 6000.3.25f1, the version in [`ProjectVersion.txt`](../ProjectSettings/ProjectVersion.txt). Unity Hub offers it when you add the project.
- The project supports Unity 6000.3.25f1 only. Another version can fail to build. When you open the project with another version, Unity asks to change the project's version.
- The [checks of each change](#check-each-change) use the exact version of `ProjectVersion.txt`. They compile with the compiler of that install, and they run the unit tests with that Editor.
- A console build needs an Editor with the XBOX console modules, and a GDK edition that those modules support. [Console](console.md) names the versions and the known limits of the console build.

## Open the project

1. Clone the repository into a folder whose path has 75 characters or fewer, such as `C:\src\XBOX-Unity-NetRumble`.
   Some files of the PlayFab SDK copy have long paths, and Git for Windows cannot write a file whose full path is longer than about 256 characters ([Troubleshooting](troubleshooting.md#git-says-filename-too-long)).
2. Open Unity Hub. Choose **Add > Add project from disk**, and pick the repository root. It is the folder that holds `Assets`, `Packages` and `ProjectSettings`.
3. Open the project with Unity 6000.3.25f1.

The first open takes a few minutes. Unity does these things for you:

- The Package Manager reads [`Packages/manifest.json`](../Packages/manifest.json). It gets Unity's GDK packages, the Input System, uGUI and the other packages from the Unity registry. It takes the PlayFab SDK for Unity (`microsoft.playfab.sdk`) from the copy in `Packages/microsoft.playfab.sdk`.
- Each time the Editor loads the project, Unity's GDK package and the PlayFab SDK copy the GDK libraries into `Assets/Plugins/GDK`. They take the libraries of the edition that `Assets/Plugins/GDK/GdkEdition.json` names. Git tracks that file, and ignores the libraries, because each PC copies them from its own GDK.

When the Console shows no compile error, the project is ready.

Unity's GDK package can warn that the GDK edition in `Assets/Plugins/GDK/GdkEdition.json` is newer than the one it recommends.
The project still works with that warning.

### The GDK edition

The project builds with one GDK edition: 260400.
[`Assets/Plugins/GDK/GdkEdition.json`](../Assets/Plugins/GDK/GdkEdition.json) names it, and Git tracks that file.
The console modules of Unity ask for the same edition ([Console](console.md#the-gdk-edition)).
A PC that makes a validated [package](#make-a-package) must have edition 260400 with its PC parts.

Three things can give you the libraries of another edition:

- When edition 260400 is not installed, the PlayFab SDK changes `GdkEdition.json` to another installed edition each time the Editor loads the project. Then `git status` shows the file as changed. The [release build](#build-a-release-player) and the [package script](#make-a-package) refuse a build of that edition, unless you name the edition on purpose (below).
- The PlayFab SDK copies a library only when it is missing. After a change of edition, some libraries can still be the files of the old edition.
- The PlayFab SDK copies the libraries only while the Editor runs. A batch Editor that you start with `-quit` copies nothing.

Check the GDK setup of your PC:

```powershell
.\tools\gdk-setup\Test-GdkSetup.ps1
```

The script changes nothing. It prints each problem with the steps to fix it, and it ends with `RESULT PASS` or `RESULT WARN`.
[`tools/build.ps1`](../tools/build.ps1) runs it too, and only warns.

After a pull that changes or adds `Assets/Plugins/GDK/GdkEdition.json`, update the libraries.
If you are not sure, do the steps. The script changes nothing.

1. Close the Unity Editor.
2. Run `.\tools\gdk-setup\Test-GdkSetup.ps1`.
3. Delete each library file that the script names.
4. Open the project in the Editor, and wait until the import ends.
5. Run `.\tools\gdk-setup\Test-GdkSetup.ps1` again. It shows `RESULT PASS`.

Play mode does not check the libraries, so it can run with the libraries of two editions.

To build with another installed edition on purpose:

1. Close the Unity Editor.
2. Write the edition in `Assets/Plugins/GDK/GdkEdition.json`, for example `{ "GdkEdition": 260402 }`. Do not commit this change.
3. Run `.\tools\gdk-setup\Test-GdkSetup.ps1 -GdkEdition 260402`. Delete each library file that it names.
4. Open the project in the Editor, and wait until the import ends.
5. Run the script of step 3 again. It shows `RESULT PASS`.

A build with another edition is not validated.
The Editor and the development builds only warn about it.
A [release build](#build-a-release-player) refuses it, unless you add `-netRumbleGdkEdition 260402` to its command line.
The release build manifest then says that the edition is not the validated one.
To package that build, add `-GdkEdition 260402` to the package script too ([Make a package](#make-a-package)).
To go back, close the Editor, run `git restore Assets/Plugins/GDK/GdkEdition.json`, and do steps 3 to 5 without `-GdkEdition`.

If something else goes wrong, see [Troubleshooting](troubleshooting.md).

### GDK editions without a GRDK registry key

The manifest takes GDK Discovery (`com.unity.microsoft.gdk.discovery`) 1.3.0 from the Unity registry.
Unity's GDK package uses it to find the installed GDK editions.
Each edition has a registry key, `HKLM\SOFTWARE\WOW6432Node\Microsoft\GDK\<edition>`.
Under it, editions 260400 and 260402 have a `GRDK` key.
GDK 2610 (edition 261000) installs only the simplified layout by default.
Then it has `PCDev` and `XboxDev` keys and no `GRDK` key, with or without the XBOX extensions.
Opting into the legacy layout during installation adds the `GRDK` key.
Discovery 1.3.0 reads the `GRDK` key with no check, so it throws a null reference in `GdkRegistryData.GetGDKData`.

When this happens:

- The PlayFab SDK logs "Error getting GDK path", "No GDK installations found on this machine" and "GDK path is null or empty".
  Those messages do not mean that no GDK is installed.
  The SDK copies no library, so `Assets/Plugins/GDK` has no `Party.dll`, and `Assets/Plugins/ConsoleGDK` stays empty.
- Unity's console module has its own copy of Discovery, with the same fault.
  It then says that the console edition is not installed, even when it is:
  "The required GDK for the platform extension Xbox Series X|S is not installed".
  So no console build works.

Pinning the edition in `Assets/Plugins/GDK/GdkEdition.json` does not help, because Unity's GDK package always reads the list of installed editions.
[`tools/gdk-setup/Test-GdkSetup.ps1`](../tools/gdk-setup/Test-GdkSetup.ps1) names each edition without a `GRDK` key.

No released fix exists yet. Use one of these fixes:

- Opt into the legacy layout when installing GDK 2610. This adds the `GRDK` key, so Discovery works.
  Microsoft has deprecated the legacy layout and removes it from the installer in the April 2027 GDK
  ([GDK header and library directory structure](https://learn.microsoft.com/gaming/gdk/docs/gdk-dev/pc-dev/overviews/gdk-new-layout)).
- Or do not install such an edition on a PC that builds the game. If it is installed, uninstall it.
  Adding the XBOX extensions without the legacy layout does not help.

A fixed Discovery package fixes the Editor and PC builds only.
The console module keeps its own copy of Discovery.
So console builds also need a Unity version whose console module has the fix.

### Test a change to the PlayFab SDK

To test a change to the SDK, change the files of the copy in `Packages/microsoft.playfab.sdk`.
The Editor and every player that it builds use the changed files.
[`tools/build.ps1`](../tools/build.ps1) fails while the folder has a change that no commit has.
[SDK maintenance](sdk-maintenance.md#how-to-test-a-change-to-the-sdk) explains where the change goes, and how to remove it.

### The TextMeshPro resources

The screens use the TextMeshPro inside `com.unity.ugui` 2.0.0.
`Assets/TextMesh Pro/` holds TextMeshPro's Essential Resources from that package, unchanged: the settings asset, the shaders, the LiberationSans font assets and the EmojiOne sprites.
TextMeshPro needs its settings asset and its shaders to draw any text.

Do not edit these files.
To import them again, for example after an update of uGUI, choose **Window > TextMeshPro > Import TMP Essential Resources**.
[`THIRD-PARTY-NOTICES.md`](../THIRD-PARTY-NOTICES.md) gives their licenses.

[`GameFonts.cs`](../Assets/NetRumble/Screens/GameFonts.cs) makes the font of the screens from Segoe UI, the Windows font.
When it cannot make Segoe UI, LiberationSans SDF draws the text, and the Editor and development builds log a warning.

## Set up the PC for XBOX sign-in

The GDK reads the PC's sandbox and the user of the Xbox app when the game signs in.
Set both once, before you play in the Editor or in a player.

1. **Set the sandbox.** Open a GDK command prompt as administrator (in the Start menu, under Microsoft GDK), and run `XblPCSandbox /set XDKS.1`. `XDKS.1` is the sandbox that `SandboxIds` names in [`MicrosoftGameConfig.mgc`](../Assets/GameConfig/MicrosoftGameConfig.mgc). Run `XblPCSandbox /retail` to go back to the retail sandbox.
2. **Sign in to the Xbox app.** Open the Xbox app. Sign out, then sign in with a test account of that sandbox. Do this after each change of the sandbox.

> [!IMPORTANT]
> NetRumble uses the simplified user model of the GDK (`AdvancedUserModel` is `false` in the game configuration).
> The game signs in the user of the Xbox app, and it asks the player nothing.
> When no usable account is signed in to the Xbox app, the platform can close the game before it shows an error.
> On PC, a sign-out in the Xbox app ends the game at once with `E_GAMEUSER_SIGNED_OUT`.
> If the game closes right after the sign-in starts, do steps 1 and 2 again. [Troubleshooting](troubleshooting.md) has the details.

## Play in the Editor

Every build, the Editor too, signs in an XBOX user and loads the XBOX saves before any play.
No build has an offline sign-in.
So do the steps of [Set up the PC for XBOX sign-in](#set-up-the-pc-for-xbox-sign-in) first.

1. Make sure that **Windows** is the active platform in **File > Build Profiles**.
2. Open any scene. The empty start scene [`Assets/NetRumble/Scenes/Start.unity`](../Assets/NetRumble/Scenes/Start.unity) is enough, because the game starts itself from [`StartupHook.cs`](../Assets/NetRumble/Startup/StartupHook.cs).
3. Press **Play**. The sign-in screen says "Press any key or button to continue".
4. Press any key. The sign-in screen names each step: the XBOX account, PlayFab, and then your saves. Then the main menu shows your gamertag.
5. Choose **Practice**. The lobby shows.
6. Pick a ship, its colour and the number of bots. The lobby starts with 2 bots, and you can pick from 0 to 7. The lobby keeps your choices in your settings.
7. Press **Space**, or **X** on a gamepad, to get ready.

The match starts after a countdown of 5 seconds.
The first player with 5 points wins.
If nobody gets 5 points, the best score after 10 minutes wins.

Every build shows the same sign-in screen ([`AcquireUserScreen.cs`](../Assets/NetRumble/Screens/Menus/AcquireUserScreen.cs)).
In a development player, [`--practice`](#options-for-development-players) starts the XBOX sign-in for you, and then Practice.
When the PC cannot reach PlayFab, the sign-in goes on with the XBOX user and the saves alone, and Practice still works ([`SignInServices.cs`](../Assets/NetRumble/Startup/SignInServices.cs)).

### Controls

On the menus, the arrow keys, the left stick or the D-pad move the focus.
**Enter**, the keypad's **Enter**, **Space** or **A** chooses, and **Escape** or **B** goes back.
The mouse works too.
In a PC player, **Alt+Enter** switches between full screen and a window.

| Action | Keyboard and mouse | Gamepad |
|---|---|---|
| Fly | W, A, S, D | Left stick |
| Aim and fire | Arrow keys | Right stick |
| Aim and fire at a point | Hold the left mouse button | — |
| Drop a mine | Space | Right trigger |
| Get ready in the lobby | Space | X |
| Mute or unmute your microphone in an online lobby | T | Y |
| Leave the lobby | Escape | B |
| Open the chat in a match | T | Y |
| Open or close the game menu in a match | Escape | Start |
| Open or close Options | F1 | View button |
| Suspend the game, and resume it (Editor and development players) | F9 | — |

Options opens after sign-in.
**Controls**, in Options, the main menu or the game menu, changes the bindings of a match ([`ControlRemapping.cs`](../Assets/NetRumble/Game/Input/ControlRemapping.cs)).
The menu keys, F1 and the View button stay fixed, so you can always reach the menus.

F9 suspends the game as a console would, and F9 again resumes it.
A suspend ends the match and releases the saves, and the resume loads them again.

## Play online in the Editor

In Play mode, Unity's GDK package starts the Xbox Gaming Runtime with the game configuration that the GDK settings name for the active build target.
[`Assets/GDKSettings.asset`](../Assets/GDKSettings.asset) names [`MicrosoftGameConfig.mgc`](../Assets/GameConfig/MicrosoftGameConfig.mgc) for Windows.

Sign in as in [Play in the Editor](#play-in-the-editor).
The sign-in screen names each step: the XBOX account, PlayFab, and then your saves.
Then the main menu shows your gamertag, and online play and Leaderboards work.
[Platform services](platform-services.md) explains each step of the sign-in.

One PC is one XBOX player, so a second player needs a second PC or a console ([Multiplayer](multiplayer.md)).
When the runtime cannot start, the Console says why, and the sign-in fails, so no play mode starts.
When the Console asks you to restart the Editor, restart it.

> [!WARNING]
> **Voice Chat Transcription**, in **Options**, is **Platform Default** for a new profile, so transcription can be on.
> If the game closes in an online lobby or match, set Voice Chat Transcription to **Off** ([Known issues](known-issues.md)).

## Why build a player?

The Editor is the fastest way to learn and to change the code.
Build a player when you want to:

- Run the game as it ships, with `MicrosoftGame.config` next to the `.exe`.
- Play on a second PC, so that two XBOX players can meet online.
- Accept an invitation from the Xbox shell. Windows starts the [registered](#register-the-pc-player) game, not the Editor.
- Make a [package](#make-a-package).
- Build for console. The console path always starts from a build.

## Build a PC player

A PC player of NetRumble is a GDK player: **Build for Microsoft GDK** is on for Windows in [`Assets/GDKSettings.asset`](../Assets/GDKSettings.asset).
The build writes the game configuration next to the game as `MicrosoftGame.config`.
The player uses Mono by default.
To build with IL2CPP, change **Scripting Backend** in **Edit > Project Settings > Player > Other Settings**.

You can build from the Editor or with a batch command.

### From the Editor

1. Choose **File > Build Profiles**.
2. Select the **Windows** platform. If it is not the active platform, choose **Switch Platform**.
3. Check that the scene list holds `Assets/NetRumble/Scenes/Start.unity`.
4. Turn on **Development Build** if you want the [development options](#options-for-development-players) and more logs.
5. Choose **Build**, and pick a new, empty folder outside the project.

### With a batch command

[`DevelopmentBuild.cs`](../Assets/NetRumble/Editor/Build/DevelopmentBuild.cs) builds a development player with one command and no window.
It has no menu item.
Start Unity Hub and sign in first: the Editor takes its license from Unity Hub, and without it the Editor ends with exit code 198 and "No valid Unity Editor license found".

Run this from the repository root, with a new or empty folder outside `Assets`:

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.3.25f1\Editor\Unity.exe" -batchmode -projectPath . -buildTarget Win64 `
  -executeMethod NetRumble.Editor.Build.DevelopmentBuild.Run `
  -netRumbleDevelopmentOut <new folder> -logFile <log file>
```

Leave out `-quit`. The method ends the Editor itself: with exit code 0 when it built the player, and with 1 when it refused or failed.
The log lists every problem at once.
The method refuses to build when:

- The command line has `-quit`.
- **Build for Microsoft GDK** is off for Windows, or the active build target is not Windows x64.
- The scripting defines of the Windows player lack `MICROSOFT_GDK_SUPPORT`.
- The GDK settings make a package or install it on this PC.
- A build profile is active, **Create Visual Studio Solution** is on, the scene list has no enabled scene, or the product name cannot name the executable.
- The [build check](#the-build-check) finds a problem.
- The game configuration has a bad version, names another executable, or names a missing shell image.
- The output folder is not new or empty, or it is inside `Assets`.

Then the method waits until the GDK libraries in `Assets/Plugins/GDK` stay the same for 15 seconds, and until Unity Search has made its indexes ([`GdkLibraryWait.cs`](../Assets/NetRumble/Editor/Build/GdkLibraryWait.cs)).
Unity's GDK package copies those libraries after the Editor loads, so a build that does not wait can lack them.
The wait ends after 600 seconds at most.
The first build in a new clone takes longer, because Unity Search indexes the whole project.
After the wait, the method refuses the build when `Assets/Plugins/GDK` has no `Party.dll`.
The PlayFab SDK's Editor tool copies that file from the GDK only when GDK Discovery works, and a GDK edition without a GRDK registry key stops Discovery ([GDK editions without a GRDK registry key](#gdk-editions-without-a-grdk-registry-key)).
The release build method does the same check.

### The build check

Before Unity builds a GDK player, NetRumble's build check reads the XBOX game configuration and the PlayFab settings ([`ConfigurationBuildCheck.cs`](../Assets/NetRumble/Editor/Build/ConfigurationBuildCheck.cs)).
It runs on every route: the Editor's **Build** button, the batch methods and the console builds.
When a setting is wrong, the check stops the build, and the Console lists every problem.
The check changes no file.

| Rule | What the build needs |
|---|---|
| The values | The game configuration has the `Name`, `Publisher` and `Version` of `Identity`, a `StoreId`, a `TitleId` of 8 hexadecimal digits, an `MSAAppId`, and the extended attributes `Scid` and `SandboxIds`. No value is a placeholder of Unity's GDK tools, such as `FFFFFFFF` or `PleaseChangeMe`. |
| The user model | `AdvancedUserModel` is set. With `false`, the configuration also has `configVersion="1"`, a `TitleId` and an `MSAAppId`. |
| The importer's copy | The `.meta` file of the game configuration holds a copy of its values. Each value of the copy equals the value in the file. So edit the values in the Inspector of the asset, then press **Apply** ([The importer's copy](configuration.md#the-importers-copy-in-the-meta-file)). |
| The PlayFab settings | The project has one PlayFab settings asset, [`PlayFabAdapterSettings.asset`](../Assets/NetRumble/Adapters/PlayFab/Resources/NetRumble/PlayFabAdapterSettings.asset), and its values are valid: a title ID, the log level and the pool sizes. |

On a pass, the log says "NetRumble build check: the game configuration, the importer's copy of it and the PlayFab adapter settings pass."
For a build that does not target the GDK, the log says that the check did not run.
[Configuration](configuration.md) explains each value.

### What the build makes

The output folder holds:

- `XBOX-Unity-NetRumble.exe` and its folder `XBOX-Unity-NetRumble_Data`.
- `MicrosoftGame.config`.
- The five shell images and `Resources.pri`, which [registration](#register-the-pc-player) needs. The build copies them from [`Assets/GameConfig`](../Assets/GameConfig), because **Shell Visuals Mode** is **Copy Only** for Windows in the GDK settings.
- With the batch method, the [build record](#the-build-record) `netrumble-build.json`.

Each GDK build also writes `Assets/GDKSettings.cs`, a script with the title ID and the SCID.
Git ignores it.
Delete it and its `.meta` file before you run the [checks of each change](#check-each-change), because the Editorless build stops on a script outside every assembly definition.

## Run the PC player

1. Do the steps of [Set up the PC for XBOX sign-in](#set-up-the-pc-for-xbox-sign-in).
2. Start the game. Use the Start menu after you [register](#register-the-pc-player) it, or run `XBOX-Unity-NetRumble.exe` from the output folder.
3. Press any key or button at "Press any key or button to continue".

The sign-in screen names each step: the XBOX account, PlayFab, and then your saves.
Then the main menu shows your gamertag.
The bottom right corner of the main menu shows a build line with the build ID and the network protocol version, so a player can name the build in a report.

A PC player that does not have the identity of a registered package shows the warning "XBOX features may be limited" once on the main menu.
The game asks Windows whether its own process has a package identity ([`XboxPackageIdentity.cs`](../Assets/NetRumble/Adapters/Xbox/XboxPackageIdentity.cs)).
Close the warning, or [register the player](#register-the-pc-player).

### Find the logs

A PC player writes its log to:

```text
%USERPROFILE%\AppData\LocalLow\DefaultCompany\XBOX-Unity-NetRumble\Player.log
```

The folder names come from the company name and the product name in the Player settings.
The game writes one `NR-OUTCOME` line for each step of its start, its sign-in, its screens and its end, for example `NR-OUTCOME account playfab-sign-in worked ms=1840`.
These lines hold status names, codes, counts and times, never a name, an ID or a path.
When something fails, search the log for those lines, warnings and errors first.

### Options for development players

A development player reads these options from its command line.
A release player ignores them, and says so in its log.
[`StartupArguments.cs`](../Assets/NetRumble/Startup/StartupArguments.cs) names them.

| Option | What it does |
|---|---|
| `--practice` | Starts the XBOX sign-in, and then Practice, for you. The sign-in needs the test account and the sandbox of [Set up the PC for XBOX sign-in](#set-up-the-pc-for-xbox-sign-in), as in every build. Practice needs no PlayFab sign-in. |
| `--quick-signin` | Starts the XBOX sign-in at once. |
| `--mask-identity` | Shows each player's name, and the sandbox in a message, as `X` characters, so a screenshot holds no identity. |
| `--match-seconds <n>` | Gives each match a time limit of n seconds, from 30 to 600, in place of 10 minutes. In an online match, give every player the same value. |
| `--simulate-offline <n>` | Makes the game act as if the device had no network for n seconds after the start, from 1 to 3600. It cuts no network. |

[`DevelopmentStartup.cs`](../Assets/NetRumble/Development/Startup/DevelopmentStartup.cs) and [`SimulatedOutage.cs`](../Assets/NetRumble/Development/Startup/SimulatedOutage.cs) use them.

### The PC window

A new profile starts in full screen, at the display's native size.
In a window, the game fits a 16:9 size inside the work area of the display, and it centres the window.
To choose a window size, start the game once with `-screen-width 1280 -screen-height 720`, or another size.
**Alt+Enter** switches between full screen and a window.
The player declares PerMonitorV2, so Windows does not stretch it for the display's scale.
`SettingsEffects.WindowDisplay` in [`SettingsEffects.cs`](../Assets/NetRumble/Startup/SettingsEffects.cs) owns these rules.
[Known issues](known-issues.md) lists their known limits.

## Register the PC player

The player runs without registration, but some XBOX features need the identity of a registered package.
Without it, XBOX profiles and invitations may not work.
Register the output folder so that:

- Windows starts the game when you accept an invitation from the Xbox shell.
- The Start menu shows the game, with its images.

Close the game. Then open a GDK command prompt, and run:

```text
wdapp register "<output folder>"
wdapp list
```

`wdapp list` shows the registered package and its app ID.
Start NetRumble for Unity from the Start menu, not from the `.exe` in the folder.
A direct start of the `.exe` can lack the package identity, even after registration.
Windows runs the game from the folder itself, so a new build into the same folder needs no new registration, unless the game configuration changes.

To remove the registration, run `wdapp unregister` with the package name that `wdapp list` shows.

Registration needs the shell images and `Resources.pri` next to the `.exe`.
The [build](#what-the-build-makes) copies them.

The game configuration uses the package identity of XBOX Godot NetRumble (`41336MicrosoftATG.GodotNetRumble`), so only one of the two games can be installed or registered at a time ([Known issues](known-issues.md)).

## Build a release player

[`ReleaseBuild.cs`](../Assets/NetRumble/Editor/Build/ReleaseBuild.cs) builds the player of a PC package.
A release player is always an IL2CPP player.
The method sets IL2CPP for its build, and then gives the Player settings their own backend back.
So it needs Windows Build Support (IL2CPP) and the Visual Studio C++ tools.

Run it from the repository root, with Unity Hub running and a new or empty output folder:

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.3.25f1\Editor\Unity.exe" -batchmode -projectPath . -buildTarget Win64 `
  -executeMethod NetRumble.Editor.Build.ReleaseBuild.Run `
  -netRumbleReleaseOut <new folder> -logFile <log file>
```

Leave out `-quit`.
The method has the refusals of the [development build](#with-a-batch-command), and these too:

- IL2CPP's C++ configuration is Debug.
- The scripting defines hold `DEVELOPMENT_BUILD`, `UNITY_EDITOR`, `DEBUG` or `UNITY_INCLUDE_TESTS`. These defines turn on development code.
- The version of the game configuration is not four numbers from 0 to 65535 with a last number of 0.
- An image of the shell visuals is missing.
- Git gives no commit for the project.
- `GdkEdition.json` names another edition than the commit, and the command line does not name that edition after `-netRumbleGdkEdition` ([The GDK edition](#the-gdk-edition)).
- A library that the PlayFab SDK needs is missing from `Assets/Plugins/GDK`, or a library there is not the file of the edition. No option turns this check off. Run `.\tools\gdk-setup\Test-GdkSetup.ps1` for the steps that fix it.

The development build only warns about the last two problems.

The method builds with `CleanBuildCache` and `StrictMode`, and never with a development, debugging, profiling or test option.
It turns off **Copy PDB files** for the build, and then gives the Editor its own value back.
The output folder gets:

| Path | What it holds |
|---|---|
| `player/` | `XBOX-Unity-NetRumble.exe`, its data folder, `MicrosoftGame.config`, the shell images with their `en-US` copies, `Resources.pri` and the [build record](#the-build-record). It also holds IL2CPP's folder `XBOX-Unity-NetRumble_BackUpThisFolder_ButDontShipItWithYourGame`. Keep that folder for debugging, but never ship it. |
| `release-build.json` | The build manifest, schema version 4: the commit, whether the working tree was clean and its changed paths, the Unity version, the version of Unity's GDK tools, the GDK edition that the build used, whether it is the validated edition, the SHA-256 of each GDK library, the build GUID, the build options, the scripting backend, the shell visuals, the identity, the executable and the PlayFab SDK. It holds no path. |

The method writes the record and the manifest only when the whole build succeeds.

## The build record

Each batch build method writes the build record `netrumble-build.json` next to the executable ([`BuildRecord.cs`](../Assets/NetRumble/Editor/Build/BuildRecord.cs)).
It says which method built the player, from which commit, and with which build GUID.
It holds no path of your PC and no identity.

| Field | Value |
|---|---|
| `tool` | The build method that made the player |
| `schemaVersion` | The version of the fields: 4, or 5 for a console development build |
| `kind` | `development` or `release` |
| `commit` | The full commit of `HEAD` when the build started, or empty when Git gave none |
| `commitRead` | True when Git gave the commit and the state of the working tree |
| `commitProblem` | Empty, or why Git gave no commit |
| `workingTreeClean` | True when Git listed no changed and no new file |
| `buildGuid` | The GUID of the build, as 32 hexadecimal digits. The build line of the main menu shows the same value. |
| `unityVersion` | The version of the Editor that built the player |
| `builtUtc` | The time of the build, in UTC |
| `playFabSdk` | The PlayFab SDK that Unity used: its source, the Git commit of a Git package, and the Git tree ID of the copy in `Packages/microsoft.playfab.sdk` as `hash` |

A console record has more fields: the changed paths, the state of `.git/info/exclude`, and the packages that Unity resolved.
A release build always has a commit, because it refuses to build without one.

## Check each change

These checks need no Unity window.
Run them from the repository root before you commit.

| Check | Command | What it does |
|---|---|---|
| Every static check | `pwsh -NoProfile -File tools/build.ps1` | Runs each check below, and more. Exit codes: 0 pass, 1 a check failed, 2 a setup problem. |
| The Editorless build | `pwsh -NoProfile -File tools\unity-build\Invoke-UnityBuild.ps1 -OutputDir out\unity-build` | Compiles every assembly of the project with Unity's compiler, without the Editor. A warning in a `NetRumble.*` assembly fails it. The report is in `out\unity-build\report\build-report.md`. |
| The `.meta` files | `pwsh -NoProfile -File tools\unity-meta\Update-UnityMeta.ps1 -Root Assets` | Makes the `.meta` file of each new script, assembly definition, folder, Markdown file and shader. Add `-Check` to compare with no change. |
| The unit tests | **Window > General > Test Runner > EditMode > Run All** | Runs the NUnit tests of [`Assets/NetRumble/Tests/EditMode`](../Assets/NetRumble/Tests/EditMode). |

[`tools/build.ps1`](../tools/build.ps1) runs these steps:

- It checks that no C# file names the console define, that only allowed files name `DEVELOPMENT_BUILD`, and that no line of C# in `Assets/NetRumble` is longer than 120 characters.
- It checks that the copy of the PlayFab SDK is the one that `tools/release-dependencies.json` records, with no change that no commit has.
- It runs the Editorless build with Microsoft.Unity.Analyzers on the PlayFab adapter.
- It checks that the release build holds no development code.
- It runs the allocation gate, which fails when a hot path of the game can make garbage.
- It runs the EditMode tests in a batch Editor. It skips them with `-SkipEditModeTests`, when no Editor of the project's version is installed, or when an Editor has the project open. The results go to `tools/unity-build/out/editmode-tests/results.xml`.

[Repository checks](../tools/repository-checks.md) explains each check and how to fix a failure.

The Editorless build is a static check, not a Unity build.
It runs no IL post-processors and no source generators, and it makes no player.
Its first run needs access to `https://packages.unity.com`.

The `.meta` tool does not make the `.meta` file of a texture, a sound or a scene.
Let the Editor import a new file of these types first.

### The shader check

[`ShaderCheck.cs`](../Assets/NetRumble/Game/Editor/ShaderCheck.cs) compiles NetRumble's two shaders, `NetRumble/Sprite` and `NetRumble/LitBody`, for Direct3D, with no player build:

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.3.25f1\Editor\Unity.exe" -batchmode -quit -projectPath . -buildTarget Win64 `
  -executeMethod NetRumble.Game.Editor.ShaderCheck.Run -logFile <log file>
```

It writes `Logs/shader-check.txt`.
The Editor exits with 0 when each variant compiles with no error and no warning, and with 1 otherwise.

## Build for console

A console build needs a Unity Editor with the XBOX console modules, the console GDK and two console packages.
Only licensed XBOX developers get them.
[Console](console.md) explains the steps.

## Make a package

You do not need a package to run or test the sample.
A registered loose build runs as the game.
You need a package to install the game the way players get it.

The GDK settings of this project make no package: **Create Package** and **Sideload Package** are off.
The [release build](#build-a-release-player) refuses to build when they are on.
The script [`tools/package/New-PcPackage.ps1`](../tools/package/New-PcPackage.ps1) makes the package of a release build with `makepkg`, the packaging tool of the GDK.

Run it from the repository, at the commit of the build, with a clean working tree:

```powershell
pwsh -NoProfile -File tools\package\New-PcPackage.ps1 -BuildFolder <release build folder> -OutputFolder <new folder> -TestKey
```

The script checks the build, runs the release check, leaves out the folders that must not ship, and checks each file of the layout.
Then it runs `makepkg validate` and `makepkg pack`, and it fails unless the Submission Validator says Success.
The package is in the folder `package` of the output folder.

The script refuses a build of another GDK edition than the validated one.
To package such a build on purpose, add `-GdkEdition` with the edition of the build, for example `-GdkEdition 260402`.
Then `Assets/Plugins/GDK/GdkEdition.json` may be the only change of the working tree ([The GDK edition](#the-gdk-edition)).

The release check builds the code with the Unity install in the Unity Hub folder.
If Unity is installed in another folder, add `-UnityDataDir` with its `Editor\Data` folder.

`-TestKey` signs the package with makepkg's well-known test key, so you can install it on your own PC with `wdapp install`.
Every devkit and development PC knows that key, so the package and its upload are not protected.
For a package that you submit, the GDK recommends a stable key: add `-KeyFile` with your own key from `makepkg genkey`.
Keep the key file outside the repository, the build folder and the output folder. The script refuses it there.
Exit codes: 0 when the package is made and the validator says Success, 1 when a check or a `makepkg` step fails, 2 for a setup problem.
