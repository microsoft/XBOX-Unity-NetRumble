# Editorless Unity build

This tool compiles the C# code of a Unity project without the Unity Editor.
It uses the compiler, the .NET host and the reference assemblies inside the Unity install.
It reads the same `Packages/manifest.json` and assembly definition files that Unity reads.
It needs no Unity license, because it does not start the Unity Editor. It is a static check, not a Unity build.
`tools/build.ps1` runs this build as one step of every static check.

## What the tool does

1. It reads `ProjectSettings/ProjectVersion.txt` and opens the Unity install with that version.
2. It reads `Packages/manifest.json` and resolves every package and dependency, as the Unity Package Manager does.
3. It gets each package from its source and checks each registry tarball against the SHA-1 in the registry metadata. It gets a Git package with the Git client, at one commit ([Git dependencies](#git-dependencies)).
4. It reads every assembly definition (`.asmdef`), assembly definition reference (`.asmref`), script and plug-in DLL of the packages and of `Assets`.
5. For each profile, it decides which assemblies compile, with which defines and with which references.
6. It compiles those assemblies in dependency order with Unity's own compiler.
7. It writes a build report in Markdown and JSON.

## How it differs from a real Unity build

- It runs no IL post-processors. Burst, Netcode and Collections change their assemblies after compilation in Unity. The DLLs of this tool are not usable at runtime.
- It runs no source generators. Unity runs its own generators from `Editor\Data\Tools\BuildPipeline`. Code that needs generated code fails here.
- It runs Roslyn analyzers only on NetRumble's PlayFab adapter assemblies, and only the analyzers that the command line names. See [Analyzers](#analyzers).
- It does not run IL2CPP and makes no player. It reads no scenes and no assets.
- Unity computes the defines inside the Editor. The tool takes them from [`profiles.json`](profiles.json). The sets of `gdk-player`, `gdk-player-dev` and `editor` are the sets of the Editor, with three exceptions, and the sets of `win64-player-dev` are reconstructed. The table in [Defines and their sources](#defines-and-their-sources) gives the source of each one.
- It does not read `Packages/packages-lock.json`. It resolves every time, as if the lock file were absent. So a Git dependency on a branch or a tag gets the newest commit of that branch or tag on each run. Unity keeps the commit in the lock file.
- It does not build the predefined assemblies, such as `Assembly-CSharp`. A script in `Assets` outside every assembly definition fails the build.
- It stops when `Assets/csc.rsp` or `Assets/mcs.rsp` exists. Unity adds the options in those files, and the tool cannot apply them the same way.

## Commands

Run these commands in Windows PowerShell 5.1 or PowerShell 7 from the repository root.

```powershell
# Every static check, with this build, the Unity analyzers and the allocation gate.
.\tools\build.ps1

# This build alone, in every profile of "all", without analyzers.
.\tools\unity-build\Invoke-UnityBuild.ps1

# Build one profile.
.\tools\unity-build\Invoke-UnityBuild.ps1 -BuildProfile gdk-player

# Build another Unity project, and write its output to another folder.
.\tools\unity-build\Invoke-UnityBuild.ps1 -ProjectRoot C:\path\to\UnityProject -OutputDir C:\path\to\output

# Compile the PlayFab adapter with an analyzer and a global analyzer configuration.
.\tools\unity-build\Invoke-UnityBuild.ps1 -Analyzer C:\path\to\Analyzer.dll -AnalyzerConfig C:\path\to\analyzers.globalconfig
```

The script builds the tool with the .NET SDK, then runs it.
The tool uses no NuGet packages. Relative paths count from the folder where you run the script.

Prerequisites:

- The .NET 8 SDK, feature band 8.0.400 or later. The repository root's [`global.json`](../../global.json) selects it.
- The Unity version of the project, installed by Unity Hub in `C:\Program Files\Unity\Hub\Editor\<version>`. Use `-UnityDataDir` for another `Editor\Data` folder.
- For the first run, access to `https://packages.unity.com`. Later runs use the cache.
- For a Git dependency, the Git client in a folder on the PATH, and access to the repository without a prompt. Unity needs Git 2.14.0 or later. The tool shows the version in its output, but it does not check it.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | Every profile passed. |
| 1 | At least one profile failed. The report gives the reasons. |
| 2 | Configuration or environment error: for example a missing Unity install, an unsupported manifest entry, a name that cannot be a file name, a Git error, a locked file, or a tool that did not build. |

A profile passes when all these points are true:

- Every assembly that the profile must compile compiles with zero errors.
- No assembly has a setup problem, such as two assembly definitions with one name.
- No PlayFab adapter assembly has a warning, analyzer warnings and XML documentation warnings included. `playFabAdapterAssemblies` in [`profiles.json`](profiles.json) names these assemblies: their names start with `NetRumble.Adapters.PlayFab`. This holds from every package source, also an immutable one. See [Assembly rules](#assembly-rules) and [Compiler options](#compiler-options).
- No assembly of the warning rule has a warning. `warningRule` in [`profiles.json`](profiles.json) names these assemblies by the starts of their names: today `NetRumble.`, NetRumble's own assemblies. They compile without the analyzers and without `-doc`. The failure reasons name each such warning, up to ten, with its file relative to the project root.

The report lists the warnings of the warning rule and the third-party warnings separately. Third-party warnings do not fail a profile.

## Analyzers

The tool takes Roslyn analyzers from the command line: `-Analyzer` for analyzer DLLs, and `-AnalyzerConfig` for global analyzer configuration files.
Each option can name several files. The tool has no analyzer path of its own.

- Only the PlayFab adapter assemblies get the analyzers, in every profile. Their response files get `-a:"<DLL>"` and `-analyzerconfig:"<file>"`.
- An analyzer warning in a PlayFab adapter assembly fails the profile, like any other warning there.
- The report lists each analyzer file with its SHA-256. It also shows the analyzer options of each PlayFab adapter assembly.
- An analyzer configuration without an analyzer stops the tool with exit code 2.

`build.ps1` passes Microsoft.Unity.Analyzers and `tools/alloc-gate/analyzers/unity-analyzers.globalconfig`, which raises the analyzers' diagnostics to warnings.
The allocation gate's README describes the package and its pinned hashes.

## Where output goes

Everything goes under `tools/unity-build/out/`. Git ignores that folder.

| Path | What it holds |
|---|---|
| `out/run/report/build-report.md` | The report for people: profiles, analyzers, packages, defines, and one line per assembly |
| `out/run/report/build-report.json` | The same report with every detail, such as all warnings and errors |
| `out/run/<profile>/bin/` | The compiled DLLs and portable PDBs, and the XML documentation file of each PlayFab adapter assembly |
| `out/run/<profile>/rsp/` | One compiler response file per assembly |
| `out/run/<profile>/log/` | The compiler output per assembly |
| `out/run/<profile>/assemblies.json` | The result of each assembly in the profile, for tools. It names `tool`, `schemaVersion` (now 2), `profile`, `playFabAdapterAssemblyPrefix` and `binFolder`. For each assembly it gives `name`, `playFabAdapter`, `status` (`compiled`, `skipped`, `failed`, `not built` or `blocked`) and `reason`. For a compiled assembly, `dllSha256` and `pdbSha256` give the SHA-256 of its DLL and PDB after the compile. For a compiled PlayFab adapter assembly, `references` lists each file of the compile's `-r:` options with its `path` and `sha256`. For a player profile, `classLibrary` gives the `folder` and the `files` of the profile's class library, each with its SHA-256. The allocation gate reads assemblies and PDBs only at the paths that this result names. |
| `out/cache/registry/` | Registry metadata and downloaded tarballs |
| `out/cache/pkg/<hash>/` | Extracted packages, in folders named after the first 12 hex digits of the tarball SHA-1 |
| `out/cache/git/<key>/` | Git packages, one folder for each repository, commit and package path. See [The Git cache](#the-git-cache). |
| `out/build/` | The build output of the tool itself |

`-OutputDir` replaces `out/run`. The tool uses only an empty folder or a folder that it made before.
It cleans the profile folders on every run. The cache stays.
Before any step that can fail, each run deletes the `assemblies.json` of every profile folder.
So a failed run, or a run of one profile, leaves no older result that a tool could take for a result of this run.
Extraction folder names are short because Windows long paths may be off.
Run one build at a time from one tool folder, because the runs share the cache and the tool's own build output.

The tool extracts each package into a `<hash>.partial` folder first. It renames the folder only after the last file is in place.
It never uses a `.partial` folder. When an earlier run left one behind, the tool deletes it and extracts the package again.

Antivirus scanners and the Windows Search indexer open new files for a moment, and Windows then refuses to rename or delete them.
So the tool waits and tries again a few times when it renames, deletes or replaces a file or a folder.
The run output shows each new attempt. If the last attempt fails, the tool names the path and the number of attempts, and it exits with code 2.
[`RetryingFileSystem.cs`](UnityBuild/Infrastructure/RetryingFileSystem.cs) holds the number of attempts and the waits.

## Names from project and package files

Packages and projects name some of the files that the tool writes. The tool guards those writes in two layers.

1. It checks each such value where it reads it. A bad value stops the tool with exit code 2, and the message names the file that holds it.
   - An assembly name must be one safe file name, because the tool writes `<name>.dll`, `.pdb`, `.rsp` and `.log`.
     A safe file name is not empty, `.` or `..`. It has no `/`, `\`, `:` or other character that Windows forbids in a file name.
     It does not start or end with white space, and it does not end with a dot.
     It is not a Windows device name, such as `CON`, `NUL`, `COM1` or `LPT1`, in any case, with or without an extension.
   - A version define must be a C# symbol, because the compiler gets it on its command line as `-define:<symbol>`.
   - A package name must have 1 to 214 characters, and only lowercase letters, digits, `-`, `_` and `.`. It must also be a safe file name, because the cache stores `<name>.json`. The tool checks no other naming rule of a third-party package.
   - A version must be a Semantic Versioning 2.0 version, build metadata included, because the cache stores `<name>-<version>.tgz`.
   - Each name in the path of a tarball entry must be a safe file name.
   - Each folder name in the `path` of a Git URL must be a safe file name, because the tool moves the files of that folder out of its Git checkout.
2. [`OutputRoot.cs`](UnityBuild/Infrastructure/OutputRoot.cs) owns every path that the tool writes, moves or deletes.
   It makes the canonical full path and compares it with the output folder or the cache folder, plus a trailing separator, ignoring case on Windows.
   It refuses a path outside that folder with exit code 2. The paths of the command line, such as `-OutputDir`, are the only paths that it does not check.

## Profiles

| Profile | What it builds | Engine reference assemblies | Class library | Optimize |
|---|---|---|---|---|
| `gdk-player` | The Windows x64 GDK player, release build, IL2CPP | `PlaybackEngines/windowsstandalonesupport/Variations/il2cpp/Managed` | `MonoBleedingEdge/lib/mono/unityaot-win32` | Yes |
| `gdk-player-dev` | The same player as a development build | The same as `gdk-player` | The same as `gdk-player` | Yes |
| `editor` | The Windows Editor with the GDK Standalone target active | `Managed/UnityEngine` | None | No |
| `win64-player-dev` | The Windows x64 IL2CPP development player with "Build for GDK" off and no Input System. Not in `all`. | The same as `gdk-player` | The same as `gdk-player` | Yes |

The profile `all`, the default, builds every profile except those with `"inAll": false` in [`profiles.json`](profiles.json).
Such a profile builds only when `-BuildProfile` names it. `build.ps1` and its allocation gate use `all`, so they do not build or check `win64-player-dev`.

A profile's `packageSamples` names packages whose samples it compiles.
A sample is a folder that the package's `package.json` lists under `samples`, such as `Samples~/<sample>`.
Unity hides such a folder until the Package Manager imports the sample into `Assets/Samples`, so no other profile compiles it.
The profile compiles each sample from its package folder, with the rules of `Assets` scripts.
The tool skips `Assets/Samples` in every profile, because an imported copy can be out of date.
`all` skips a profile whose sample package is not in the project, and the log says so. A profile that `-BuildProfile` names stops the build instead.
`build.ps1` runs no allocation gate on a profile with `packageSamples`: the gate checks the same PlayFab adapter in the player profile without the samples.

The player profiles compile assemblies for the asmdef platform `WindowsStandalone64`.
They compile as IL2CPP players. A PC development player uses Mono by default, but the release player and the console players always use IL2CPP, the stricter backend.
No profile compiles an XBOX console player yet, so the console code of NetRumble compiles in no profile. The `editor` profile compiles NetRumble's build methods. It skips `NetRumble.Editor.Console` and `NetRumble.Editor.Console.XboxOne`, because their define constraints need `UNITY_GAMECORE` ([platform defines](../../docs/platform-defines.md#code-that-only-a-console-can-compile)).
A console profile needs what a console compile with Unity 6000.3.24f1 and its module for XBOX Series X|S uses: the asmdef platform `GameCoreScarlett`; the engine assemblies of `PlaybackEngines/GameCoreScarlettSupport/Managed`; the API level `netstandard2.1`; the class library `MonoBleedingEdge/lib/mono/unityaot-win32`, as for Windows; and the console's own defines `UNITY_GAMECORE`, `UNITY_GAMECORE_SCARLETT`, `UNITY_GAMECORE_XBOXSERIES`, `UNITY_GAMECORE_API`, `PLATFORM_GAMECORE`, `PLATFORM_GAMECORE_SCARLETT`, `PLATFORM_GAMECORE_XBOXSERIES`, `PLATFORM_FAMILY_WINDOWSGAMES` and `PLATFORM_SUPPORTS_GXDK`, with `MICROSOFT_GDK_SUPPORT` and no `UNITY_STANDALONE` define. The console packages of the [console overlay](../console-overlay/README.md) are not on PCs without console access, so a console profile needs them too.
The `editor` profile compiles assemblies for the platform `Editor`, and it also compiles Editor-only assemblies.
A player compiles against the engine assemblies of the player variation, not against the Editor's.
Their APIs differ. For example, the IL2CPP `UnityEngine.CoreModule.dll` has no `AtomicSafetyHandle` constructor for `NativeArray<T>.ReadOnly`.
`Editor\Unity.dll` names the folder `Variations/il2cpp`.

A player profile's `classLibrary` is the class library that IL2CPP compiles into the player. Only a player profile can have one.
The build does not compile against it. It records every DLL in it, with its SHA-256, in the profile's `assemblies.json`.
The allocation gate scans those method bodies, and it reads the class library only from there.

All profiles use .NET Standard 2.1, Unity's default API compatibility level.
In the `editor` profile, Editor-only assemblies use .NET Framework 4.8, Unity's default for Editor assemblies.

## Defines and their sources

Status: **taken from the Editor** of Unity 6000.3.25f1 for `gdk-player`, `gdk-player-dev` and `editor`, and **reconstructed** for `win64-player-dev`.
Unity computes the defines inside the Editor. These sets come from the sources in the table.
[`profiles.json`](profiles.json) is the only place that the tool reads them from.
The report repeats every define and its group for each profile.

The Editor sets come from Unity 6000.3.25f1, with the Standalone target and "Build for GDK" on, after an Editor restart.
For the two player profiles, they are the defines of `CompilationPipeline.GetAssemblies(AssembliesType.Player)` with the development flag off and on.
For the `editor` profile, they are the defines in the response files of the Editor's own compile.
These three profiles have every define of the Editor sets, with three exceptions:

- The license defines stay out: `UNITY_PRO_LICENSE` in all three profiles, and `UNITY_TEAM_LICENSE` in `editor`. They come from the license of the seat, so another machine can have other values.
- `UNITY_INCLUDE_TESTS` stays out of the players. `AssembliesType.Player` gives it to both player sets, but that call includes the test assemblies.
- The `editor` profile keeps `/optimize-`. See [Compiler options](#compiler-options).

`win64-player-dev` needs "Build for GDK" off and no Input System, so its sets are reconstructed from the sources in the table.

| Group | Defines | Profiles | Source |
|---|---|---|---|
| `windows-standalone` | `UNITY_STANDALONE_WIN`, `UNITY_STANDALONE`, `PLATFORM_STANDALONE_WIN`, `PLATFORM_STANDALONE` | All | [Unity scripting symbol reference][symbols] for the `UNITY_` symbols. The `PLATFORM_` symbols are in the define table of `Editor\Unity.dll`. |
| `arch-64` | `UNITY_64`, `PLATFORM_ARCH_64` | All | [Unity scripting symbol reference][symbols]; the define table of `Editor\Unity.dll` |
| `backend-il2cpp` | `ENABLE_IL2CPP` | Players | [Unity scripting symbol reference][symbols]. The release player and the console players use IL2CPP. |
| `backend-mono` | `ENABLE_MONO` | `editor` | [Unity scripting symbol reference][symbols]. The Editor runs scripts on Mono. |
| `api-netstandard-2.1` | `NET_STANDARD_2_0`, `NET_STANDARD`, `NET_STANDARD_2_1`, `NETSTANDARD`, `NETSTANDARD2_1` | All | [Unity scripting symbol reference][symbols]; [.NET profile support][profiles-doc] |
| `api-netframework-4.8` | `NET_4_6`, `NET_UNITY_4_8` | Editor-only assemblies in `editor` | [Unity scripting symbol reference][symbols]; the define table of `Editor\Unity.dll` |
| `engine-features` | `ENABLE_VR`, `TEXTCORE_1_0_OR_NEWER`, `TEXTCORE_FONT_ENGINE_1_5_OR_NEWER`, `TEXTCORE_TEXT_ENGINE_1_5_OR_NEWER`, `TEXTCORE_FONT_ENGINE_1_6_OR_NEWER` | All | [Unity scripting symbol reference][symbols] for `ENABLE_VR`. The `TEXTCORE_` symbols are in the define table of `Editor\Unity.dll`. |
| `standalone-engine-features` | 62 engine defines, such as `ENABLE_AUDIO`, `ENABLE_PHYSICS`, `ENABLE_CLOUD_SERVICES_ANALYTICS` and `ENABLE_GENERATE_NATIVE_PLUGINS_FOR_ASSEMBLIES_API`. [`profiles.json`](profiles.json) lists them all. | All but `win64-player-dev` | The Editor sets: the Editor gives them to each assembly of the three profiles. `ENABLE_GENERATE_NATIVE_PLUGINS_FOR_ASSEMBLIES_API` is also in the engine feature table of `Editor\Unity.dll`. |
| `standalone-platform-features` | 10 platform defines, such as `PLATFORM_SUPPORTS_MONO` and `RENDER_SOFTWARE_CURSOR`. [`profiles.json`](profiles.json) lists them all. | All but `win64-player-dev` | The Editor sets: the Editor gives them to each assembly of the three profiles. |
| `input-system` | `ENABLE_INPUT_SYSTEM` | All but `win64-player-dev` | [Unity scripting symbol reference][symbols]. The Player setting "Active Input Handling" is "Input System Package (New)", the value in Unity's 6000.3.25f1 project template. |
| `gdk` | `MICROSOFT_GDK_SUPPORT` | All but `win64-player-dev` | `com.unity.microsoft.gdk.tools` 1.7.0, `Editor/GdkEditorHelpers.cs` line 22. `GdkSettingsProvider.cs` lines 415-446 add it to the Standalone defines when "Build for GDK" is on. |
| `debug-checks` | `DEBUG`, `TRACE`, `UNITY_ASSERTIONS`, `ENABLE_PROFILER` | `gdk-player-dev`, `editor`, `win64-player-dev` | [Unity scripting symbol reference][symbols] for `DEBUG` (the same as `UNITY_EDITOR` or `DEVELOPMENT_BUILD`) and `UNITY_ASSERTIONS`. `TRACE` and `ENABLE_PROFILER` are in the define table of `Editor\Unity.dll`. `UnityEngine.CoreModule.dll` makes `Assert` methods depend on `UNITY_ASSERTIONS` and `Profiler.BeginSample` on `ENABLE_PROFILER`. |
| `profiler-assistant` | `ENABLE_PROFILER_ASSISTANT_INTEGRATION` | `gdk-player-dev`, `editor` | The Editor sets: the Editor gives it to the development player and the Editor, and not to the release player. |
| `development-build` | `DEVELOPMENT_BUILD` | `gdk-player-dev`, `win64-player-dev` | [Unity scripting symbol reference][symbols] |
| `editor` | `UNITY_EDITOR`, `UNITY_EDITOR_64`, `UNITY_EDITOR_WIN`, `ENABLE_UNITY_COLLECTIONS_CHECKS`, `ENABLE_BURST_AOT` | `editor` | [Unity scripting symbol reference][symbols]; the define table of `Editor\Unity.dll` |
| `editor-tests` | `UNITY_INCLUDE_TESTS` | `editor` | `UnityEditor.dll`, `EditorCompilationInterface.GetAdditionalEditorScriptCompilationOptions`: the Editor compiles with test assemblies. Input System and Netcode code needs it in the Editor. |
| `unity-version` | `UNITY_6000`, `UNITY_6000_3`, `UNITY_6000_3_25`, and `UNITY_X_Y_OR_NEWER` from 5.3 to 6000.3 | All | [Unity scripting symbol reference][symbols]; the release lines come from the define table of `Editor\Unity.dll` |
| `compile-only` | `CSHARP_7_OR_LATER`, `CSHARP_7_3_OR_NEWER` | All | `UnityEditor.dll`, `EditorBuildRules`: Unity adds them after the define constraint checks |
| `editor-only-assembly` | `UNITY_EDITOR_ONLY_COMPILATION` | Editor-only assemblies | `UnityEditor.dll`, `EditorBuildRules.ToScriptAssemblies` |
| `versionDefines` | The assembly's own version defines | Each assembly | [Conditionally including assemblies][includes] |

The tool never defines `UNITY_INCLUDE_TESTS` in a player, and it never defines the license symbols `UNITY_PRO_LICENSE` and `UNITY_TEAM_LICENSE`.

## Package resolution rules

The tool follows Unity's documented rules. Where the documentation is silent, it follows the Package Manager server of Unity 6000.3.25f1.
That server is `Editor\Data\Resources\PackageManager\Server\UnityPackageManager.exe`, and its JavaScript modules hold the rules.

1. The `dependencies` of `Packages/manifest.json` are the direct dependencies. The `dependencies` of each `package.json` are indirect dependencies ([Package dependency and resolution][upm-deps]).
2. Every folder directly under `Packages` with a `package.json` is an embedded package. It replaces a manifest entry with the same name ([Embedded dependencies][upm-embed]; server module `resolve.js`).
3. A `file:` path is relative to the `Packages` folder. It names a folder or a tarball ([Local folder or tarball paths][upm-local]).
4. A built-in package always resolves to the version that the Editor ships, whatever version is asked for ([Built-in packages][builtin]; server module `packages/built-in.js`).
5. Embedded, local, Git and built-in packages win over versions. Pinned direct dependencies win next. Direct versions come after them ([Package version conflict and resolution][upm-conflicts]). An embedded, local, Git or pinned package also satisfies every request for its name without a registry lookup, so it can stand for a package that the registry does not have (server module `dependencies/index.js`, `overridesCandidatesWithSameName`).
6. An indirect request below the Editor's minimum version for that package uses the minimum version. The minimum versions are in `Editor\Data\Resources\PackageManager\Editor\manifest.json` (server module `dependencies/version-resolution.js`). For example, the PlayFab SDK asks for `com.unity.microsoft.gdk.discovery` 1.1.0, and the build uses 1.3.0.
7. An indirect request lower than the project's own request for the same package does not take part (server module `dependencies/index.js`, `canBeVisited`).
8. Each package gets the highest version that a selected package requests. A direct version rises when another package needs more ([Package version conflict and resolution][upm-conflicts]).
9. A registry tarball must match the SHA-1 in `dist.shasum` of the registry metadata. The tool uses a tarball that the Editor bundles in `Editor\Data\Resources\PackageManager\Editor` when one exists, and checks it the same way.
10. A Git URL in the project manifest is a Git dependency. A `package.json` cannot declare one. See [Git dependencies](#git-dependencies).

Unclear points, and the deterministic choice the tool makes:

- Unity's server picks the solution with a SAT solver and the fewest upgrades. The tool computes "highest requested version" until nothing changes. Then it checks that every request is met. A project where the two methods differ is possible but not known.
- A direct dependency below the Editor's minimum version keeps its version. Unity raises it only when it upgrades the project, and the report notes it.
- The tool supports the default `resolutionStrategy` (`lowest`) only. It stops on scoped or custom registries and `testables` ([Project manifest][upm-manifest]).

## Git dependencies

The tool gets Git dependencies as the Unity Package Manager does. So a project can install the PlayFab adapter from a fixed commit and still use this build.
The rules come from the [Unity Manual][upm-git]. Where the manual is silent, they come from these modules of the Package Manager server: `utilities/git.js`, `git-exec.js`, `packages/git.js`, `packages/index.js` and `utilities/custom-packlist.mts`.

```json
{
  "dependencies": {
    "com.microsoft.playfab.kit": "https://github.example.com/org/repo.git?path=/Packages/com.microsoft.playfab.kit#9e72f9d5a6a3dadc38d813d8399e1b0e86781a49"
  }
}
```

### Which values are Git URLs

| Value in the project manifest | Git dependency? | Source |
|---|---|---|
| `git://host/repo` | Always | Manual; `isGitUrl` |
| `git+https://`, `git+http://`, `git+ssh://` or `git+file://` and the rest of the URL | Always. Git gets the URL without `git+`. | Manual; `isGitUrl`, `splitGitPackageUrl` |
| `https://`, `http://`, `ssh://` or `file://` and the rest of the URL | Only when the URL path ends with `.git` or `.git/` | Manual; `isGitUrl` |
| `git@host:path`, the SCP-like form of SSH | Always. The user name must be `git`. | Manual; `isGitUrl` (`scpRegex`) |
| `file:` without `//` | Never. It is a local path, also with `.git` at the end. | `packages/index.js`: Unity checks local paths first |

Every other `file:` value is a local path. Every other value must be a version.
A `file://` value with user information stops the tool, because a local path cannot hold it. The tool also never turns such a value into a network path.

### Path and revision

- `?path=/folder` names the package folder in the repository. The path counts from the repository root, with or without the first `/`. The folder must hold a `package.json` ([Manual][upm-git]).
- Unity requires `/` between folder names, and the `path` before the `#` (`splitGitPackageUrl`). Unity ignores empty and `.` folder names, and so does the tool.
- The tool also refuses a `path` that could leave the repository: a `..` folder name, a `:` (a drive letter), and a `//` at the start (a network share). Each folder name must be a safe file name ([Names from project and package files](#names-from-project-and-package-files)).
- The package folder and each folder above it must be folders (Git trees, mode `040000` in `git ls-tree`) of the commit. A symbolic link there could lead outside the checkout. So the tool stops before the checkout when one of them is a symbolic link, a file or a submodule.
- After the checkout, the tool also checks the disk. Every folder from the checkout root to the package folder, both included, must be a plain folder, not a symbolic link or a junction. The package's `package.json` must not be a symbolic link. Only then does the tool read the manifest or move a file.
- `#revision` names a branch, a tag or a full commit hash of 40 hex digits ([Manual][upm-git]). Without a revision, the tool uses the default branch of the remote, `HEAD`, as Unity does.
- Unity does not support a shortened commit hash. The tool stops when the revision is not a branch, not a tag and not a full commit hash. The message says so when the revision looks like a shortened hash.
- When a branch and a tag have the same name, Unity takes the tag. The tool does the same (`parseLsRemoteOutput`).
- The tool refuses a revision or a repository URL that starts with `-`. It also refuses a revision that cannot be a Git branch or tag name (the rules of `git check-ref-format`).
- Only the project manifest can declare a Git dependency. Unity does not support Git dependencies between packages ([Manual][upm-git]). A `package.json` with a Git dependency stops the tool.
- A Git package is immutable, as in Unity. Its third-party assemblies compile with `-warn:0`. The PlayFab adapter assemblies never do ([Assembly rules](#assembly-rules)).

### How the tool gets a Git package

1. It finds `git.exe` in a folder on the PATH. It does not look in the working folder.
2. A full commit hash names the commit. For a branch, a tag or no revision, `git ls-remote` gives the commit.
3. When the Git cache holds the package at that commit, the tool uses it. It runs no Git command.
4. Otherwise, the tool makes a new repository and fetches that commit alone (`git fetch --depth=1`). When the server refuses a commit that no branch or tag names, the tool fetches all branches once, as Unity does (`cloneGitPackage`).
5. It checks out the package folder. Then it moves the files to the cache. It leaves out the files that Unity leaves out (`COMMON_IGNORE_LIST` in `custom-packlist.mts`), files under a symbolic link, and names that the Unity asset database ignores.

Git cannot ask anything, so no prompt blocks the build:

- `GIT_TERMINAL_PROMPT=0`, as Unity sets it.
- `GCM_INTERACTIVE=never`: Git Credential Manager opens no sign-in window.
- `core.askPass` is empty, and the tool removes `GIT_ASKPASS` and `SSH_ASKPASS`. So Git and OpenSSH start no password program, such as the one of an editor's terminal.
- Git runs without a console window, and its input is empty.

So a private repository needs stored credentials or an SSH agent. Without them, the fetch stops with a Git error.

Other rules for each Git command:

- The tool gives Git a list of arguments. No shell reads them. `--` comes before every URL.
- `GIT_LITERAL_PATHSPECS=1`: the package path is a path, never a pattern.
- `GIT_LFS_SKIP_SMUDGE=1`: Git LFS downloads nothing.
- The tool removes the Git variables that name a repository, such as `GIT_DIR` and `GIT_INDEX_FILE`. A Git hook can set them for its own repository.
- No message, log line or report shows the user information of a URL. The tool finds it by the structure of the URL. In a URL with `//`, it is everything between `//` and the last `@` of the authority, which ends at the first `/`, `\`, `?` or `#`. A local path, which starts with a drive letter or with `file:` without `//`, has none. In every other value, such as `git@host:path`, it is everything before the last `@`. Quotes and white space do not end it.
- The tool writes `***` in place of the user information. In the output of Git, it first replaces the user information of the dependency's own URL, its user name and its password, wherever Git shows them, and then applies the same rules to every URL.
- When the tool cannot split a value safely, it does not show the value at all. Such a value has a control character, or an `@` after the authority of its URL. The message names the package and says that the value is not shown. The tool shows no query parameter other than `path`.

### The Git cache

- Each Git package is in `out/cache/git/<key>/`. `<key>` is the first 12 hex digits of the SHA-256 of the normalized repository URL, the commit and the package path.
- The normalized URL has no user information, a lowercase scheme and host, and no `/` at the end.
- The folder holds a `.complete` file with a format line and these three values. The tool uses the folder only when that file matches. Format 2 added the checks for symbolic links, so the tool fetches again what an older version cached.
- A complete folder never changes. Git works in `<key>.clone`. The tool moves the package files to `<key>.partial`, deletes `<key>.clone`, writes `.complete`, and renames the folder last.
- The tool never uses a `.partial` or a `.clone` folder. A failed fetch deletes both. When an earlier run left one behind, the tool deletes it and fetches the package again.
- Renames and deletes wait and try again, as in the tarball cache ([Where output goes](#where-output-goes)).

### What differs from Unity

- Unity keeps the commit of a branch or a tag in `Packages/packages-lock.json`. The tool reads no lock file, so it uses the newest commit on each run.
- Unity leaves out the files that a `.npmignore` or a `.gitignore` at the package root names. The tool does not apply these rules, so it stops when the package folder has such a file.
- Unity fetches Git submodules. The tool stops when the package folder has one.
- Unity fetches Git LFS files when the Git LFS client is installed. The tool never does. LFS files stay pointer files, as in Unity without the client.
- Unity accepts the hash of an annotated tag object. The tool accepts only the hash of a commit.
- Unity resolves `..` in `path` inside the repository. The tool stops.
- Unity accepts a Git URL with an `@` after its host. The tool stops, because it cannot tell which part is the user information. Write `@` and `/` in a user name or a password as `%40` and `%2F`.

### Failure messages

Each of these problems stops the build with exit code 2. The report gives the message.

| Problem | Message |
|---|---|
| A shortened commit hash | `<URL>: the repository has no branch or tag "<revision>", and the revision is not a full commit hash. Unity needs a branch name, a tag name or a full 40-digit commit hash. Unity does not support a shortened commit hash. Write all 40 hex digits.` |
| An unknown branch or tag | The same message, without the last two sentences |
| `..` in `path` | `<package>: the Git URL "<repository URL>" has the 'path' parameter "<path>". It must name a folder inside the repository, from the repository root: '..' names a parent folder.` |
| A `path` that is not in the commit | `<URL>: the commit <hash> has no folder /<path>.` |
| A symbolic link, a file or a submodule in `path` | `<URL>: /<folder> in the commit <hash> must be a folder, but it is a symbolic link. The build reads nothing through it.` The message names the first such folder, and says "a file" or "a Git submodule" for those. |
| A symbolic link or a junction on disk after the checkout | `<URL>: after the checkout of the commit <hash>, /<folder> is not a plain folder. A symbolic link or a junction there could lead outside the Git checkout, so the build reads nothing from it.` |
| A `package.json` that is a symbolic link | `<URL>: the package.json in /<path> of the commit <hash> is a symbolic link. The build reads nothing through it.` |
| A folder without a package manifest | `<URL>: the folder /<path> of the commit <hash> has no package.json.` |
| Another package name | `The dependency '<name>' points to <URL>, but that package is named '<other name>'.` |
| A Git dependency in a `package.json` | `<package ID> declares the Git dependency <name> "<URL>" in its package manifest. Unity supports Git dependencies only in the project manifest, Packages/manifest.json.` |
| An `@` after the host of a Git URL | `<package>: the Git URL has an '@' after its host, so the build cannot tell which part is the user information, and it does not show the URL. In a user name or a password, write '@', '/', '\', '?' and '#' as %40, %2F, %5C, %3F and %23.` |
| A control character in a Git URL | `<package>: the Git URL contains a control character. The build does not show the URL.` |
| A `file://` value with user information | `<package>: the 'file:' value has user information, or an '@' that the build cannot place. A local path cannot hold user information, so the build neither uses nor shows the value.` |
| A `.npmignore` or `.gitignore` file | `<URL>: the package folder has a <file> file. Unity leaves out the files that it names, and this build does not apply such rules.` |
| A Git submodule | `<URL>: the folder /<path> of the commit <hash> has a Git submodule. Unity fetches submodules, and this build does not.` |
| No Git client | `A Git dependency needs the Git client, but no folder on the PATH has git.exe. Install Git 2.14.0 or later (Unity Manual, Git dependencies).` |
| A Git command fails, for example without access | `<URL>: Git could not <step> (exit code <code>). Git said: "<output of Git>"` |

In every message, a value that the tool cannot split safely becomes `(a value that the build does not show, because it cannot remove its user information safely)`.

## Assembly rules

The rules follow the Unity Manual and `UnityEditor.dll` 6000.3.25f1 (`CustomScriptAssembly`, `EditorBuildRules`, `EditorCompilation`).

- A script belongs to the assembly definition or reference in its folder or the nearest parent folder ([Assembly definitions][asmdef-intro]). An assembly definition without scripts makes no assembly.
- Unity ignores hidden assets: names that start with `.`, names that end with `~`, `cvs`, and `.tmp` files ([Special folder names][special]). So does the tool, except for the samples that a profile's `packageSamples` names.
- `includePlatforms` and `excludePlatforms` decide the platforms. An empty list means all platforms. An assembly whose only platform is `Editor` is Editor-only ([Assembly Definition Inspector reference][asmdef-inspector]).
- Every `defineConstraints` entry must hold. An entry may use `!` and `||`. Constraints see the profile's defines and the assembly's version defines ([Conditionally including assemblies][includes]).
- `versionDefines` use the resource `Unity` (the Editor version) or a resolved package, built-in modules included. An invalid expression defines nothing and gives a warning ([Conditionally including assemblies][includes]).
- References use an assembly name or `GUID:` plus the GUID in the `.asmdef.meta` file. Unity ignores a reference to an assembly that does not exist or does not build in the profile ([Referencing assemblies][asmdef-refs]).
- A player never compiles test assemblies (constraint `UNITY_INCLUDE_TESTS` or `UNITY_TESTS_FRAMEWORK`). The Editor compiles them only for embedded and local packages and for `Assets`.
- Every custom assembly also references `UnityEngine.UI`, and in the Editor `UnityEditor.UI`. Assemblies with `noEngineReferences` and IL post-processor assemblies do not (`AutoReferencedPackageAssemblies` in `UnityEditor.dll`).
- An assembly references every plug-in DLL that supports the platform and has "Auto Reference" on. With `overrideReferences`, it references only the DLLs that `precompiledReferences` names ([Referencing assemblies][asmdef-refs]).
- The `.dll.meta` file decides the platforms of a plug-in. With "Any Platform" on, the "Exclude" settings apply. Otherwise the platform's own "enabled" setting applies ([Plug-in Inspector][plugin-inspector]).
- `autoReferenced` matters only for the predefined assemblies. The tool does not build those.
- `noEngineReferences` removes the UnityEngine and UnityEditor reference assemblies.
- Each built-in module package, such as `com.unity.modules.physics`, adds its `UnityEngine.<Name>Module.dll`. Engine modules without a package are always referenced.
- IL post-processor assemblies (`Unity.*.CodeGen`, `Unity.*.Compiler` and similar) also reference `Unity.CompilationPipeline.Common.dll`.
- `allowUnsafeCode` adds `/unsafe+`.
- Assemblies in immutable packages (registry, built-in and tarball packages) compile with `-warn:0`, so their warnings never show ([Package types][upm-concepts]).
- The PlayFab adapter assemblies never get `-warn:0`, whatever their package source. This differs from Unity on purpose. A customer game often installs the PlayFab adapter from an immutable source, such as a Git URL or a tarball. Its compiler and analyzer warnings must still fail the profile. `playFabAdapterAssemblies` in [`profiles.json`](profiles.json) names these assemblies.

## Compiler options

The tool runs `Editor\Data\DotNetSdkRoslyn\csc.dll` (Roslyn 4.3.1) with `Editor\Data\NetCoreRuntime\dotnet.exe` (.NET 6.0.21).
It passes the options that `Tools\BuildPipeline\ScriptCompilationBuildProgram.exe` writes:

- `/nostdlib /noconfig`, `-target:library`, `-langversion:9.0`, `/deterministic`, `/debug:portable`, `/nologo`, `/RuntimeMetadataVersion:v4.0.30319`, `/utf8output`, `/preferreduilang:en-US`
- `/optimize+` for the player profiles, and `/optimize-` for the Editor (code optimization "Debug").
  An Editor in batch mode compiles with `/optimize+` (code optimization "Release").
- `/nowarn:0169 /nowarn:0649 /nowarn:0282 /nowarn:1701 /nowarn:1702`, because "Suppress Common Warnings" is on in Unity's project template
- The environment variables `DOTNET_MULTILEVEL_LOOKUP=0` and `DOTNET_SYSTEM_GLOBALIZATION_USENLS=1`

For the PlayFab adapter assemblies, it also passes `-a:` and `-analyzerconfig:` for the files that the command line names (see [Analyzers](#analyzers)).

For the PlayFab adapter assemblies, it also passes `-doc:` with the file `<assembly name>.xml` in the profile's `bin` folder.
With this option, the compiler writes the XML documentation file and checks the XML documentation.
It warns about a public type or member without XML documentation (CS1591), and about a parameter without a `<param>` tag when other parameters of its member have one (CS1573).
It also warns about malformed XML documentation. Examples are badly formed XML (CS1570), a `<param>` tag for a parameter that does not exist (CS1572), and a `cref` that the compiler cannot resolve (CS1574).
Each of these warnings fails the profile, like every other PlayFab adapter warning.
Other assemblies compile without `-doc`. The option does not change the compiled DLLs or PDBs.

## Files

| File | What it is |
|---|---|
| [`Invoke-UnityBuild.ps1`](Invoke-UnityBuild.ps1) | The entry script |
| [`profiles.json`](profiles.json) | The profiles, the define groups and their sources, the compiler options, the names of the PlayFab adapter assemblies, and the warning rule |
| `UnityBuild/Packages/` | Package resolution, the registry client, the tarball cache, the Git client and the Git cache |
| `UnityBuild/Assemblies/` and `UnityBuild/Assets/` | Assembly definitions, `.meta` files and the asset catalog |
| `UnityBuild/Planning/` | Platform, define constraint, version define, reference and analyzer rules per profile |
| `UnityBuild/Compilation/` | The compiler call and the build order |
| `UnityBuild/Reports/` | The report model, the pass rule and the report writers |

[symbols]: https://docs.unity3d.com/6000.3/Documentation/Manual/scripting-symbol-reference.html
[profiles-doc]: https://docs.unity3d.com/6000.3/Documentation/Manual/dotnet-profile-support.html
[includes]: https://docs.unity3d.com/6000.3/Documentation/Manual/assembly-definition-includes.html
[upm-deps]: https://docs.unity3d.com/6000.3/Documentation/Manual/upm-dependencies.html
[upm-embed]: https://docs.unity3d.com/6000.3/Documentation/Manual/upm-embed.html
[upm-local]: https://docs.unity3d.com/6000.3/Documentation/Manual/upm-localpath.html
[builtin]: https://docs.unity3d.com/6000.3/Documentation/Manual/pack-build.html
[upm-conflicts]: https://docs.unity3d.com/6000.3/Documentation/Manual/upm-conflicts.html
[upm-manifest]: https://docs.unity3d.com/6000.3/Documentation/Manual/upm-manifestPrj.html
[upm-git]: https://docs.unity3d.com/6000.3/Documentation/Manual/upm-git.html
[upm-concepts]: https://docs.unity3d.com/6000.3/Documentation/Manual/upm-concepts.html
[asmdef-intro]: https://docs.unity3d.com/6000.3/Documentation/Manual/assembly-definitions-intro.html
[special]: https://docs.unity3d.com/6000.3/Documentation/Manual/SpecialFolders.html
[asmdef-inspector]: https://docs.unity3d.com/6000.3/Documentation/Manual/class-AssemblyDefinitionImporter.html
[asmdef-refs]: https://docs.unity3d.com/6000.3/Documentation/Manual/assembly-definitions-referencing.html
[plugin-inspector]: https://docs.unity3d.com/6000.3/Documentation/Manual/plug-in-inspector.html
