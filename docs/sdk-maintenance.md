# PlayFab SDK maintenance

> **You do not need this page to run or learn from the sample.**
> It is for the people who keep the copy of the SDK up to date, and for developers who want the lessons behind the PlayFab adapter.

---

## Where the SDK comes from

NetRumble has its own copy of the PlayFab SDK for Unity, `microsoft.playfab.sdk`, in [`Packages/microsoft.playfab.sdk`](../Packages/microsoft.playfab.sdk).
Unity takes a package in `Packages/` as an embedded package, so each clone has the SDK, and the Package Manager downloads nothing for it.
The copy is a commit of [`PlayFab/PlayFabSDK_Unity`](https://github.com/PlayFab/PlayFabSDK_Unity), byte for byte, with no change of its own.
That commit is the official PlayFab release 4.0.0, the tag [`v4.0.0`](https://github.com/PlayFab/PlayFabSDK_Unity/releases/tag/v4.0.0).
Its license is in [`LICENSE.txt`](../Packages/microsoft.playfab.sdk/LICENSE.txt), and [`THIRD-PARTY-NOTICES.md`](../THIRD-PARTY-NOTICES.md) names it.

| Path | What it is |
|---|---|
| [`Packages/microsoft.playfab.sdk`](../Packages/microsoft.playfab.sdk) | The copy of the SDK. |
| [`tools/release-dependencies.json`](../tools/release-dependencies.json) | The record of the copy: `hash` is the Git tree ID of the folder, and `sourceRepository` and `sourceCommit` name the commit that the copy comes from. |
| [`Packages/packages-lock.json`](../Packages/packages-lock.json) | Names the SDK as an embedded package. Unity writes this file. |
| [`tools/console-overlay/netrumble-packages-lock.json`](../tools/console-overlay/netrumble-packages-lock.json) | The package lock of a console build, with the same embedded SDK. |

[`Packages/manifest.json`](../Packages/manifest.json) does not name the SDK.
[`.gitattributes`](../.gitattributes) stores the files of the copy with no line-ending change, so line endings cannot change the tree ID.
Step 4 of [`tools/build.ps1`](../tools/build.ps1) fails when the tree ID of the copy at `HEAD` is not the recorded one, when the folder has a change that no commit has, or when the manifest names the SDK ([Repository checks](../tools/repository-checks.md)).
The console overlay compares the build record with the copy that the build commit records.
`tools/shared/SdkPin.ps1` holds this rule for `tools/build.ps1`, the release dependency check and the console overlay.

The batch build methods write `netrumble-build.json` with each player ([`BuildRecord.cs`](../Assets/NetRumble/Editor/Build/BuildRecord.cs)): next to the `.exe` of a PC player, and in the output folder of a console player. A build from the **Build** button writes no record.
Its `playFabSdk` field names the SDK's source as Unity resolved it.
For the copy in `Packages/microsoft.playfab.sdk`, the source is `Embedded`, and `hash` is the Git tree ID of the folder at the build commit.
The hash is empty when the folder has a change that no commit has.
Use the field to see which SDK a player holds.

---

## How to update the copy

The copy holds a commit of `PlayFab/PlayFabSDK_Unity` with no change of its own.
A change to the SDK goes to `PlayFab/PlayFabSDK_Unity` first. Then the copy takes a commit that has the change.
Use these steps when you take a new commit of `PlayFab/PlayFabSDK_Unity`.

1. Close the Unity Editor.
2. Put the new commit in `Packages/microsoft.playfab.sdk`: do the steps of [Take a new commit of the SDK](#take-a-new-commit-of-the-sdk).
3. Run `git rev-parse HEAD:Packages/microsoft.playfab.sdk`. Write the tree ID that it prints as `hash` in [`tools/release-dependencies.json`](../tools/release-dependencies.json), and commit the file.
   It is the same tree ID that `git rev-parse "<commit>^{tree}"` prints for the new commit.
4. When the `dependencies` of the copy's `package.json` change, open the project in the Editor, and let Unity update [`Packages/packages-lock.json`](../Packages/packages-lock.json).
5. Run [`tools/build.ps1`](../tools/build.ps1).
6. Build an IL2CPP PC player and the default Mono player. Test each one with the [manual test plan](manual-test-plan.md).
   The console players use IL2CPP, and some faults of the SDK show only in an IL2CPP player.
7. After a console build with the new SDK, run [`Save-ConsoleOverlayLock.ps1`](../tools/console-overlay/Save-ConsoleOverlayLock.ps1), and commit the new lock record [`netrumble-packages-lock.json`](../tools/console-overlay/netrumble-packages-lock.json).
8. Run [`tools/check-release-deps.ps1`](../tools/check-release-deps.ps1) ([The release dependency check](#the-release-dependency-check)).
9. Update this page, [`THIRD-PARTY-NOTICES.md`](../THIRD-PARTY-NOTICES.md) and the [known issues](known-issues.md).

### Take a new commit of the SDK

`<commit>` is the new commit of `PlayFab/PlayFabSDK_Unity`.

1. Put the files of the new commit in the folder with their bytes unchanged:

   ```powershell
   git fetch https://github.com/PlayFab/PlayFabSDK_Unity.git <commit>
   git rm -r -q Packages/microsoft.playfab.sdk
   git read-tree --prefix=Packages/microsoft.playfab.sdk/ -u "<commit>^{tree}"
   ```

2. Set `sourceCommit` in `tools/release-dependencies.json` to the new commit.
3. Commit the folder and the file.
4. Do the steps of [How to update the copy](#how-to-update-the-copy) from step 3.

---

## How to test a change to the SDK

To test a change to the SDK, change the files in `Packages/microsoft.playfab.sdk`.
The Editor and every player that it builds use the changed files.

While the change has no commit:

- The build record of each player has an empty `hash` in its `playFabSdk` field ([`BuildRecord.cs`](../Assets/NetRumble/Editor/Build/BuildRecord.cs)).
- [`tools/build.ps1`](../tools/build.ps1) refuses to run its later steps.
  Its PlayFab SDK pin step fails, and says that the folder has a change that no commit has.

When the change works, send it to `PlayFab/PlayFabSDK_Unity`, and remove it from the copy.
When a commit of `PlayFab/PlayFabSDK_Unity` has the change, [update the copy](#how-to-update-the-copy) to that commit.
To remove the change, run `git restore --staged --worktree -- Packages/microsoft.playfab.sdk`, then `git clean -fdx -- Packages/microsoft.playfab.sdk`.

---

## The release dependency check

[`tools/check-release-deps.ps1`](../tools/check-release-deps.ps1) checks that a commit depends only on released software, or on software in the repository.

```powershell
pwsh .\tools\check-release-deps.ps1                       # checks HEAD
pwsh .\tools\check-release-deps.ps1 -SourceCommit <commit>
```

It needs PowerShell 7 and Git.
It reads the files as they are at the commit, not the files in your working tree.
It fails when any of these is true:

- The commit has no copy of the SDK in `Packages/microsoft.playfab.sdk`, or the Git tree ID of the copy is not the one that [`tools/release-dependencies.json`](../tools/release-dependencies.json) records.
- The manifest names `microsoft.playfab.sdk`.
- `tools/release-dependencies.json` has no `playFabSdk` object with a `hash`, a `sourceRepository` and a `sourceCommit`.
- Another package comes from a local `file:` path or from a Git or web URL, instead of a registry version.
- The manifest names a scoped registry.
- `tools/release-dependencies.json` does not give the minimum GDK edition as six digits.
  It is `260400`.
- [`Assets/Plugins/GDK/GdkEdition.json`](../Assets/Plugins/GDK/GdkEdition.json) does not name that minimum edition.
- The [README](../README.md) or [Build and run](building.md) does not name the minimum GDK edition as "edition 260400".

It prints PASS or FAIL with each problem, and it exits with code 1 on a failure.

---

## The allocation gate

The PlayFab adapter makes no managed garbage of its own on its hot paths.
The static allocation gate checks this rule on every run of [`tools/build.ps1`](../tools/build.ps1).
It is static: it runs no Unity Editor, no player and no game.

| Path | What it is |
|---|---|
| [`HotPathAttribute.cs`](../Assets/NetRumble/Adapters/PlayFab/Runtime/HotPathAttribute.cs) | The `[HotPath]` attribute. Each method that carries it is an entry point of the gate. |
| [`run-gate.ps1`](../tools/alloc-gate/run-gate.ps1) | Builds the gate and runs it. `build.ps1` runs it once for each player profile. |
| [`playfab-adapter.gate.json`](../tools/alloc-gate/playfab-adapter.gate.json) | The configuration. `sdkAssemblies` names the SDK's assembly, `PlayFabAssembly`. |
| [`playfab-adapter.allow.json`](../tools/alloc-gate/playfab-adapter.allow.json) | The allow list: each allocation that a hot path may make, with its reason. |

The gate does this:

1. It finds each method marked `[HotPath]`.
2. It follows the calls from those methods through the compiled PlayFab adapter, and a bounded way into the class library that IL2CPP compiles.
3. It lists each allocation that those calls can reach, with one shortest call chain and the source line.
4. It checks each native call that a hot path reaches, and fails one that needs marshaling.
5. It judges each finding against the allow list.
   A finding that no rule allows fails the gate.
   A rule that allows nothing is stale, and it fails the gate too.

An allow-list rule matches a finding by its method, category, operand, file, line or the method that every chain passes through.
Each rule also names its case and gives a reason.
The cases are: warm-up code, the growth of a pool, an API whose name says that it creates an object, and a GC handle that pins an object.

### SDK calls

The PlayFab adapter calls the SDK's public C# API, and that code can make garbage of its own.
The gate does not scan the SDK.
It lists each hot-path call into the SDK's C# code as an **SDK call**, and it never fails one.
No allow-list rule names an SDK call.
The report gives each SDK call with its caller, its source line, the SDK method and one chain from an entry point.
The adapter does not work around the SDK's garbage.

The SDK also calls the adapter back, for example through the events of its lobby and matchmaking API.
The gate scans such a handler only when it carries `[HotPath]`, so mark each SDK event handler on a hot path.

The gate writes its reports to `tools/alloc-gate/out/report/<profile>/`: `alloc-gate-report.md` for people, and `alloc-gate-report.json` for tools.

The gate does not prove run-time behavior.
A pass says that the compiled code has no unallowed allocation on a path that the gate can see.

---

## Lessons for your own game

These rules come from building NetRumble on the PlayFab SDK and Unity's GDK package.
Each one links the code that follows it.

### Project setup

- Add `com.unity.microsoft.gdk` and `com.unity.microsoft.gdk.tools` to the manifest yourself ([`manifest.json`](../Packages/manifest.json)). The PlayFab SDK does not declare them: its only dependency is GDK Discovery ([`packages-lock.json`](../Packages/packages-lock.json)).
- Guard each call of the SDK's Xbox sign-in with `#if MICROSOFT_GDK_SUPPORT` ([`SignInCalls.cs`](../Assets/NetRumble/Adapters/PlayFab/SignIn/SignInCalls.cs)). The SDK has its Xbox sign-in only when "Build for Microsoft GDK" is on.
- Edit a game configuration only in the Inspector of its `.mgc` asset. The importer keeps a copy of its values in the `.meta` file, and a scripted edit leaves that copy stale. NetRumble's build check reads both ([`ConfigurationBuildCheck.cs`](../Assets/NetRumble/Editor/Build/ConfigurationBuildCheck.cs)).

### Starting and stopping

- Keep one GDK completion dispatch path, and keep it running until every library that uses the default task queue has shut down ([`GdkQueueDispatcher.cs`](../Assets/NetRumble/Adapters/PlayFab/GdkQueueDispatcher.cs)).
- Before a script reload or a quit, wait until every SDK call that you started has ended. The SDK cannot cancel a call ([`PlayFabRuntimeHost.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabRuntimeHost.cs)).
- Clean up XBOX services with `XblCleanup` at the end, after the game's own calls ([`XboxServicesHost.cs`](../Assets/NetRumble/Adapters/Xbox/XboxServicesHost.cs)).
- In a PC player, a Gaming Runtime that stays open can stop the IL2CPP shutdown. When the runtime stays open, end the process at once after the game's own end ([`WindowsProcessEnd.cs`](../Assets/NetRumble/Adapters/Xbox/WindowsProcessEnd.cs)).

### PlayFab SDK calls

- Give each SDK call a deadline in your own code. NetRumble's online steps each have one.
- Read the result of an SDK call on the main thread, once a frame, after the GDK callbacks ([`OnlineAccount.cs`](../Assets/NetRumble/Adapters/PlayFab/OnlineAccount.cs)).

### Lobbies and matchmaking

- Use automatic owner migration for every lobby ([`PlayFabLobbies.Opening.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabLobbies.Opening.cs)).
- Read a matchmaking ticket's status and match inside its completion event. The SDK destroys the native ticket right after the event ([`MatchTicket.cs`](../Assets/NetRumble/Adapters/PlayFab/Matchmaking/MatchTicket.cs)).
- Treat a match that completes after your cancel as a match that crossed the cancel, not as a match to join ([`MatchTicketState.cs`](../Assets/NetRumble/Adapters/PlayFab/Matchmaking/MatchTicketState.cs)).

### XBOX services

- For privacy checks, use `XblPrivacyBatchCheckPermissionAsync`, and check the HRESULT before you read a result ([`GdkXboxPrivacy.cs`](../Assets/NetRumble/Adapters/PlayFab/Privacy/GdkXboxPrivacy.cs)).
- Make the callback of an XBOX user change safe on any thread. Keep the change under a lock, and act on it on the main thread ([`XboxUsers.cs`](../Assets/NetRumble/Adapters/Xbox/XboxUsers.cs)).
- Read the connectivity hint at a low rate, never each frame. Unity's GDK package makes a new object for each read ([`PlayFabRuntimeHost.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabRuntimeHost.cs), [`ConnectivityGate.cs`](../Assets/NetRumble/Adapters/PlayFab/Runtime/ConnectivityGate.cs)).
- Before you report an achievement, read the Achievements Manager's synced cache. Skip the call when the cache already holds the achievement unlocked ([`AchievementReports.cs`](../Assets/NetRumble/Adapters/Xbox/AchievementReports.cs)).

### Console builds

- Give `MICROSOFT_GDK_SUPPORT` to each console platform in the scripting defines. NetRumble's console build checks it ([`GdkPlayerSettings.cs`](../Assets/NetRumble/Editor/Build/GdkPlayerSettings.cs), [`ConsolePlayerSettings.cs`](../Assets/NetRumble/Editor/Build/ConsolePlayerSettings.cs)).
- Check that the console player holds each native library that the SDK loads: `Party`, `PlayFabCore`, `PlayFabGameSave`, `PlayFabMultiplayer` and `PlayFabServices`.
- Do not call `Debugger.Break()` in code that an IL2CPP player can run, unless `Debugger.IsAttached` is true.
