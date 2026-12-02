# Console overlay

NetRumble's console build needs things that the shared files of the project never hold:

- Two Unity packages from Unity's XBOX forum: Microsoft GDK Tools for XBOX and GXDK Input System. A PC without access to Unity's console platform cannot resolve them, so the shared manifest `Packages/manifest.json` and its lock never name them.
- The package lock of a console build, with those packages.
- On request, another GDK edition for Unity's console modules, when the build PC does not have the edition that the modules ask for.

The overlay adds them to one working tree for a console build, and takes them out again after the build. The PC builds, the Editorless build and the static checks never see the overlay.

| File | What it is |
|---|---|
| `netrumble-console-overlay.json` | The definition: the Unity Editor of the console build, each package with its version, file name and SHA-256, the name of the lock record, the GDK edition that the console modules ask for, and the files of the GDK edition override. |
| `netrumble-packages-lock.json` | The lock record: `Packages/packages-lock.json` as Unity resolved it with the console packages. |
| `Enable-ConsoleOverlay.ps1` | Checks the package files and enables the overlay in the project. |
| `Disable-ConsoleOverlay.ps1` | Compares the package lock of the console build with the lock record, and gives the shared files back. |
| `Save-ConsoleOverlayLock.ps1` | Records the package lock of a console build as the lock record. |
| `ConsoleOverlay.ps1` | The shared steps of the three scripts, and the [rule of the changes of a console build](#the-rule-of-the-changes-of-a-console-build). |

Each script works in Windows PowerShell 5.1 and PowerShell 7. Each script uses the root of this repository unless `-ProjectRoot` names another Unity project.

## The console packages

| Package | Version | What the console build needs it for | Needs |
|---|---|---|---|
| `com.unity.microsoft.gdk.tools.xbox` | 1.0.6 | It registers XBOX Series X\|S and XBOX One with Unity's GDK tools, so that the console entry of the GDK settings and "Build for Microsoft GDK" apply to a console build. It writes the console's `MicrosoftGame.config` from the game configuration asset, with the executable list and its `TargetDeviceFamily` (`Editor/XboxPlatformBuilder.cs`). | `com.unity.microsoft.gdk.tools` 1.6.0 or later. The project has 1.7.0. |
| `com.unity.inputsystem.gxdk` | 1.0.3 | The console gamepad, the layout `GXDKGamepad`, which is based on `XInputController` (`InputSystem/Plugins/GXDK/GXDKGamepad.cs`). | `com.unity.inputsystem` 1.12.0 or later. The project has 1.20.0. |

The console build needs no Game Core Render Pipeline package: NetRumble uses the Built-in render pipeline, and its shaders build for the console without that package.

### Where the package files live

- The package files never go into Git. They come from Unity's XBOX forum, under the terms of Unity's console platform access.
- The repository records each file name and its SHA-256 in the definition. Put the files in a folder of your choice, outside the repository or in a folder that Git ignores. `-PackagesFolder` of `Enable-ConsoleOverlay.ps1` names that folder, and the script needs it.
- `Enable-ConsoleOverlay.ps1` copies each file into the project's `out/console-overlay/packages` folder, which Git ignores, and checks the SHA-256 of each copy. A missing file or another hash stops the script, and the project stays unchanged.
- The console manifest names each copy with a relative `file:` path, so the lock record is the same on each PC.

## The GDK edition override

The console modules of Unity 6000.3.25f1, `GameCoreScarlettSupport` and `GameCoreXboxOneSupport`, ask for GDK edition 260400, the April 2026 GDK with XBOX extensions (their files `gdk_edition` and `xbox-game-core-requirements.md`). The definition records it as `moduleEdition`. It is also the edition of the PC build, in `Assets/Plugins/GDK/GdkEdition.json`. A module looks for its edition exactly, so without that edition or an override no console build finds a GDK ([The GDK edition](../../docs/console.md#the-gdk-edition)).

By default, `Enable-ConsoleOverlay.ps1` writes no override. It refuses to run when the GXDK of `moduleEdition` is not installed, and it lists the editions that are installed.

The module's documentation, "Override the default GDK version", lets a project choose another installed edition. Its Player setting writes a file with six digits: `ProjectSettings/gdk_edition_GameCoreScarlett` for XBOX Series X|S, and `ProjectSettings/gdk_edition_GameCoreXboxOne` for XBOX One. The definition lists both files in `files`. With `-GdkEdition` and an edition other than `moduleEdition`, `Enable-ConsoleOverlay.ps1` writes each file with that edition, and `Disable-ConsoleOverlay.ps1` deletes them. The enable script refuses to run when one of the files already exists. The override sets the GDK of the script compile and link, the shaders, the textures and the Game OS of the console build. Unity's own player executable stays built with edition 260400. A console build with an override is not validated. The XBOX One file name comes from the module's code.

After it enables the overlay, the script runs [`Test-GdkSetup.ps1 -Console`](../gdk-setup/Test-GdkSetup.ps1). It warns, for example, when `GameDKCoreLatest` names the folder of another edition, or when the console libraries come from another edition. A warning does not change the exit code.

## Steps of a console build

1. Close every Unity Editor that has the project open.
2. Run `pwsh -File tools/console-overlay/Enable-ConsoleOverlay.ps1 -PackagesFolder <your folder>` from the repository root. Add `-GdkEdition <edition>` only when this PC does not have the GXDK of edition 260400.
3. Build with the Unity Editor that the definition names, as [NetRumble's README](../../docs/console.md#build-a-console-player) says. Open the project with no other Editor while the overlay is enabled.
4. After the first console build, or after a change of a package: run `Save-ConsoleOverlayLock.ps1`, and commit the lock record.
5. Run `pwsh -File tools/console-overlay/Disable-ConsoleOverlay.ps1`. It reports each package whose lock differs from the record.
6. The console Editor also changes files that the overlay does not own. It adds a block for each console target that it opens, with `overridden: 0`, to the `.meta` file of each texture that has platform settings. Give those files back with `git restore` before a commit. Git ignores the console module's settings and the console copies of the SDK's libraries.
7. For a console release build, make its package after steps 5 and 6, with `GDKSettings.cs` deleted: the [console package tool](../package/README.md#the-console-package-tool) refuses an enabled overlay, and it accepts in the build manifest only the changes that [the rule](#the-rule-of-the-changes-of-a-console-build) gives to the overlay.

## The rule of the changes of a console build

A console build never has a clean working tree: the overlay changes shared files, and the console Editor changes the `.meta` files of textures (step 6). So each console build lists the paths that Git listed as changed or new when the build read the commit, from the root of the repository, in `workingTreeChanges`: the build record of the console development build has them ([the build record](../../docs/building.md#the-build-record), schema version 5), and so does the build manifest of the console release build ([the console release build](../../docs/console.md#build-a-console-player)).

The function `Get-ConsoleNonOverlayChanges` has the one rule for overlay paths. A console build record reads `.git/info/exclude` from an absolute path resolved against the project's Git working folder. A failed path lookup or read marks the state unknown, and the traceability rule refuses it. It returns every path that is not an overlay change. The console package tool uses this rule.

The function `Get-ConsoleBuildTraceabilityProblems` adds checks for new records. Schema 3 records must show that `.git/info/exclude` was read and has no active rules. Each resolved Embedded package must have a path that Git tracks at the build commit. Each LocalTarball path must match the `file:` dependency and the overlay definition. The record uses the repository-relative tarball path, not the package cache folder. `microsoft.playfab.sdk` must be Local at `Packages/microsoft.playfab.sdk`. The console release manifest uses schema 2 and the same package checks. Older records keep the path-only rule. The guarded rule starts with the new schema. Development records of schema 5 and console release manifests of schema 3 or later also need the PlayFab SDK that the build commit accepts, by the rule of [`tools/shared/SdkPin.ps1`](../shared/SdkPin.ps1). That is the copy in `Packages/microsoft.playfab.sdk`: the resolved package is `Embedded` at that path, `playFabSdk.source` is `Embedded`, and `playFabSdk.hash` is the Git tree ID that [`tools/release-dependencies.json`](../release-dependencies.json) records. A Git source fails.

A path is a change of the overlay when it is one of these:

| Path | Why the console build changes it |
|---|---|
| `Packages/manifest.json`, `Packages/packages-lock.json`, `ProjectSettings/ProjectVersion.txt` | The shared files that the overlay changes, or that the console Editor rewrites while the overlay is enabled |
| `ProjectSettings/gdk_edition_GameCoreScarlett`, `ProjectSettings/gdk_edition_GameCoreXboxOne` | The files of the GDK edition override that the definition names, and that the overlay writes with `-GdkEdition` |
| A path that matches the wildcard `Assets/*.png.meta` | The `.meta` file of a PNG texture, to which the console Editor adds a block for each console target |

Both tests ignore case, as the operators `-contains` and `-like` of PowerShell do. The wildcard `*` also matches `/`, so the rule takes the `.meta` file of a PNG texture in each folder under `Assets`. The rule reads paths only: it cannot see what changed in a `.meta` file, so it takes each change of such a file as the block of the console Editor.

The guarded rule keeps the path check for older records. It also checks the package list and exclude flag in new records. It refuses any Embedded package that Git does not track at the build commit. It refuses a PlayFab SDK package that is not Local at the repository-root path. It refuses records that report active `.git/info/exclude` rules. The shared rule checks its required record fields before it reads them. A missing field makes the record not traceable.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | Done. `Disable-ConsoleOverlay.ps1`: the shared files are back, and the lock matched the record. |
| 1 | `Enable-ConsoleOverlay.ps1`: a package file is missing or has another SHA-256, or the script could not write the GDK edition override. The project is unchanged. |
| 2 | A configuration or environment error: no `-PackagesFolder`, no definition, an overlay that is enabled or not enabled, a Unity Editor that has the project open, a GDK edition that is not installed, or an override file that already exists. |
| 3 | `Disable-ConsoleOverlay.ps1`: the shared files are back, but the lock differed from the record, or no record exists. |

## The state of an enabled overlay

`Enable-ConsoleOverlay.ps1` keeps its state in the project's `out/console-overlay` folder: `state.json`, a copy of each shared file that it changes (`Packages/manifest.json`, `Packages/packages-lock.json` and `ProjectSettings/ProjectVersion.txt`, which the console Editor rewrites), and the copies of the package files. It writes `state.json` before it changes a shared file, so `Disable-ConsoleOverlay.ps1` can always give the files back.
