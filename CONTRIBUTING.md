# Contributing

Thank you for your interest in NetRumble for Unity.
This sample shows how a Unity game uses the Microsoft Game Development Kit (GDK) and PlayFab.
So the bar for a change is not only "does it work". It is also "does it still teach clearly".

## Contributor License Agreement

Most contributions require you to agree to a Contributor License Agreement (CLA) declaring that you
have the right to, and actually do, grant us the rights to use your contribution. For details, visit
[Microsoft's Contributor License Agreement](https://opensource.microsoft.com/cla/).

When you submit a pull request, a CLA bot will automatically determine whether you need to provide a
CLA and decorate the PR appropriately (e.g., status check, comment). Simply follow the instructions
provided by the bot. You will only need to do this once across all repositories using our CLA.

This project has adopted the [Microsoft Open Source Code of Conduct](CODE_OF_CONDUCT.md).

## What makes a good change here

This is a teaching sample, so clear code is a feature, and we review it as one.

- **Explain the platform, not the history.** A comment says what the GDK or PlayFab needs, and what breaks without it.
- **Keep the layers visible.** A reader should see at once whether a file is game rules, an interface, or an adapter.
- **Keep the PlayFab glue in the PlayFab adapter.** Code that calls the PlayFab SDK goes in [`Assets/NetRumble/Adapters/PlayFab`](Assets/NetRumble/Adapters/PlayFab). The game rules reach it only through the small interfaces in [`Assets/NetRumble/Platform`](Assets/NetRumble/Platform).
- **Use the PlayFab SDK's public C# API only.** Declare no native calls, use no internal SDK members, and use no reflection to reach them. When the SDK has a defect, report it to [PlayFab/PlayFabSDK_Unity](https://github.com/PlayFab/PlayFabSDK_Unity), and add it to [Known issues](docs/known-issues.md).
- **Make no garbage on hot paths** in the PlayFab adapter. Mark each hot-path method with `[HotPath]`. The allocation gate in [`tools/build.ps1`](tools/build.ps1) checks them.
- **Keep platform checks in the right layer.** [Platform defines](docs/platform-defines.md) describes the compile guards and runtime checks for PC and console. Keep platform-specific APIs out of shared game rules.
- **Keep development code in the development assemblies.** Game files reach it through small hooks, with no `DEVELOPMENT_BUILD` block ([Development code](docs/architecture.md#development-code)).
- **Build the UI with uGUI** and the TextMeshPro that is part of `com.unity.ugui`.
- **Use no hard-coded install paths.** The project must open from any clone folder, and with any Unity or GDK install folder.
- **Keep files and lines short.** Split a large class into partial files by phase or concern. Keep each line of C# in `Assets/NetRumble` to 120 characters or fewer. [`tools/build.ps1`](tools/build.ps1) checks the line length ([Repository checks](tools/repository-checks.md#the-build-checks-buildps1)).
- **Write the docs in plain English.** Use XBOX in prose; keep exact API names, paths, commands and diagnostic messages unchanged. Expand Microsoft Game Development Kit (GDK) where readers first encounter it. Link to official platform guidance instead of copying it.
- **Keep the reader's path short.** The [README](README.md) and the pages in [`docs/`](docs/README.md) are for readers of the sample. Keep plans, specs and records out of this repository.
- **AI coding agents** follow [`.github/copilot-instructions.md`](.github/copilot-instructions.md), which repeats these rules.

## Before you open a pull request

1. **Check that the project compiles.** Open the project in the Unity Editor ([Open the project](docs/building.md#open-the-project)).
   The Console must show no compile errors, and your change must add no warnings.

2. **Run the repository checks.** For documentation, run `pwsh -File tools\check-docs.ps1 -Base origin/main`. For code, run `tools\build.ps1`.
   CI runs the `.meta` check, `tools\build.ps1 -StaticOnly`, `tools\check-release-deps.ps1` and `tools\update-versions.ps1 -Check` on each pull request.
   [Repository checks](tools/repository-checks.md) and [the checks of each change](docs/building.md#check-each-change) say what each check does.

3. **Test your change by hand.** Play the affected path in the [Editor or PC player](docs/building.md). For console-specific changes, use the [authorized console test tier](docs/manual-test-plan.md#tier-4-console) if you have access.
   For a platform feature, [XBOX Requirements and where the code is](docs/xr-compliance.md) maps requirements to their implementations. The [manual test plan](docs/manual-test-plan.md) gives the steps to test them.
   A change to the network code needs two players on separate devices; a PC and a Series X|S development kit can play together.

4. **Say what you tested.** Name the paths you played and the platforms you used. If a console-specific change was not tested on a devkit, say so.

## Reporting bugs and requesting features

Please open an issue. [SUPPORT](SUPPORT.md) lists the details that help.
For security vulnerabilities, follow [SECURITY.md](SECURITY.md) instead. Do not open a public issue.

## Trademarks

This project may contain trademarks or logos for projects, products, or services. Authorized use of
Microsoft trademarks or logos is subject to and must follow
[Microsoft's Trademark & Brand Guidelines](https://www.microsoft.com/en-us/legal/intellectualproperty/trademarks/usage/general).
Use of Microsoft trademarks or logos in modified versions of this project must not cause confusion
or imply Microsoft sponsorship. Any use of third-party trademarks or logos is subject to those
third-party's policies.
