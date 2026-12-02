# Build for XBOX consoles

This page explains how to build NetRumble for Unity for XBOX Series X|S and XBOX One, and how to run it on a development kit (devkit).
Read [Build and run](building.md) first. The PC build is the main path of this sample, and most of what that page says holds on console too.

- [Who can build for console](#who-can-build-for-console)
- [Known limits](#known-limits)
- [Add the console packages to your copy](#add-the-console-packages-to-your-copy)
- [What differs on console](#what-differs-on-console)
- [Check that the console code compiles](#check-that-the-console-code-compiles)
- [Build a console player](#build-a-console-player)
- [Run on a devkit](#run-on-a-devkit)
- [XBOX One](#xbox-one)
- [Where the console code lives](#where-the-console-code-lives)
- [Related pages](#related-pages)

## Who can build for console

A console build needs tools that only licensed XBOX developers get.
Without them, you can still read the console code, but you cannot compile or build it.

You need:

- **A Unity Editor with the console build modules.** Unity gives these modules to licensed XBOX developers. `GameCoreScarlettSupport` builds for XBOX Series X|S (build target `GameCoreXboxSeries`), and `GameCoreXboxOneSupport` builds for XBOX One (build target `GameCoreXboxOne`). [`netrumble-console-overlay.json`](../tools/console-overlay/netrumble-console-overlay.json) names the Editor version of the console build (`unityEditor`): 6000.3.25f1, the version of the project.
- **The Microsoft GDK with its XBOX extensions (the GXDK).** The console modules of Unity 6000.3.25f1 ask for GDK edition 260400, the edition of the project. The console overlay can use another installed edition on request ([below](#the-gdk-edition)).
- **Two console packages from Unity's XBOX forum:**

  | Package | Version | Why the console build needs it |
  |---|---|---|
  | `com.unity.microsoft.gdk.tools.xbox` (Microsoft GDK Tools for XBOX) | 1.0.6 | It registers XBOX Series X\|S and XBOX One with Unity's GDK tools. It writes the console's `MicrosoftGame.config` from the game configuration. It needs `com.unity.microsoft.gdk.tools` 1.6.0 or later. The project has 1.7.0. |
  | `com.unity.inputsystem.gxdk` (GXDK Input System) | 1.0.3 | It gives the Input System the console gamepad. It needs `com.unity.inputsystem` 1.12.0 or later. The project has 1.20.0. |

- **A devkit** in Developer Mode, on the same network as your PC, and the GDK's `xbapp` tool.

The console packages are not in the shared [`Packages/manifest.json`](../Packages/manifest.json).
A PC without console access cannot resolve them, so the shared manifest never names them.
So the PC build and every [check of each change](building.md#check-each-change) stay the same for everybody.

The console build needs no Game Core render pipeline package, because NetRumble uses Unity's Built-in render pipeline.

## Known limits

- The console build of this sample is a reference, not a certified title. Check your console player on a devkit with Unity 6000.3.25f1 and GDK edition 260400, the versions of the project, before you depend on it.
- The project has no XBOX One settings, so the console build methods refuse an XBOX One player. [XBOX One](#xbox-one) tells you what to add before you build for it. Then check the XBOX One player on a devkit, with the XBOX One file of the [GDK edition override](#the-gdk-edition).
- On a console, an online game can end early when the console stops getting lobby updates. **Host Match** with a join code is the most reliable way for players to meet. [Known issues](known-issues.md) has the details.

## Add the console packages to your copy

The folder [`tools/console-overlay`](../tools/console-overlay) holds the scripts that add the console parts to your copy of the project, and take them out again.
The scripts work in Windows PowerShell 5.1 and PowerShell 7.
They change files that everybody shares, so keep those changes out of your commits.

1. Download the two package files from Unity's XBOX forum into one folder.
2. Close every Unity Editor that has the project open.
3. From the repository root, run:

   ```powershell
   pwsh -File tools/console-overlay/Enable-ConsoleOverlay.ps1 -PackagesFolder <your folder>
   ```

   The script checks the SHA-256 of each file against [`netrumble-console-overlay.json`](../tools/console-overlay/netrumble-console-overlay.json). A missing file or another hash stops it, and the project stays unchanged.
   It copies the files into `out/console-overlay/packages`, which Git ignores, and adds them to `Packages/manifest.json` with relative `file:` paths.
4. Open the project with the console Editor, or run a batch command below. Open the project with no other Editor while the overlay is enabled.
5. When you are done, close the Editor and run:

   ```powershell
   pwsh -File tools/console-overlay/Disable-ConsoleOverlay.ps1
   ```

   It gives the shared files back. It also compares the package lock of the console build with [`netrumble-packages-lock.json`](../tools/console-overlay/netrumble-packages-lock.json), and it reports each package whose lock differs.
6. The console Editor adds a block for each console target to the `.meta` file of each texture that has platform settings. Give those files back with `git restore` before you commit.

The scripts end with these exit codes:

| Code | Meaning |
|---|---|
| 0 | Done. |
| 1 | `Enable-ConsoleOverlay.ps1`: a package file is missing or has another SHA-256, or the script could not write the GDK edition override. The project is unchanged. |
| 2 | A setup problem: the overlay is already on or not on, an Editor has the project open, the GDK edition is not installed, or an override file already exists. |
| 3 | `Disable-ConsoleOverlay.ps1`: the shared files are back, but the package lock differs from the record. |

Each refusal says how to fix it.

### The GDK edition

A console module looks for its GDK edition exactly: 260400, the edition of the project.
By default, the overlay uses that edition, and the enable script refuses to run when its GXDK is not installed.

When your PC does not have edition 260400, you can build with another installed edition:

```powershell
pwsh -File tools/console-overlay/Enable-ConsoleOverlay.ps1 -PackagesFolder <your folder> -GdkEdition 260402
```

The script then writes `ProjectSettings/gdk_edition_GameCoreScarlett` and `ProjectSettings/gdk_edition_GameCoreXboxOne` with that edition, and the disable script deletes them.
This is the "Override the default GDK version" setting of Unity's console module.
A console build with another edition is not validated.
The development method only warns about it.
The release method refuses it, unless you add `-netRumbleGdkEdition 260402` to its command line.
To package that build, add `-GdkEdition 260402` to `New-ConsolePackage.ps1` too.

After it enables the overlay, the script runs [`tools/gdk-setup/Test-GdkSetup.ps1`](../tools/gdk-setup/Test-GdkSetup.ps1) `-Console`.
It warns when the console libraries in `Assets/Plugins/ConsoleGDK` come from another edition.
It also warns when `GameDKCoreLatest` does not name the folder of the edition, because the console shader compiler loads its compiler from that folder.
Each warning gives the steps to fix it.

A GDK edition without a GRDK registry key, such as GDK 2610 in its default layout, breaks GDK Discovery.
The console module has its own copy of Discovery with the same fault, so a console build fails even when the console edition is installed.
A fixed Discovery package does not fix console builds. They also need a Unity version whose console module has the fix.
Until then, install GDK 2610 with its legacy layout, or uninstall that edition
([Build and run](building.md#gdk-editions-without-a-grdk-registry-key)).

## What differs on console

### The platform defines

A console player compiles with other Unity defines than a PC player.
An XBOX Series X|S player has `UNITY_GAMECORE`, `UNITY_GAMECORE_SCARLETT`, `UNITY_GAMECORE_XBOXSERIES`, `UNITY_GAMECORE_API`, `PLATFORM_GAMECORE`, `PLATFORM_GAMECORE_SCARLETT`, `PLATFORM_GAMECORE_XBOXSERIES`, `PLATFORM_FAMILY_WINDOWSGAMES`, `PLATFORM_SUPPORTS_GXDK` and `MICROSOFT_GDK_SUPPORT`.
It has no `UNITY_STANDALONE`.
Its API level is .NET Standard 2.1.

The project sets `MICROSOFT_GDK_SUPPORT` for Windows, XBOX Series X|S (`GameCoreScarlett`) and XBOX One (`GameCoreXboxOne`) in [`ProjectSettings/ProjectSettings.asset`](../ProjectSettings/ProjectSettings.asset).
The game code uses `MICROSOFT_GDK_SUPPORT` for "the Gaming Runtime is here", and it asks at run time whether it runs on a console (`DevicePlatform.IsConsole` in [`DevicePlatform.cs`](../Assets/NetRumble/Platform/Device/DevicePlatform.cs)).
So almost no game code has an `#if` for the console.
[Platform defines](platform-defines.md) lists every define and explains this rule.

### The GDK settings

Unity's GDK tools keep their settings in [`Assets/GDKSettings.asset`](../Assets/GDKSettings.asset). Open them in **Project Settings > Microsoft GDK**.
The asset has one entry for Windows and one for XBOX Series X|S.
Both entries have **Build for Microsoft GDK** on, and both name the same game configuration, [`MicrosoftGameConfig.mgc`](../Assets/GameConfig/MicrosoftGameConfig.mgc).
So the console uses the same title ID, SCID, MSA app ID and sandbox as the PC.
Neither entry makes or installs a package.
Without Microsoft GDK Tools for XBOX, Unity's GDK tools know no console, and the console entry does nothing.
With it, the tools write the console's `MicrosoftGame.config` from the game configuration, with `TargetDeviceFamily` `Scarlett`.

The asset has no XBOX One entry ([XBOX One](#xbox-one)).

### The PlayFab settings

The PlayFab settings asset is the same on PC and console:
[`PlayFabAdapterSettings.asset`](../Assets/NetRumble/Adapters/PlayFab/Resources/NetRumble/PlayFabAdapterSettings.asset).
The console needs no other PlayFab title.

The PlayFab SDK has its own console libraries.
When a console target is active, an Editor step of the SDK copies the console builds of `Party.dll`, `PartyXboxLive.dll`, `PlayFabCore.dll`, `PlayFabGameSave.dll`, `PlayFabMultiplayer.dll` and `PlayFabServices.dll` from the GDK's `xbox\bin\x64` folder into `Assets/Plugins/ConsoleGDK`.
Git ignores that folder.
A console player holds none of the Windows GDK libraries.

### The scripting backend

A console player must use IL2CPP.
The PC player of this project uses Mono, so set **Scripting Backend** to **IL2CPP** for the console in **Project Settings > Player > Other Settings**.
The console build methods refuse another backend.

### The console's life cycle

A console suspends and resumes a game, and it constrains a game that is not in front.
[`ConsoleLifecycle.cs`](../Assets/NetRumble/Console/ConsoleLifecycle.cs) takes these events from Unity's console player (`WindowsGamesPLM`) and passes them to the game's shared life cycle.
The game then runs the same steps as for the F9 suspend in the Editor: it commits the saves, ends the match and stops the audio.
Unity holds the system's suspend until the game says that it is ready, and the game has 1 second.
[XBOX Requirements](xr-compliance.md) shows what those steps do.

## Check that the console code compiles

[`ConsoleCompileCheck.cs`](../Assets/NetRumble/Editor/Build/ConsoleCompileCheck.cs) compiles the console assemblies without a build.
It needs no devkit.
Run it for each console after a change to console code, a console define or an assembly definition.
[`tools/build.ps1`](../tools/build.ps1) does not run it, because it needs the console packages.

With Unity Hub running and signed in, from the repository root:

```powershell
pwsh -File tools/console-overlay/Enable-ConsoleOverlay.ps1 -PackagesFolder <your folder>
& "C:\Program Files\Unity\Hub\Editor\6000.3.25f1\Editor\Unity.exe" -batchmode -nographics -projectPath . `
  -buildTarget GameCoreXboxSeries -executeMethod NetRumble.Editor.Build.ConsoleCompileCheck.Run `
  -netRumbleConsole XboxSeries -logFile <log file>
& "C:\Program Files\Unity\Hub\Editor\6000.3.25f1\Editor\Unity.exe" -batchmode -nographics -projectPath . `
  -buildTarget GameCoreXboxOne -executeMethod NetRumble.Editor.Build.ConsoleCompileCheck.Run `
  -netRumbleConsole XboxOne -logFile <log file>
pwsh -File tools/console-overlay/Disable-ConsoleOverlay.ps1
```

The Editor compiles the console Editor assembly of the active target when it loads.
The check then compiles the player scripts as a release player and as a development player.
It exits with 0 when that Editor assembly registered its settings and each player holds `NetRumble.Console`.
It exits with 1 otherwise, and the log names each problem.

Afterwards, give the texture `.meta` files back with `git restore`, and delete `Assets/GDKSettings.cs` and its `.meta` file.

## Build a console player

Two batch methods build a console player:

| Method | Output option | What it builds |
|---|---|---|
| [`ConsoleDevelopmentBuild.Run`](../Assets/NetRumble/Editor/Build/ConsoleDevelopmentBuild.cs) | `-netRumbleDevelopmentOut <new folder>` | The Development Player, in the output folder |
| [`ConsoleReleaseBuild.Run`](../Assets/NetRumble/Editor/Build/ConsoleReleaseBuild.cs) | `-netRumbleReleaseOut <new folder>` | The Master Player, in the folder `player` of the output folder, with the build manifest `release-build.json` beside it |

Both are in the namespace `NetRumble.Editor.Build`.
The option `-netRumbleConsole` names the console: `XboxSeries` or `XboxOne` ([`ConsoleTarget.cs`](../Assets/NetRumble/Editor/Build/ConsoleTarget.cs)).

Run a build from the repository root, with the overlay enabled and the console's target.
Leave out `-quit`, because the method ends the Editor itself:

```powershell
pwsh -File tools/console-overlay/Enable-ConsoleOverlay.ps1 -PackagesFolder <your folder>
& "C:\Program Files\Unity\Hub\Editor\6000.3.25f1\Editor\Unity.exe" -batchmode -projectPath . `
  -buildTarget GameCoreXboxSeries -executeMethod NetRumble.Editor.Build.ConsoleDevelopmentBuild.Run `
  -netRumbleConsole XboxSeries -netRumbleDevelopmentOut <new folder> -logFile <log file>
pwsh -File tools/console-overlay/Disable-ConsoleOverlay.ps1
```

For a Master Player, use `-executeMethod NetRumble.Editor.Build.ConsoleReleaseBuild.Run` and `-netRumbleReleaseOut <new folder>`.

The method ends the Editor with 0 when it built the player, and with 1 when it refused or failed.
First, it asks Unity whether this Editor has the console's build module.
Without it, the method ends at once with one line that names the module.
With the module, it refuses the build, and lists every problem at once, when:

- The command line has `-quit`, names no console or names it twice, or the output folder is not new or empty.
- **Build for Microsoft GDK** is off for the console, or Unity's GDK tools support no console. The GDK settings must not make or install a package.
- The active build target is not the console's, the scripting backend is not IL2CPP, or the console's defines lack `MICROSOFT_GDK_SUPPORT`.
- The **Deploy Method** of the console's build settings makes a package. Set it to **Push**. The console module keeps these settings in `ProjectSettings/GameCoreScarlettSettings.asset` or `ProjectSettings/GameCoreXboxOneSettings.asset`, which Git ignores because they can hold the SCID.
- A build profile is active, the scene list has no enabled scene, or the [build check](building.md#the-build-check) finds a problem.
- For the release method only: a rule of a release player, as for the [PC release build](building.md#build-a-release-player); one of the Editor's development build settings is on (`development`, `allowDebugging`, `connectProfiler`, `waitForPlayerConnection` or `waitForManagedDebugger`); the game configuration breaks a rule of a package; or Git gives no commit.
- For the release method only: the console edition is not the validated edition, and the command line does not name it after `-netRumbleGdkEdition` ([The GDK edition](#the-gdk-edition)).

The release method refuses a development build setting because Microsoft GDK Tools for XBOX then opens the debug ports of a development player in the console's `MicrosoftGame.config`.

Then the method waits until the console libraries are in `Assets/Plugins/ConsoleGDK`, and the GDK folders stay the same for 15 seconds.
The release method then refuses a missing console library, and a library that is not the file of the console edition.
The development method only warns about them.
The console module takes the player from its own **Build Type** setting, whatever the build options say.
So each method sets the Build Type of its kind for the build, and gives the earlier value back afterwards ([`ConsoleModuleBuildType.cs`](../Assets/NetRumble/Editor/Build/ConsoleModuleBuildType.cs)).

You can also build from **File > Build Profiles** in the console Editor.
That route runs the [build check](building.md#the-build-check), but not the other rules of the batch methods.
So use a batch method for a player that you test or ship.

### What the build makes

The console module makes this layout in the output folder, and for the release method in its folder `player`:

| Path | What it holds |
|---|---|
| `Loose/` | The layout that a devkit takes: `XBOX-Unity-NetRumble.exe`, `MicrosoftGame.Config`, `GameOS.Xvd`, the GDK's `libHttpClient.dll`, `XCurl.dll` and `GameChat2.dll`, the C++ runtime libraries, and `Data/`. |
| `Loose/Data/` | The player's data. `Native/GameAssembly.dll` holds IL2CPP's code. `Plugins/` holds the five console libraries of the PlayFab SDK and Burst's library. |
| `Symbols/`, `GeneratedCpp/`, `XBOX-Unity-NetRumble_BurstDebugInformation_DoNotShip/` | The symbols, IL2CPP's C++ code and Burst's debug information. Keep them on the PC for debugging. Never ship them. |
| `netrumble-build.json` | The [build record](building.md#the-build-record), beside `Loose`, so it never reaches a devkit. |

The release method also copies the shell images into `Loose`.
Its build manifest `release-build.json` adds `consoleBuildType` (`Master`) and `layoutFolder` (`Loose`) to the fields of the PC manifest.
Its `gdkLibraries` lists the libraries of `Assets/Plugins/ConsoleGDK`.

The script [`tools/package/New-ConsolePackage.ps1`](../tools/package/New-ConsolePackage.ps1) makes a package of a console release build with `makepkg`, as [`New-PcPackage.ps1`](building.md#make-a-package) does for the PC.
Disable the overlay and give the texture `.meta` files back first, because the script refuses an enabled overlay.

A console build never has a clean working tree, because the overlay and the console Editor change shared files.
So a console build record lists the changed paths, and the packages that Unity resolved.

## Run on a devkit

The GDK's `xbapp` tool deploys and starts the build.
Run it in a GDK command prompt. Replace `<devkit>` with the name or address of your devkit.

1. Copy the build to the devkit:

   ```text
   xbapp deploy <output folder>\Loose /X:<devkit>
   ```

2. Find the game's application user model ID (AUMID):

   ```text
   xbapp list /X:<devkit>
   ```

3. Start the game:

   ```text
   xbapp launch /X:<devkit> <AUMID>
   ```

4. Stop the game:

   ```text
   xbapp terminate /X:<devkit> <AUMID>
   ```

`xbapp query /X:<devkit> <AUMID>` tells you whether the game runs.
For a release build, deploy the `Loose` folder in `player`.

Before you start the game, sign in a test account on the devkit, in the sandbox of the game configuration (`XDKS.1`).
The game uses the simplified user model, so it signs in the user who started it.
[Troubleshooting](troubleshooting.md) explains what happens when no user is signed in.

The Master Player turns off Unity's log.
Use a Development Player when you need the log.

## XBOX One

The build code knows both consoles, and the console code compiles for XBOX One.
Before you build for XBOX One, read the [known limits](#known-limits), and do these steps:

- Add an XBOX One entry in **Project Settings > Microsoft GDK**, with **Build for Microsoft GDK** on and the same game configuration. The console build methods refuse a console that has no entry.
- Install GDK edition 260400 with its XBOX extensions. The [edition override](#the-gdk-edition) of the overlay also writes an XBOX One file.

The project already sets `MICROSOFT_GDK_SUPPORT` for XBOX One.

## Where the console code lives

| Code | What it does |
|---|---|
| [`Assets/NetRumble/Console`](../Assets/NetRumble/Console/ConsoleLifecycle.cs) | The console's run-time code. Its assembly `NetRumble.Console` compiles only for `GameCoreScarlett` and `GameCoreXboxOne` ([`NetRumble.Console.asmdef`](../Assets/NetRumble/Console/NetRumble.Console.asmdef)). |
| [`Assets/NetRumble/Editor/Console`](../Assets/NetRumble/Editor/Console/XboxSeriesModuleSettings.cs) and [`Assets/NetRumble/Editor/Console.XboxOne`](../Assets/NetRumble/Editor/Console.XboxOne/XboxOneModuleSettings.cs) | The Editor assemblies that read the settings of each console module. |
| [`Assets/NetRumble/Editor/Build`](../Assets/NetRumble/Editor/Build/ConsolePlayerSettings.cs) | The build methods. `ConsolePlayerSettings.cs` has the rules that both console build methods keep. |

A console build uses the same [build check](building.md#the-build-check) as a PC build.

## Related pages

- [Build and run](building.md): build and run the PC player.
- [Platform defines](platform-defines.md): the defines of each platform.
- [Troubleshooting](troubleshooting.md): what to do when a build or a sign-in fails.
- [Known issues](known-issues.md): the limits of this sample.
