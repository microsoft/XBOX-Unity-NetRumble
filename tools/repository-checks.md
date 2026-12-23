# Repository checks

> **You do not need this page to run, build or learn from the sample.**
> It is for contributors who change the code, the docs or the tools.

There are three kinds of checks:

- **CI runs the checks that need only Git and PowerShell.** They are the Unity `.meta` files, the static steps of `build.ps1`, the release dependencies and the versions file. CI runs them on pushes to `main`, pull requests and manual workflow runs ([`ci.yml`](../.github/workflows/ci.yml)).
- **The documentation check runs locally.** Like the CI checks, it needs no Unity Editor, SDK or secrets.
- **The build checks.** They compile the project with your Unity install, so they run only on your PC ([`build.ps1`](build.ps1)).

Run the metadata and documentation checks before you push:

```powershell
.\tools\unity-meta\Update-UnityMeta.ps1 -Check
.\tools\check-docs.ps1 -Base origin/main
```

Run the build checks for a change to the code:

```powershell
.\tools\build.ps1
```

These checks do not test the game.
Test your change by hand with the [manual test plan](../docs/manual-test-plan.md).
[CONTRIBUTING](../CONTRIBUTING.md) lists the rules for a contribution.

---

## Documentation links

[`tools/check-docs.ps1`](check-docs.ps1) uses PowerShell 7 and Git. It checks local Markdown links, images and heading anchors, including links inside issue forms. Each first-party Markdown page must be reachable by following links from the root README. The vendored PlayFab SDK pages are outside this check.

When preparing a pull request, use `-Base origin/main` to check tracked text files for references to Markdown pages removed by the change. Omit `-Base` to check the current tree without a comparison. The check is offline: open changed external links separately and confirm they reach the intended public page or section.

## The CI checks

[`ci.yml`](../.github/workflows/ci.yml) runs four jobs on `windows-latest` with PowerShell 7:

| Job | Command | What it checks |
|---|---|---|
| Unity `.meta` files | `.\tools\unity-meta\Update-UnityMeta.ps1 -Check` | Each file and folder in `Assets` has a valid `.meta` file ([below](#the-meta-files-unity-metaupdate-unitymetaps1)). |
| Static build checks | `.\tools\build.ps1 -StaticOnly` | Steps 1 to 5 of [the build checks](#the-build-checks-buildps1): platform defines, development code, line length, the PlayFab SDK pin and GDK Discovery. |
| Release dependencies | `.\tools\check-release-deps.ps1` | Every package comes from a public release or from the repository ([Release dependencies](#release-dependencies)). |
| Versions file | `.\tools\update-versions.ps1 -Check` | `tools/versions.json` is up to date and matches its schema ([The versions file](#the-versions-file)). |

The other steps of `build.ps1` need a Unity install, so CI does not run them.

## The `.meta` files: `unity-meta/Update-UnityMeta.ps1`

Unity needs a `.meta` file for each file and folder in `Assets`.
The `.meta` file holds the asset's GUID, and scenes and prefabs link assets by that GUID.
A file that you add outside the Editor has no `.meta` file until the Editor imports it.
A missing `.meta` file gets a new GUID on the next import, and every scene or prefab that links the file breaks.

```powershell
.\tools\unity-meta\Update-UnityMeta.ps1          # writes the missing .meta files
.\tools\unity-meta\Update-UnityMeta.ps1 -Check   # changes nothing, and fails on a missing one
```

The script walks `Assets` by default, and `-Root` gives another folder.
It skips the names that Unity ignores: names that start with a dot or end with a tilde, the name `cvs`, and names that end with `.tmp`.
The check also fails on a `.meta` file with no asset, a `.meta` file with no valid GUID, and two `.meta` files with the same GUID.
The script never changes or deletes an existing `.meta` file.
When you delete or move an asset, delete or move its `.meta` file with it.

## The build checks: `build.ps1`

[`build.ps1`](build.ps1) runs every static check of the code in one command.
It runs the steps below in this order.
A step runs only when every step before it passed.
Step 6, the setup check of the Microsoft Game Development Kit (GDK), only warns, so the steps after it run whatever its result is.
The summary at the end marks each step that did not run as "skipped".

| # | Step | What it checks |
|---|---|---|
| 1 | Platform defines | Rejects direct use of the console module's define in C# under `Assets`. [Platform defines](../docs/platform-defines.md) explains when to use a runtime check or a target-specific assembly instead. |
| 2 | Development code | A C# file outside the development and Editor assemblies may name `DEVELOPMENT_BUILD` only when [`dev-code-allow-list.txt`](dev-code-allow-list.txt) lists it. The step also fails when the list names a file that no longer names the define. New development code goes into a development assembly, not into the list. |
| 3 | Line length | No line of C# in `Assets/NetRumble` is longer than 120 characters. A line that starts with an interpolated or verbatim string is exempt, because splitting that string breaks it. An `#if` or `#elif` line is exempt, because C# cannot break a directive. |
| 4 | PlayFab SDK pin | The PlayFab SDK comes from the copy in `Packages/microsoft.playfab.sdk`. Its Git tree ID at `HEAD` is the one that [`release-dependencies.json`](release-dependencies.json) records, the folder has no uncommitted change, and `Packages/manifest.json` does not name the SDK. [`shared/SdkPin.ps1`](shared/SdkPin.ps1) holds this rule ([PlayFab SDK maintenance](../docs/sdk-maintenance.md)). |
| 5 | GDK Discovery | No local copy in `Packages/com.unity.microsoft.gdk.discovery` overrides the version from the Unity registry. |
| 6 | GDK setup | [`gdk-setup/Test-GdkSetup.ps1`](gdk-setup/Test-GdkSetup.ps1) checks that this PC builds with the project's GDK edition: `Assets/Plugins/GDK/GdkEdition.json` names the committed edition, that edition is installed, and the GDK libraries in `Assets/Plugins` are the files of that edition. This step only warns. Its result is `WARN`, never `FAIL`, and the next steps run. Each warning lists the steps to fix it ([The GDK edition](../docs/building.md#the-gdk-edition)). |
| 7 | Unity analyzers | [`alloc-gate/analyzers/Get-UnityAnalyzers.ps1`](alloc-gate/analyzers/Get-UnityAnalyzers.ps1) gets Microsoft.Unity.Analyzers once, and checks its pinned SHA-256. |
| 8 | Editorless build | [`unity-build/Invoke-UnityBuild.ps1`](unity-build/Invoke-UnityBuild.ps1) compiles the project's script assemblies with the Roslyn compiler of your Unity install, without the Editor. It builds each profile of [`profiles.json`](unity-build/profiles.json) that is part of "all": the GDK player, the GDK development player and the Editor. The PlayFab adapter compiles with Microsoft.Unity.Analyzers, and an analyzer warning fails the build. |
| 9 | Release check | [`release-check/Invoke-ReleaseCheck.ps1`](release-check/Invoke-ReleaseCheck.ps1) `-Command code` checks that the development assemblies keep their define constraint, that the release profile skips them, and that no release assembly holds a development type. With `-Base`, it also checks that no type that was development code at the base reaches a release assembly. |
| 10 | Allocation gate | [`alloc-gate/run-gate.ps1`](alloc-gate/run-gate.ps1) runs once for the GDK player profile and once for the GDK development player profile. It fails when a method marked `[HotPath]`, or code that it calls, can allocate managed memory that the allow list does not permit ([The allocation gate](../docs/sdk-maintenance.md#the-allocation-gate)). |
| 11 | EditMode tests | A batch Unity Editor runs the tests of `Assets/NetRumble/Tests/EditMode`. The step is skipped with `-SkipEditModeTests`, when no Editor of the project's version is installed, or when an open Editor holds the project. Then run the tests in the Test Runner. With `-RequireEditModeTests`, a missing or busy Editor is an error instead. An Editor that runs longer than `-EditModeTimeoutMinutes` is stopped with its child processes, and the step is an error. |

`build.ps1` takes these parameters:

| Parameter | Use |
|---|---|
| `-UnityDataDir <path to Editor\Data>` | Use a Unity install outside the Unity Hub folder. |
| `-AllowOtherEditorVersion` | Let the Editorless build use the Editor of `-UnityDataDir` when its version is not the one in `ProjectVersion.txt`. Use it to try the project on another Unity version. The EditMode tests' Editor then upgrades the project in place, so try it in a clone that you can reset. |
| `-Base <commit>` | The base of the release check's base rule. The default is `origin/main`. |
| `-StaticOnly` | Run steps 1 to 5 only. They need Git and PowerShell, and no Unity, .NET SDK or GDK. |
| `-SkipEditModeTests` | Run every static check, but start no Editor for the EditMode tests. |
| `-RequireEditModeTests` | Fail with exit code 2 when no Editor can run the EditMode tests, instead of skipping them. Use it on a build machine. |
| `-EditModeTimeoutMinutes <minutes>` | The longest time that the Editor may run the EditMode tests. The default is 60. |

You need:

- The Unity version in `ProjectSettings/ProjectVersion.txt`, with Windows Build Support (IL2CPP).
  The GDK player profile reads the IL2CPP class libraries, so the IL2CPP module is needed even though the PC player uses Mono.
  The build looks in the Unity Hub folder, `C:\Program Files\Unity\Hub\Editor\<version>`.
  Give another install with `-UnityDataDir`.
- The .NET 8 SDK. [`global.json`](../global.json) pins it for every tool.
- Git on the `PATH`.
- Network access on the first run, to get Microsoft.Unity.Analyzers and the packages that the Editorless build reads.
  The build checks the analyzer package's SHA-256 whatever the source.

| Exit code | Meaning |
|---|---|
| 0 | Every check passed. The GDK setup step can still show `WARN`. |
| 1 | A check failed. The summary names it, and the output above it gives each finding. |
| 2 | A check could not run, for example because Unity or the .NET SDK is missing. |

The build checks are a static check, not a Unity build.
A pass does not prove that the Editor imports the project or that a player runs.
Open the project in the Editor too.

## Development code in a release player

A release player must not contain a development feature.
The development assemblies have the define constraint `UNITY_EDITOR || DEVELOPMENT_BUILD`, so a release player does not compile them.
For example, see [`NetRumble.Development.Startup.asmdef`](../Assets/NetRumble/Development/Startup/NetRumble.Development.Startup.asmdef) and [`NetRumble.Development.Practice.asmdef`](../Assets/NetRumble/Development/Practice/NetRumble.Development.Practice.asmdef).
A project define named `DEVELOPMENT_BUILD`, `UNITY_EDITOR`, `DEBUG` or `UNITY_INCLUDE_TESTS` would turn that code on, so the release build refuses one ([`ReleaseSettings.cs`](../Assets/NetRumble/Editor/Build/ReleaseSettings.cs)).
When you add development-only code, put it in one of those assemblies, or behind the same define constraint.
Steps 2 and 9 of `build.ps1` check this rule.

## Release dependencies

[`check-release-deps.ps1`](check-release-deps.ps1) is not part of `build.ps1`. CI runs it on each pull request.
It checks that every package of the project comes from a public release or from the repository.
[PlayFab SDK maintenance](../docs/sdk-maintenance.md#the-release-dependency-check) explains it.

## The versions file

[`versions.json`](versions.json) lists the versions that NetRumble builds with, in one short file for tools to read.
[`versions.schema.json`](versions.schema.json) describes its form.
Do not edit `versions.json`. [`update-versions.ps1`](update-versions.ps1) writes it from the files that hold each version:

| Field | Source |
|---|---|
| `engine` | `ProjectSettings/ProjectVersion.txt` |
| `gdk.floor` | `minimumGdkEdition` in [`release-dependencies.json`](release-dependencies.json) |
| `middleware` | The PlayFab SDK record in `release-dependencies.json`, the version in `Packages/microsoft.playfab.sdk/package.json`, and the `com.unity.microsoft.gdk` packages in `Packages/manifest.json` |
| `titles` | The `TitleId` and `Identity` of `Assets/GameConfig/MicrosoftGameConfig.mgc`, and the PlayFab title ID in `PlayFabAdapterSettings.asset` |

After you change one of these files, run the script, and commit `versions.json`:

```powershell
pwsh tools/update-versions.ps1
```

With `-Check`, the script changes nothing. It fails when:

- `versions.json` is not the file that the script would write;
- the versions do not match the schema, for example when the GDK floor is below edition 260400, the lowest edition that the schema allows;
- `README.md` does not name the Unity version of `ProjectVersion.txt`.

## Tool pages

Each tool that the build checks use has its own page:

- [unity-build](unity-build/README.md): the Editorless build, which compiles the project's script assemblies without the Unity Editor.
- [package](package/README.md): PC packages and the separate Series X|S release packaging tool.
- [console overlay](console-overlay/README.md): local console dependencies for developers with approved access.
- [release-check](release-check/README.md): checks the package files and the release rules of the code.
- [alloc-gate](alloc-gate/README.md): the allocation gate, which finds managed allocations in hot paths.
- [ilscan](ilscan/README.md): the IL scanning library that the allocation gate uses.
