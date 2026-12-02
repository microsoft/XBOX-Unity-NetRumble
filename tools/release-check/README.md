# The release checks

`ReleaseCheck` is a small .NET tool with NetRumble's release checks. `Invoke-ReleaseCheck.ps1` builds it and runs one check. The rules of the checks are in [`release-rules.json`](release-rules.json).

| Command | Check | Who runs it |
|---|---|---|
| `files` | The package file check: each file of a package's layout must be on the allow list, and no file may break a deny rule | The [package tools](../package/README.md), before `makepkg validate` and `makepkg pack` |
| `code` | The release check of the code, checks (a) to (c): the development assemblies keep their define constraint, the release profile of the Editorless build skips them, and no release assembly holds a development type. With `-Base`, also [the rule of the base](#the-rule-of-the-base) | Each change: one of [NetRumble's checks of each change](../../docs/building.md#check-each-change), after NetRumble's Editorless build, with `-Base`. The package tool, on a new Editorless build of NetRumble's release profile `gdk-player`, without a base |
| `build` | The release check of a release build, checks (d) and (e): the build manifest names no development option, and the player's IL2CPP metadata holds no development name | The package tools, on the output folder of a release build method |

`files` and `build` check the Windows player of a PC package, or with `-Profile console` the console player of a console package for XBOX Series X\|S ([the console profile](#the-console-profile)).

`tools/build.ps1` runs the `code` command with base `origin/main`, as one of NetRumble's [checks of each change](../repository-checks.md#the-build-checks-buildps1). It does not run `files` or `build`. The .NET SDK compiles the tool with no warning, and Windows PowerShell 5.1 and PowerShell 7 parse the script with no error.

## How to run it

```powershell
pwsh -NoProfile -File tools\release-check\Invoke-ReleaseCheck.ps1 -Command files -List <content-files.txt>
pwsh -NoProfile -File tools\release-check\Invoke-ReleaseCheck.ps1 -Command code -Editorless <NetRumble's Editorless build folder> -Base <base commit>
pwsh -NoProfile -File tools\release-check\Invoke-ReleaseCheck.ps1 -Command build -Editorless <NetRumble's Editorless build folder> -BuildFolder <release build folder>
pwsh -NoProfile -File tools\release-check\Invoke-ReleaseCheck.ps1 -Command files -Profile console -List <content-files.txt>
pwsh -NoProfile -File tools\release-check\Invoke-ReleaseCheck.ps1 -Command build -Profile console -Editorless <NetRumble's Editorless build folder> -BuildFolder <console release build folder>
```

`-Profile pc|console` is only for `files` and `build`: the kind of release player. `pc` is the default. `-Rules <file>` names another rules file. The default is `release-rules.json` next to the script. `-Repo <folder>` names another repository for `code` and `build`. The default is the repository of the script. The Editorless build folder is the output folder of `tools/unity-build/Invoke-UnityBuild.ps1` for NetRumble, with the profile `gdk-player`, from the same commit as the source. `-Base <commit>` is only for `code`: the commit that the change starts from, such as `origin/main`. Without it, the rule of the base does not run, and the report says so.

Exit codes: 0 when the check passes; 1 when it fails; 2 for a configuration or environment error, or when the tool does not build. The script runs `dotnet build` from its own folder, so the repository's `global.json` chooses the .NET SDK. The build output goes to `out/build`, which Git ignores.

## The package file check

The package tool lists each file of the layout, after it removes the folders that must not ship, in `content-files.txt`: one path in the package on each line. The check reads that list, and it fails:

- each file that matches a deny rule, also when an allow rule names it;
- each file that matches no allow rule.

An allow rule that matches no file is a note. It does not fail the check, because some files come only with some settings, such as `Resources.pri`.

The paths of the rules use `/` between their parts, and they ignore case. `*` matches any characters in one part of a path, and `?` matches one character. `**/` matches any number of whole folders, also none, and `/**` at the end matches everything below a folder. Each rule gives its reason in `why`, and a failure prints it.

### The allow list

The list names Unity's player files at the root, the game configuration and the images of the shell visuals, and the folders of the data folder `XBOX-Unity-NetRumble_Data`. The names follow the product name, `XBOX-Unity-NetRumble`. A new product name needs new rules, and also a new `MultiplayerProtocol` in the game configuration.

Some files of a development player are not on the list:

- `D3D12/d3d12SDKLayers.dll` is the debug layer of the Direct3D 12 Agility SDK. Unity copies it only into a development player. No allow rule names it, and a deny rule does.
- `WinPixEventRuntime.dll` is the PIX event runtime for PC. It is not `PIXEvt.dll`, the console library that the deny rules name. Unity copies it only into a development player. No allow rule names it, so a release player that gets it fails the check.

Some rules are for files that only some settings make:

- `Resources.pri` and `en-US/*.png`. The Windows entry of the GDK settings uses the shell visuals mode `CopyOnly`. Unity's GDK tools then copy `Resources.pri` and every PNG of the folder of the game configuration, with its subfolders, so `en-US/*.png` allows the copies of the images in the language folder. The mode `RunMakePriAndCopy` also makes `Resources.pri`.
- `XBOX-Unity-NetRumble_Data/StreamingAssets/**`. Unity makes this folder only for a project with streaming assets, and NetRumble has none.

### The deny rules

| Rules | Why | Source |
|---|---|---|
| `.c`, `.cpp`, `.cxx`, `.cs`, `.h`, `.lib`, `.obj`, `.pdb`, `.sym` and `.xbe` files | The Submission Validator fails source, symbol and legacy files ("Foreign file") | [Submission Validator quality checks][dd-svtests]; the validator's release notes, line 403 (`.pdb`, `.h`, `.cpp` and `.cxx`) |
| `*.alt.exe` and `*.alt.dll` | Dynamic Debugger binaries. The validator warns about them (`ILI_DynamicDebuggerBinary`). | The validator's release notes, line 78 |
| `PIXEvt.dll` | The non-retail PIX library of the console. The Submission Validator's binary scan fails a package with a non-retail library. | [Quality checks][dd-svtests] ("Binary scan") |
| `d3d12SDKLayers.dll` | The debug layer of the Direct3D 12 Agility SDK. Unity copies it only into a development player. | The file lists of a release player and a development player of the same code: only the development player has it |
| The debug C and C++ runtimes of Visual C++: `ucrtbased.dll`, and names such as `msvcp140d.dll`, `vcruntime140_1d.dll`, `msvcp140d_atomic_wait.dll`, `mfc140ud.dll` and `msvcr110d.dll` | The binary scan fails a dependency on a debug runtime | [Quality checks][dd-svtests] ("Binary scan") |
| The DLL of each development assembly | Only the Editor and development builds compile them. The tool makes one rule for each assembly of `developmentAssemblies`, so the list is written once. | [Development code in a release player](../repository-checks.md#development-code-in-a-release-player) |
| `SubmissionValidator.dll`, `layout.xml`, `*.lekb`, `*.cekb` and `*.ekb` | Packaging files and keys. The package tool keeps them outside the content. | [makepkg][dd-makepkg]; the release record's key rule |
| `MicrosoftGame.config` or `Resources.pri` below the root | Only the files at the root count, and the validator fails another copy | [Quality checks][dd-svtests] ("Additional Resources.pri files") |
| `Thumbs.db` and `Thumb.db` | A thumbnail cache, which the foreign file check names | [Quality checks][dd-svtests] ("Foreign file") |

The deny rules see only names. The Submission Validator also scans the content of each binary, so a dependency on a debug library inside an allowed file shows only in its log.

## The release check

A release build must not contain a development feature ([Development code in a release player](../repository-checks.md#development-code-in-a-release-player)). The release check fails when a development feature is in a release build.

### The development code

The check finds the development code in the source, with the rules of `developmentCode`, so nobody keeps a list of names by hand. A type is development code when:

- its file belongs to a development assembly of `developmentAssemblies`: Unity compiles a code file into the assembly of the nearest folder above it with an assembly definition, and the check does the same;
- the first line of its file is a comment that says `DEVELOPMENT ONLY`, in NetRumble's code or in the PlayFab adapter's runtime code, such as `Assets/NetRumble/Development/Startup/AudioOutcomes.cs`, the writer of the audio lines;
- its file is a development file of the PlayFab adapter's runtime code: its first line is `#if UNITY_EDITOR || DEVELOPMENT_BUILD`, or its name starts with `Development`. The name rule still finds a file that lost its `#if`.

The check reads the type declarations of those files: a line with attributes and modifiers, then `class`, `struct`, `interface`, `enum` or `record`, and the name.

What the check does not see:

- Delegates, and the members that a development `#if` hides in a release file, such as `SignInServices.ReleaseDevelopmentSavePreparation` of the start-up. Such a member usually uses a development type, so the release profile does not compile without its `#if`, and the Editorless build fails.
- Without a base: a development type that moves into a release file without the `DEVELOPMENT ONLY` marker, or from a development assembly into a release assembly. The check finds the development code where the source declares it at the checked commit (`DevelopmentCode.Find`), so the moved type leaves the list, and check (c) does not see it. Check (e) reads the same list (`BuildCheck.Run`), so it has the same limit. [The rule of the base](#the-rule-of-the-base) closes this for each change.
- A move with a rename, and development code that no rule marks. Neither list holds it.
- Text in the string table that only development code uses. It stays in a release player, and it is harmless.
- A development behaviour behind a flag at run time. None is known today.

### Checks (a) to (c): the code

| Check | What fails it |
|---|---|
| (a) Constraints | A development assembly has no assembly definition at its path, has another name, or lost its define constraint `UNITY_EDITOR \|\| DEVELOPMENT_BUILD`. An assembly definition whose define constraints name `DEVELOPMENT_BUILD` is not on the list. |
| (b) Profile | The release profile `gdk-player` of the Editorless build has no record of a development assembly, or did not skip it. |
| (c) Names | An assembly of NetRumble or of NetRumble's PlayFab adapter that the release profile compiles holds a type with the name of a development type. The check reads each DLL only after its SHA-256 matches the record of the build. |

Check (c) compares type names without their namespaces, so it also finds a development type that moved to another namespace. So a release type must not share its name with a development type.

### The rule of the base

With `-Base <commit>`, check (c) also compares the change with the development code of its base commit. The tool reads that code with Git: the rules file of the base at the path of the rules file, then the folders that those rules name, with `git archive`. It finds the base's development code by the same rules as at the head (`BaseRule.Read`).

It fails when a type that was development code at the base is in the DLL of a release assembly of `gdk-player`, and the head declares that type in a file outside the head's development code. One line names the type, the base, the reason and the file that it had at the base, the release assembly, and the file of the head. A type that is still development code at the head is the business of check (c) itself. A type that stays behind a development `#if` is not in the DLL, so it does not fail.

A type that leaves the development code on purpose needs an entry in `developmentCode.promotions` of `release-rules.json`, with the type and its reason. Then the check notes the promotion and passes. Today the list is empty.

Without `-Base`, the rule does not run, and the report says so. The checks of each change pass the base: the commit that the change starts from.

The rule compares names, so it does not see a move with a rename. It knows only the development code that the base already had on its list, so it does not see development code that no rule ever marked. It does not see the members that a development `#if` hides in a release file.

### Checks (d) and (e): the build

| Check | What fails it |
|---|---|
| (d) Options | The build manifest `release-build.json` is not the manifest of a NetRumble release build with schema version 4, or it names a development build, script debugging, a profiler connection or deep profiling, in its flags or in its build options. The field names are the contract with the release build method (`NetRumble.Editor.Build.ReleaseBuildManifest`). The check does not read the field `playFabSdk`. |
| (e) Player | The player's IL2CPP metadata, `XBOX-Unity-NetRumble_Data/il2cpp_data/Metadata/global-metadata.dat`, holds a development name: the name of a development assembly, which is also the namespace of its types, or the name of a type of a marked file or of a development file of the PlayFab adapter. |

IL2CPP keeps the names of the types, the namespaces and the assemblies that a player holds in its metadata file, each one between two zero bytes. IL2CPP leaves out a type that no code uses, so the check sees only development code that a player holds.

A name that a release assembly or the class library also uses is not a sign of development code. So check (e) does not look for such a name, and a note names it. It does not read Unity's engine assemblies, so give development types names that only development code uses.

## The console profile

`files` and `build` have a console profile for the console player of XBOX Series X\|S: `-Profile console`, the tool's option `--profile console`. The console release build method `NetRumble.Editor.Build.ConsoleReleaseBuild.Run` makes that player ([NetRumble README](../../docs/console.md#build-a-console-player)), and the [console package tool](../package/README.md#the-console-package-tool) runs both checks. The PC profile is the default. `code` has no profile, because both players compile the same source.

| Rule | PC profile | Console profile |
|---|---|---|
| Allow list | `packageFiles.allow`: the files of the Windows player | `consolePackageFiles.allow`: the files of the folder `Loose`, the root of a console package. The executable, `MicrosoftGame.config`, `GameOS.Xvd`, Unity's `baselib.dll`, the GDK's `GameChat2.dll`, `libHttpClient.dll` and `XCurl.dll`, the retail runtime of Visual C++, the images of the shell visuals, and the data folder `Data`. |
| Deny rules | `packageFiles.deny`, and the DLL of each development assembly | The same rules, which have one home: `PIXEvt.dll`, the debug C and C++ runtimes, Dynamic Debugger binaries, source, symbol and packaging files, a second game configuration, and the DLL of each development assembly |
| (d) Build manifest | `release-build.json` of kind `NetRumble release build`, schema version 4 | `release-build.json` of kind `NetRumble console release build`, schema version 4 (`NetRumble.Editor.Build.ConsoleReleaseBuildManifest`) |
| (d) Development options | No development build, script debugging, profiler connection or deep profiling, in the flags or in the build options | The same, and: the build target of XBOX Series X\|S; the Build Type of Unity's console module is `Master`; the executable of the layout is the Master Player; the `MicrosoftGame.config` of the layout has no `DevelopmentOnly` element with content and no executable with `IsDevOnly="true"`, and it names the executable with `TargetDeviceFamily` `Scarlett` |
| (e) IL2CPP metadata | `XBOX-Unity-NetRumble_Data/il2cpp_data/Metadata/global-metadata.dat` of the player folder | `Loose/Data/Native/Data/Metadata/global-metadata.dat` of the player folder |
| (e) Development names | The development assemblies, and the types of the marked files and of the PlayFab adapter's development files | The same names |
| (e) Names that release code also uses | The DLLs and the class library of the Editorless profile `gdk-player` | The same profile: NetRumble has no Editorless profile of a console yet, and the console player compiles the same release assemblies with the console's defines. A name that only console release code uses would show as a problem, never as a missed name. |

Why each rule of the console exists:

- **The Build Type.** Unity's console module takes the player from the Build Type of its own build settings, whatever the build options say: its build program links the player of `Variations/master` for the Master Player and of `Variations/release` for the Development Player. The Development Player has logging, script debugging and the Unity Profiler (the module's manual, "Xbox build settings reference"). The console release build method sets the Master Player for its build, and the manifest records the Build Type that the build used.
- **The executable.** The manifest says what the build method set. The executable itself says which player the module copied: the debug directory of the Master Player names the symbols `GameCoreScarlettPlayerNoDevelopment_Master.pdb`, and the Development Player names `GameCoreScarlettPlayer_Release.pdb` (the two variations of the module of Unity 6000.3.24f1). So this rule does not depend on the build method.
- **The game configuration.** Microsoft GDK Tools for XBOX adds a `DevelopmentOnly` element with the debug ports 4600 and 4601 when one of the Editor's own development build settings is on (`XboxPlatformBuilder.CreateManifest` in `com.unity.microsoft.gdk.tools.xbox` 1.0.6), and the console release build method refuses those settings before it builds. The Game Config editor of Unity's GDK tools writes an empty `DevelopmentOnly` element on each save, and the console module copies it into the layout. An empty element holds no development property, so the check passes it. The GDK's documentation says that the Submission Validator fails a package with an `IsDevOnly` executable ("Executable Element (MicrosoftGame.config)").
- **No development argument.** The development aids that read the start-up's arguments compile only in development builds, and check (e) looks for the types of their files in the console player, as in the Windows player.
- **No `PIXEvt.dll` and no debug runtime.** The deny rules see names. The Submission Validator's binary scan also reads the imports of each binary of a console package ("Non-retail dependency"), so a dependency inside an allowed file shows in its log.

[dd-svtests]: https://devdocs.xbox.com/build/core-features/common/packaging/subval/submissionvalidator-tests
[dd-makepkg]: https://devdocs.xbox.com/build/core-features/common/packaging/deployment/makepkg
