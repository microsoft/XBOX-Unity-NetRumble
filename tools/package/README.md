# The package tool

`New-PcPackage.ps1` makes the PC package of a NetRumble release build with `makepkg`, the packaging tool of the GDK. [Make a package](../../docs/building.md#make-a-package) says when to use it.

`New-ConsolePackage.ps1` makes the console package of a console release build for XBOX Series X\|S ([below](#the-console-package-tool)). The steps that both tools share are in `PackageSteps.ps1`, which both dot-source: `makepkg`, the release check, the layout and its filter, the input checks of the output folder and of the key, the validator log and the records of the files.

Windows PowerShell 5.1 and PowerShell 7 parse `New-PcPackage.ps1` with no error. It needs the .NET SDK and the Unity install of the Editorless build, because it runs the release check and the package file check of [`tools/release-check`](../release-check/README.md) and the Editorless build of [`tools/unity-build`](../unity-build/README.md).

## What it does

The tool takes the output folder of the release build method `NetRumble.Editor.Build.ReleaseBuild.Run` ([NetRumble README](../../docs/building.md#build-a-release-player)). For console builds, it reads the schema 4 manifest and checks changed paths, `.git/info/exclude` and Unity's resolved packages with the shared console traceability rule. It checks LocalTarball paths against the overlay definition. That folder holds the build manifest `release-build.json` and the player in its folder `player`. A step runs only when every step before it passed.

| # | Step | What can stop it |
|---|---|---|
| 1 | The input checks | No build manifest, or a manifest of another kind or with a schema version other than 4. The build and this repository are at different commits, or a working tree has changes that no commit has. With `-GdkEdition`, `Assets/Plugins/GDK/GdkEdition.json` may be the only change. The manifest says that the build did not use the validated GDK edition, and `-GdkEdition` does not name the edition of the build. The player has no executable, no `MicrosoftGame.config` or no IL2CPP symbol folder. The output folder is not new or empty, or it overlaps the build folder. The key file is missing, is not an LEKB file, or is inside the repository, the build folder or the output folder. `makepkg.exe` is missing. `Assets/GDKSettings.cs` is there: each GDK player build writes it, and the Editorless build stops on it, so delete it and its `.meta` file ([Troubleshooting](../../docs/troubleshooting.md#a-new-assetsgdksettingscs-file-appears)). With `-UpdateVersion`: the version does not have four numbers from 0 to 65535, its last number is not 0, it is not higher than the version of the build, or the run has no `-TestKey`. |
| 2 | The [release check](../release-check/README.md#the-release-check): a new Editorless build of NetRumble's release profile `gdk-player`, then checks (a) to (c) on the code and checks (d) and (e) on the build | The Editorless build fails, or a check finds a development feature in the release build |
| 3 | `makepkg genmap` writes the layout of the player folder | `makepkg` fails |
| 4 | The layout filter removes each file group whose source folder must not ship: the folders whose names hold `DontShipItWithYourGame` or `DoNotShip`, as Unity's GDK tools do. The groups of the PC folders `XBOX-Unity-NetRumble_Data\Plugins\x86_64` and `XBOX-Unity-NetRumble_Data\Managed` map DLL files only, so the PDB files stay outside the package: Burst's PDB in the native plug-in folder, and the PDB files of the C# assemblies in `Managed`, which a Mono player has. Then the tool lists every file of the layout, with its path in the package, in `content-files.txt`. `makepkg genmap` writes the folders from the root of the content, such as `.` and `.\XBOX-Unity-NetRumble_Data`, and the paths in the list drop the `.`. | A file group has no source folder, has a source folder outside the content, has a destination that leaves the root of the package, or maps a file twice |
| 5 | The package file check of [`tools/release-check`](../release-check/README.md#the-package-file-check) on `content-files.txt` | A file that breaks a deny rule, or a file that is on no allow rule |
| 6 | Only with `-UpdateVersion`: the update content. The tool copies each file of the layout into the folder `content`, at its path in the player folder, and raises `Identity/@Version` in that copy of `MicrosoftGame.config` ([an update package of the same build](#an-update-package-of-the-same-build)). Steps 7 and 8 pack the folder `content`. | A file group of the layout has its source folder outside the player folder. `MicrosoftGame.config` is not UTF-8 text, or it does not have exactly one `Identity` element with the version of the build manifest and exactly one `Version` attribute in the start tag of `Identity`. The change would change more of the file than that attribute. |
| 7 | `makepkg validate`, with the same options as `pack` | `makepkg` or the Submission Validator fails |
| 8 | `makepkg pack /pc`, with the key, the IL2CPP symbol folder for the symbol bundle, and the newest Submission Validator (`/updatesubval`). `/validationcritical` makes a validator failure fail `makepkg`. | `makepkg` or the Submission Validator fails |
| 9 | The validator log: its result must be Success, with no failure. The tool prints the failures, with the content folder and the output folder masked. | A result other than Success, or a failure |
| 10 | The package manifest `package-manifest.json` | — |

The tool runs `makepkg` with an array of arguments, so no value is read as a command.

## How to run it

Run it from the repository, at the commit of the build, with a clean working tree. Keep the build folder and the output folder outside the repository, or in a folder that Git ignores, such as `out/`. The Editorless build of the release check needs the SDK copy in `Packages/microsoft.playfab.sdk` ([NetRumble README](../../docs/building.md#open-the-project)).

A test-key package, for a test on this PC. Install it with `wdapp install`:

```powershell
pwsh -NoProfile -File tools\package\New-PcPackage.ps1 -BuildFolder <build folder> -OutputFolder <new folder> -TestKey
```

A stable-key package, for Partner Center:

```powershell
pwsh -NoProfile -File tools\package\New-PcPackage.ps1 -BuildFolder <build folder> -OutputFolder <new folder> -KeyFile <your .lekb file>
```

An update package of the same build, with a higher version, for a test of an update on a PC, such as test case 003-16 ([an update package of the same build](#an-update-package-of-the-same-build)). It needs `-TestKey`:

```powershell
pwsh -NoProfile -File tools\package\New-PcPackage.ps1 -BuildFolder <build folder> -OutputFolder <new folder> -TestKey -UpdateVersion <1.0.N.0>
```

`-GdkEdition <edition>` packages a build of another GDK edition than the validated one, on purpose ([The GDK edition](../../docs/building.md#the-gdk-edition)). The edition must be the one in the build manifest. Such a package is not validated.

`-MakePkg <path>` names another `makepkg.exe`. The default is the `bin` folder of the GDK that the registry names, as Unity's GDK tools use.

`-UnityDataDir <path to Editor\Data>` names a Unity install outside the Unity Hub folder for the Editorless build of the release check. The default is the Unity Hub folder of the project's Unity version.

Exit codes: 0 when the package is made and the validator says Success; 1 when a check or a `makepkg` step fails; 2 for a configuration or environment error.

## The key

The stable key is an LEKB file that you make once with `makepkg genkey`. Anyone who has both the key file and the package can decrypt the package. So:

- Keep the key file outside the repository, the build folder and the output folder. The tool refuses a key file inside one of them.
- The tool never prints the path or the name of the key file. It masks them in the `makepkg` command line and in every line of `makepkg`'s output.
- `makepkg genkey` prints the full path of the key file that it makes: "Successfully generated" and the path. So make the key in a console that keeps no log, and never copy that output into a log, a mail or a report.
- The package manifest records only the kind of key: `stable key (/lk)` or `test key (/lt)`.
- Never upload the LEKB file. Partner Center takes the EKB file that `makepkg pack` writes next to the package.

`/lt` is the test key that Unity's GDK tools use for a package that they install on this PC (`WindowsPlatformBuilder.cs`, lines 477-489, in `com.unity.microsoft.gdk.tools` 1.7.0). The makepkg page of the GDK documentation does not list it. It says that, without `/l` or `/lk`, `makepkg pack` uses a well-known test key.

## An update package of the same build

Test case 003-16, "Save-game compatibility" (XR-003), needs a release package and an update of it ([XR-003](../../docs/xr-compliance.md#xr-003-title-quality-for-submission)). With `-UpdateVersion`, the tool makes the second package from the same release build, so the version is the only difference between the two packages:

- The version has four numbers from 0 to 65535, with no sign and no leading zero, and its last number is 0: the rule that `NetRumble.Editor.Build.ReleaseGameConfig` checks for a release build. It must be higher than `identityVersion` of the build manifest, compared number by number from the first.
- Only a test-key package (`-TestKey`) takes it. A package for Partner Center takes its version from its release build.
- The build folder stays as the build made it. The tool copies each file of the layout into the folder `content`, and it changes only the value of `Identity/@Version` in the copy of `MicrosoftGame.config`. It keeps every other byte of that file, its byte order mark included, and it checks that the documents before and after the change differ only in that attribute.
- `makepkg pack` makes the content ID from the package family name when the command has no `/contentid` (`makepkg pack /?` of GDK 260404), and the product ID from the Store ID of the game configuration. So a package and its update have the same content ID and the same product ID.
- The package manifest records `packageVersion` and `gameConfigSha256`. `build.identityVersion` stays the version of the build.

## The output folder

| Path | What it holds |
|---|---|
| `layout.xml` | The layout, after the filter |
| `editorless/` | The Editorless build of NetRumble's release profile, which the release check reads |
| `content-files.txt` | Each file of the layout, with its path in the package, one on each line, in ordinal order |
| `content/` | Only with `-UpdateVersion`: a copy of each file of the layout, at its path in the player folder, with the raised version in its `MicrosoftGame.config`. `makepkg validate` and `makepkg pack` read this folder. |
| `validator/` | The Submission Validator that `makepkg` loads. The tool puts the GDK's copy here first, as the fallback when the download of the newest one fails. This folder is outside the content, so no package holds the validator. |
| `validate/` | The output of `makepkg validate` |
| `package/` | The output of `makepkg pack`: the `.msixvc` package, its EKB file, the validator log `Validator_*.xml` and the symbol bundle. This is what Partner Center takes. |
| `package-manifest.json` | The package manifest, schema version 3: the commit, the version of the package (`packageVersion`, from the `MicrosoftGame.config` that `makepkg pack` read), the SHA-256 of the built and of the packed `MicrosoftGame.config` (`gameConfigSha256`, with `built` and `packed`), the kind of key, the version of `makepkg`, the validator's log name, result, number of failures and warnings, engine version and DLL version, the fields of the build manifest that name the build (the Unity version, the version of Unity's GDK tools, the GDK edition, whether it is the validated edition, the build GUID, the identity name and version, the executable), the source folders that the filter removed, and each file of the content and of the folder `package` with its size and SHA-256. It holds no path of this PC. |

The tool writes the package manifest also when the package fails, so the record shows why.

## The console package tool

`New-ConsolePackage.ps1` makes the console package of a console release build for XBOX Series X\|S with `makepkg` for the console, with no `/pc`. It takes the output folder of the console release build method `NetRumble.Editor.Build.ConsoleReleaseBuild.Run` ([NetRumble README](../../docs/console.md#build-a-console-player)): the build manifest `release-build.json` of kind `NetRumble console release build`, and the folder `player` with the loose layout `Loose` and the symbols `Symbols`.

| # | Step | What can stop it |
|---|---|---|
| 1 | The input checks | No console build manifest, or one of another kind or schema version. The build and this repository are at different commits, or this working tree has changes. The shared console traceability rule rejects a change outside the overlay, active `.git/info/exclude` entries, an untracked Embedded package, or a PlayFab SDK package that is not Local at the repository-root path. The overlay is still enabled. The manifest says that the build did not use the validated GDK edition, and `-GdkEdition` does not name the edition of the build. The layout has no executable, no `MicrosoftGame.config` or no `GameOS.Xvd`, or the player folder has no `Symbols`. The output folder, the key file, `makepkg.exe` and `GDKSettings.cs`, as for the PC tool. `-Validator` names no `SubmissionValidator.dll`. |
| 2 | The [release check](../release-check/README.md#the-console-profile): a new Editorless build of the release profile `gdk-player`, then checks (a) to (c) on the code and checks (d) and (e) with the console profile on the build | The Editorless build fails, or a check finds a development feature |
| 3 | `makepkg genmap` writes the layout of the folder `Loose`: one chunk with the marker `Launch`, as Unity's console module makes it for a package (`PostProcessGameCorePlayer.CreatePackage` in Unity 6000.3.24f1) and as the GDK's "Getting started packaging for Xbox consoles" says | `makepkg` fails |
| 4 | The layout filter of the PC tool, and `content-files.txt` | As for the PC tool |
| 5 | The package file check with the console profile | A file that breaks a deny rule, or a file that is on no allow rule of the console |
| 6 | `makepkg validate`, with the same options as `pack` | `makepkg` or the Submission Validator fails |
| 7 | `makepkg pack`, with the key, `/symbolpaths` with `Symbols`, `Symbols\Data\Native` and `Symbols\Data\Plugins` (the folders that Unity's console module names), the validator folder, `/validationcritical` and `/loggable` | `makepkg` or the Submission Validator fails |
| 8 | The validator log: Success with no failure. The tool prints the IDs of the warnings. | A result other than Success, or a failure |
| 9 | The package manifest `package-manifest.json`, kind `NetRumble console package`, schema version 2: the fields of the PC manifest, with one SHA-256 of the game configuration, the IDs of the validator's warnings, and the Build Type of the console | — |

The key:

- `-TestKey` gives `makepkg pack` no key option. Then `makepkg` uses the test key that every devkit knows: the Package Encryption "Development" of Unity's console module, which adds no option to `makepkg` (the module's manual, "Xbox build settings reference"). `xbapp install` installs such a package on a devkit. Its upload is not protected, so the GDK recommends a stable key for a package that you submit.
- `-KeyFile` gives `/lk` with your LEKB file, with the rules of [the key](#the-key). The GDK recommends `/lk` for a console package for devkit tests and for the submission ("Getting started packaging for Xbox consoles").

`-GdkEdition <edition>` packages a console build of another GDK edition, as for the PC tool.

`-UnityDataDir <path to Editor\Data>` names a Unity install outside the Unity Hub folder, as for the PC tool.

`-Validator <SubmissionValidator.dll>` names a validator on this PC, such as the newest one that an earlier package run downloaded. Then the tool asks `makepkg` for no newer one (`/updatesubval`). Without it, the tool starts from the GDK's copy and asks for the newest one, as the PC tool does. The validator fails a package when a newer validator is out ("Available version" in the GDK's "Submission Validator quality checks").

```powershell
pwsh -NoProfile -File tools\package\New-ConsolePackage.ps1 -BuildFolder <console release build folder> -OutputFolder <new folder> -TestKey
```

Run it after the console build, with the overlay disabled, the `.meta` files of the textures given back with `git restore`, and `GDKSettings.cs` deleted ([console overlay, steps of a console build](../console-overlay/README.md#steps-of-a-console-build)).
