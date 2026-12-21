# XBOX Unity NetRumble: instructions for Copilot and contributors

This project builds NetRumble for Unity, a sample game with the must-have PlayFab features. Its PlayFab adapter, in `Assets/NetRumble/Adapters/PlayFab`, is the glue between the game and the PlayFab SDK. The adapter uses the PlayFab SDK for Unity through the SDK's public C# API, and its own code creates zero garbage on its hot paths.

The repository root is the Unity project of NetRumble for Unity ([README](../README.md)), with the public docs and the build tools beside it. [CONTRIBUTING](../CONTRIBUTING.md) says how to make a change and how to check it.

## Project rules

1. **Write all documentation in plain English.** Use short sentences, active voice, common words and one idea per sentence. Follow the [documentation conventions in CONTRIBUTING](../CONTRIBUTING.md#what-makes-a-good-change-here) for product names, external references and audience.
2. **Write code that other developers can read and copy.** This applies to NetRumble and its PlayFab adapter.
   Keep each line of C# in `Assets/NetRumble` to 120 characters or fewer. Split a large class into partial files by phase or concern.
3. **Put PlayFab glue in NetRumble's PlayFab adapter.** The adapter is in `Assets/NetRumble/Adapters/PlayFab`, with one folder for each feature.
   - The adapter uses the SDK's public C# API. It declares no native calls, uses no internal SDK members, and uses no reflection to reach them.
   - The adapter's own code makes no garbage on hot paths. Do not work around the SDK's garbage in the adapter. Report an SDK defect to [PlayFab/PlayFabSDK_Unity](https://github.com/PlayFab/PlayFabSDK_Unity), and add it to [Known issues](../docs/known-issues.md).
   - For Party, the adapter calls the SDK's public lower-level Party layer, `PartyCSharpSDK.SDK`, not the Party component `PlayFabMultiplayerManager`. It does the XBOX chat jobs itself, as Godot NetRumble and MonoGame NetRumble do: chat permissions from XBOX privacy through Unity's Microsoft Game Development Kit (GDK) package, voice devices with the player's XBOX user ID, and checked XBOX user ID claims.
4. **Keep the layers apart.**
   - The rest of NetRumble keeps only its own rules, network messages, screens and content.
   - NetRumble's game rules reach online services only through small interfaces in `Assets/NetRumble/Platform`, and the adapters behind them stay thin.
   - Development code goes in Development assemblies behind hooks. A game file names `DEVELOPMENT_BUILD` only when `tools/dev-code-allow-list.txt` lists it.
5. **Follow the engineering rules.**
   - NetRumble is the Unity project at the root.
   - Do not add automated allocation tests. Unit tests go only in the EditMode test assembly, `Assets/NetRumble/Tests/EditMode/`. The static allocation gate guards every build.
   - The UI is uGUI only. Use the TextMeshPro that is part of `com.unity.ugui` 2.0.
   - Use no hard-coded install paths.
   - The PlayFab SDK comes from the copy in `Packages/microsoft.playfab.sdk`, which `tools/release-dependencies.json` records by its Git tree ID. `Packages/manifest.json` does not name the SDK, and the checks refuse a Git URL for it.
   - The public repository must not depend on an unreleased package. [`tools/check-release-deps.ps1`](../tools/check-release-deps.ps1) checks it ([the release dependency check](../docs/sdk-maintenance.md#the-release-dependency-check)).
   - A PC player uses Mono by default. Windows release builds and XBOX Series X|S players use IL2CPP. Code must work under both; follow [Platform defines](../docs/platform-defines.md) when behavior differs.
6. **Keep this repository public.** This repository holds only the public game, its docs and the tools that build and check it.
   Keep plans, specs and records out of it. Link only to pages that a public reader can open.
   Each file describes only the current state: what the game does, how to build, run and use it, and the known limits with what to do.
   Leave out run history, test results, process text, internal names, and the detail of defects in other teams' products. For such a defect, give only the rule that a developer follows.

## Key documents

These documents and tools are in this repository:

| Document | What it holds |
|---|---|
| [`README.md`](../README.md) | What NetRumble holds, how to play Practice, and how to build it |
| [`CONTRIBUTING.md`](../CONTRIBUTING.md) | What makes a good change, and the checks before a pull request |
| [`docs/`](../docs/README.md) | Start at the index for architecture, PC builds, [Series X\|S support and access](../docs/console.md), configuration, PlayFab, troubleshooting and XBOX Requirements. Describe player-visible console behavior here; link to the authorized channels for NDA SDK and plug-in procedures. |
| [`tools/repository-checks.md`](../tools/repository-checks.md) | Documentation links, Unity `.meta` files and local build checks |
| [`tools/alloc-gate/`](../tools/alloc-gate/README.md) | The static allocation gate: it fails a build when a `[HotPath]` method can reach garbage that the allow list does not permit. It lists each hot-path call into the SDK's C# code as an SDK call, and it does not fail it. It also fetches Microsoft.Unity.Analyzers. |
| [`tools/ilscan/`](../tools/ilscan/README.md) | The IL scanner library of the gate |

## Tech Stack

`Packages/manifest.json` pins the package versions, and `ProjectSettings/ProjectVersion.txt` pins the Editor version.
This table names the parts only, so each version lives in one place.
`tools/update-versions.ps1` copies the versions into `tools/versions.json` for tools to read. Do not edit that file.

| Concern | What we use | Version pinned in |
|---|---|---|
| Language | C#, the version that the Unity Editor compiles | `ProjectSettings/ProjectVersion.txt` |
| Editor | Unity 6.3 LTS | `ProjectSettings/ProjectVersion.txt` |
| PlayFab | The PlayFab SDK for Unity (`microsoft.playfab.sdk`), as the project's own copy of the official release 4.0.0 of `PlayFab/PlayFabSDK_Unity`, byte for byte ([SDK maintenance](../docs/sdk-maintenance.md)). | `tools/release-dependencies.json` (the source commit and the Git tree ID of the copy) |
| XBOX features | `com.unity.microsoft.gdk` and `com.unity.microsoft.gdk.tools` | `Packages/manifest.json` |
| GDK | The Microsoft Game Development Kit (GDK) | `Assets/Plugins/GDK/GdkEdition.json` ([the GDK edition](../docs/building.md#the-gdk-edition)) |
| Netcode | `com.unity.netcode.gameobjects` | `Packages/manifest.json` |
| Input | `com.unity.inputsystem` | `Packages/manifest.json` |
| UI for NetRumble | `com.unity.ugui`, with the TextMeshPro inside it | `Packages/manifest.json` |
| Several players in one Editor | `com.unity.multiplayer.playmode` | `Packages/manifest.json` |
| Unity built-in modules | The `com.unity.modules.*` entries | `Packages/manifest.json` |
| Build | `tools/build.ps1` runs the local code checks, the Editorless build, the release and allocation checks, and the EditMode tests. [Repository checks](../tools/repository-checks.md#the-build-checks-buildps1) describes the checks and exceptions. | `tools/unity-build/profiles.json` (defines and engine assemblies) |
| Static analysis | `tools/alloc-gate` (the allocation gate) and Microsoft.Unity.Analyzers | `tools/alloc-gate/analyzers/Get-UnityAnalyzers.ps1` (the version and the SHA-256 of the analyzers) |

## Architecture

The repository root is the Unity project. Unity reads only `Assets`, `Packages` and `ProjectSettings`.

```text
XBOX-Unity-NetRumble/                   the repository root and the Unity project
  .github/copilot-instructions.md       this hub
  .github/workflows/ci.yml              the CI: the .meta files, the static build checks, the release dependencies and
                                        the versions file
  .github/ISSUE_TEMPLATE/               the bug report form and the contact links
  README.md                             what NetRumble holds, how to play Practice, and how to build it
  LICENSE, CODE_OF_CONDUCT.md           the MIT license and the Microsoft code of conduct
  CONTRIBUTING.md, SUPPORT.md           how to contribute to this repository, and how to get help
  SECURITY.md                           how to report a security issue
  THIRD-PARTY-NOTICES.md                the content from other projects, and its licenses
  global.json                           pins the .NET 8 SDK for every tool
  Assets/NetRumble/                     the game: Core, Platform, Game, Adapters, Development, Scenes and Tests
  Assets/NetRumble/Adapters/PlayFab/    the PlayFab adapter, one folder for each feature (NetRumble.Adapters.PlayFab)
  Assets/NetRumble/Tests/EditMode/      the unit tests (NetRumble.Tests.EditMode), run by tools/build.ps1
  Packages/
    manifest.json                       the package versions, for Unity and for the Editorless build
    microsoft.playfab.sdk/              the project's copy of the PlayFab SDK for Unity
  ProjectSettings/                      the Unity settings. ProjectVersion.txt pins the Editor version.
  docs/                                 the public docs: an index (docs/README.md), architecture, building, configuration,
                                        the PlayFab features, troubleshooting, known issues and the XBOX Requirements
  tools/
    build.ps1                           local code and build checks
    check-docs.ps1                      offline documentation link and navigation checks
    repository-checks.md                CI and local build checks
    unity-meta/                         the .meta tool
    unity-build/                        the Editorless build
    alloc-gate/                         the static allocation gate
    ilscan/                             the IL scanner library of the gate
    package/, release-check/            PC and Series X|S packaging and release checks
    console-overlay/                    local dependencies for authorized console developers
    gdk-setup/                          the check of the GDK edition and libraries of a PC (warnings only)
    check-release-deps.ps1              the check that the game depends only on released software
    update-versions.ps1                 writes versions.json from the files that hold each version, and checks it
    versions.json, versions.schema.json the versions that NetRumble builds with, and the form of that file
    shared/                             helpers that several tools share
```

## Add a feature

Follow [`CONTRIBUTING.md`](../CONTRIBUTING.md).
It says what makes a good change here, and which checks to run before you open a pull request.
