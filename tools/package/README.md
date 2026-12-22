# The package tool

`New-PcPackage.ps1` makes the PC package of a NetRumble release build with [`makepkg`][makepkg], the packaging tool of the Microsoft Game Development Kit (GDK). [Make a package](../../docs/building.md#make-a-package) says when to use it. [Package a PC game][pc-packaging] explains PC packaging in general.

The tool dot-sources these steps from `PackageSteps.ps1`: `makepkg`, the release check, the layout and its filter, the input checks of the output folder and of the key, the validator log and the file records.

`New-PcPackage.ps1` runs on Windows PowerShell 5.1 or PowerShell 7. It needs the .NET SDK and the Unity install used by the [Editorless build](../unity-build/README.md) and [release checks](../release-check/README.md).

Both package tools use the project's Unity Editor version from the Unity Hub folder by default. If you installed it elsewhere, pass `-UnityDataDir` with the path to its `Editor\Data` folder so the release checks use that install.

## The console package tool

[`New-ConsolePackage.ps1`](New-ConsolePackage.ps1) packages a Series X|S release player and runs the [console release checks](../release-check/README.md#the-console-profile). It is not part of the Windows build. For the required GDK edition and Unity plug-ins, see [Console development](../../docs/console.md). Use the packaging and deployment documentation provided with your authorized console SDK; the commands below are for PC.

## What it does

The PC tool takes the output folder of the release build method `NetRumble.Editor.Build.ReleaseBuild.Run` ([Build a release player](../../docs/building.md#build-a-release-player)). That folder holds the build manifest `release-build.json` and the player in its folder `player`. A step runs only when every step before it passed.

| # | Step | What can stop it |
|---|---|---|
| 1 | The input checks | No build manifest, or a manifest of another kind or with a schema version other than 4. The build and this repository are at different commits, or a working tree has uncommitted changes. With `-GdkEdition`, `Assets/Plugins/GDK/GdkEdition.json` may be the only change. The manifest says that the build did not use the validated GDK edition, and `-GdkEdition` does not name the edition of the build. The player has no executable, no `MicrosoftGame.config` or no IL2CPP symbol folder. The output folder is not new or empty, or it overlaps the build folder. The key file is missing, is not an LEKB file, or is inside the repository, the build folder or the output folder. `makepkg.exe` is missing. `Assets/GDKSettings.cs` is there: each GDK player build writes it, and the Editorless build stops on it, so delete it and its `.meta` file ([Troubleshooting](../../docs/troubleshooting.md#a-new-assetsgdksettingscs-file-appears)). With `-UpdateVersion`: the version does not have four numbers from 0 to 65535, its last number is not 0, it is not higher than the version of the build, or the run has `-KeyFile`. |
| 2 | The [release check](../release-check/README.md#the-release-check): a new Editorless build of NetRumble's release profile `gdk-player`, then checks (a) to (c) on the code and checks (d) and (e) on the build | The Editorless build fails, or a check finds a development feature in the release build |
| 3 | `makepkg genmap` writes the layout of the player folder | `makepkg` fails |
| 4 | The layout filter removes each file group whose source folder must not ship: the folders whose names hold `DontShipItWithYourGame` or `DoNotShip`, as Unity's GDK tools do. The groups of the PC folders `XBOX-Unity-NetRumble_Data\Plugins\x86_64` and `XBOX-Unity-NetRumble_Data\Managed` map DLL files only, so the PDB files stay outside the package: Burst's PDB in the native plug-in folder, and the PDB files of the C# assemblies in `Managed`, which a Mono player has. Then the tool lists every file of the layout, with its path in the package, in `content-files.txt`. `makepkg genmap` writes the folders from the root of the content, such as `.` and `.\XBOX-Unity-NetRumble_Data`, and the paths in the list drop the `.`. | A file group has no source folder, has a source folder outside the content, has a destination that leaves the root of the package, or maps a file twice |
| 5 | The package file check of [`tools/release-check`](../release-check/README.md#the-package-file-check) on `content-files.txt` | A file that breaks a deny rule, or a file that is on no allow rule |
| 6 | Only with `-UpdateVersion`: the update content. The tool copies each file of the layout into the folder `content`, at its path in the player folder, and raises `Identity/@Version` in that copy of `MicrosoftGame.config` ([an update package of the same build](#an-update-package-of-the-same-build)). Steps 7 and 8 pack the folder `content`. | A file group of the layout has its source folder outside the player folder. `MicrosoftGame.config` is not UTF-8 text, or it does not have exactly one `Identity` element with the version of the build manifest and exactly one `Version` attribute in the start tag of `Identity`. The change would change more of the file than that attribute. |
| 7 | `makepkg validate`, with the same options as `pack` | `makepkg` or the [Submission Validator][subval] fails |
| 8 | `makepkg pack /pc`, with the key, the IL2CPP symbol folder for the symbol bundle, and the newest Submission Validator (`/updatesubval`). `/validationcritical` makes a validator failure fail `makepkg`. | `makepkg` or the Submission Validator fails |
| 9 | The validator log: its result must be Success, with no failure. The tool prints the failures, with the content folder and the output folder masked. | A result other than Success, or a failure |
| 10 | The package manifest `package-manifest.json` | — |

The tool runs `makepkg` with an array of arguments, so no value is read as a command.

## How to run it

Run it from the repository, at the commit of the build, with a clean working tree. Keep the build folder and the output folder outside the repository, or in a folder that Git ignores, such as `out/`. The Editorless build of the release check needs the SDK copy in `Packages/microsoft.playfab.sdk` ([Open the project](../../docs/building.md#open-the-project)).

A package with makepkg's default key. It needs no key option and no key file:

```powershell
pwsh -NoProfile -File tools\package\New-PcPackage.ps1 -BuildFolder <build folder> -OutputFolder <new folder>
```

A test-key package, for a test on this PC. Install it with `wdapp install`:

```powershell
pwsh -NoProfile -File tools\package\New-PcPackage.ps1 -BuildFolder <build folder> -OutputFolder <new folder> -TestKey
```

A stable-key package, for Partner Center:

```powershell
pwsh -NoProfile -File tools\package\New-PcPackage.ps1 -BuildFolder <build folder> -OutputFolder <new folder> -KeyFile <your .lekb file>
```

An update package of the same build, with a higher version, for a test of an update on a PC, such as test case 003-16 ([an update package of the same build](#an-update-package-of-the-same-build)). It does not take `-KeyFile`:

```powershell
pwsh -NoProfile -File tools\package\New-PcPackage.ps1 -BuildFolder <build folder> -OutputFolder <new folder> -TestKey -UpdateVersion <1.0.N.0>
```

`-GdkEdition <edition>` deliberately packages a build of a GDK edition other than the validated one ([The GDK edition](../../docs/building.md#the-gdk-edition)). The edition must be the one in the build manifest. Such a package is not validated.

`-MakePkg <path>` names another `makepkg.exe`. The default is the `bin` folder of the GDK that the registry names, as in Unity's GDK tools.

Exit codes: 0 when the package is made and the validator says Success; 1 when a check or a `makepkg` step fails; 2 for a configuration or environment error.

## The key

The GDK recommends a stable key for packages you submit. A well-known test key is for local testing and does not protect the upload.

With no key option, the tool passes no key to `makepkg`, and `makepkg pack` uses its default encryption: a well-known test key ([makepkg][makepkg]). You need no key file.

The stable key is an LEKB file that you make once with `makepkg genkey` ([makepkg][makepkg]). Anyone who has both the key file and the package can decrypt the package, so the tool guards the key:

- Keep the key file outside the repository, the build folder and the output folder. The tool refuses a key file inside one of them.
- The tool never prints the path or the name of the key file. It masks them in the `makepkg` command line and in every line of `makepkg`'s output.
- `makepkg genkey` prints the full path of the key file that it makes: "Successfully generated" and the path. So make the key in a terminal that keeps no log, and never copy that output into a log, a mail or a report.
- The package manifest records only the kind of key: `stable key (/lk)`, `test key (/lt)` or `default key (no key option)`.
- Never upload the LEKB file. Partner Center takes the EKB file that `makepkg pack` writes next to the package.

`-TestKey` uses `/lt`, the test key that Unity's GDK tools use for a package that they install on this PC (`WindowsPlatformBuilder.cs`, lines 477-489, in `com.unity.microsoft.gdk.tools` 1.7.0). The [makepkg][makepkg] page does not list `/lt`.

## An update package of the same build

Test case 003-16, "Save-game compatibility" (XR-003), needs a release package and an update of it ([XR-003](../../docs/xr-compliance.md#xr-003-title-quality-for-submission)). With `-UpdateVersion`, the tool makes the second package from the same release build, so the version is the only difference between the two packages:

- The version has four numbers from 0 to 65535, with no sign and no leading zero, and its last number is 0: the rule that `NetRumble.Editor.Build.ReleaseGameConfig` checks for a release build. It must be higher than `identityVersion` of the build manifest, compared number by number from the first.
- A stable-key package (`-KeyFile`) does not take it. A package for Partner Center takes its version from its release build.
- The build folder stays as the build made it. The tool copies each file of the layout into the folder `content`, and it changes only the value of `Identity/@Version` in the copy of `MicrosoftGame.config`. It keeps every other byte of that file, its byte order mark included, and it checks that the documents before and after the change differ only in that attribute.
- The tool passes no `/contentid`, so a package and its update have the same content ID and the same product ID (`makepkg pack /?` of GDK 260404).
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

The tool writes the package manifest even when the package fails, so the record shows why.

[makepkg]: https://learn.microsoft.com/en-us/gaming/gdk/docs/features/common/packaging/deployment/makepkg
[subval]: https://learn.microsoft.com/en-us/gaming/gdk/docs/features/common/packaging/subval/submissionvalidator
[pc-packaging]: https://learn.microsoft.com/en-us/gaming/gdk/docs/features/common/packaging/overviews/packaging-getting-started-for-pc
