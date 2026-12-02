# Platform defines

This page names the compile defines that the code uses. It also shows how the code finds out that it runs on a console.
The goal is code that reads the same on every platform, with few `#if` blocks.

## The defines that the code uses

| Define | What it means here |
|---|---|
| `MICROSOFT_GDK_SUPPORT` | The GDK APIs are available. It is the one define for "the code can call the Gaming Runtime". `ProjectSettings/ProjectSettings.asset` gives it to `Standalone`, `GameCoreScarlett` and `GameCoreXboxOne`. At each build, Unity's GDK tools add or remove it by the target's entry in the GDK settings. The GDK settings have no XBOX One entry. |
| `UNITY_STANDALONE_WIN` | A Windows player or the Windows Editor. The code uses it only for Windows APIs, such as the sleep notices of `Startup/WindowsSleepNotices.cs`. |
| `UNITY_EDITOR` | The Editor. Its usual Unity meaning. |
| `DEVELOPMENT_BUILD` | A development player. Its usual Unity meaning. The development tools of NetRumble compile only with it or in the Editor. |

No C# file names a console define, such as `UNITY_GAMECORE`. Only the assembly definitions of the console assemblies use them (see [Code that only a console can compile](#code-that-only-a-console-can-compile)).
[`tools/build.ps1`](../tools/build.ps1) enforces this rule. Its first check fails when a C# file in `Assets` names `UNITY_GAMECORE`.

## How the code finds a console

Code that works on the PC and on a console asks at run time:

```csharp
using NetRumble.Platform;

if (DevicePlatform.IsConsole)
{
    // A console: the system owns the window, and the game does not quit.
}
```

[`DevicePlatform.IsConsole`](../Assets/NetRumble/Platform/Device/DevicePlatform.cs) is true in a player for XBOX Series X|S or XBOX One.
It reads `Application.platform` once.
It lives in its own small assembly, `NetRumble.Platform.Device`, because `NetRumble.Platform` does not reference the engine.

These places use it:

- The failure notice offers **Back** instead of **Quit** on a console (`Screens/Dialogs/FailureNotice.cs`).
- The Options screen has no Graphics section on a console (`Screens/Options/OptionsRows.cs`).
- The settings apply no window mode on a console (`Startup/SettingsEffects.cs`).
- The game's configuration adds the console's places only on a console (`Adapters/Xbox/GameConfig.cs`).
- The bootstrap chooses the console's life cycle or the PC's life cycle (`Startup/GameBootstrap.cs`).

In the Editor, `IsConsole` is false, even when a console's build target is active.
So the Editor shows the PC's behavior: the Graphics section, the window mode and **Quit**.

## Code that only a console can compile

Some code calls types that exist only in Unity's console modules.
That code lives in assemblies that only a console build compiles, so the files need no `#if`.

| Assembly | Folder | When it compiles | What it holds |
|---|---|---|---|
| `NetRumble.Console` | [`Assets/NetRumble/Console`](../Assets/NetRumble/Console/) | Console players only (`includePlatforms`: `GameCoreScarlett`, `GameCoreXboxOne`) | `ConsoleLifecycle`: Unity's events of the XBOX game life cycle. It registers itself with `ConsoleLifecycles` in `NetRumble.Startup`. |
| `NetRumble.Editor.Console` | [`Assets/NetRumble/Editor/Console`](../Assets/NetRumble/Editor/Console/) | An Editor with the XBOX Series X\|S module and its build target active (`defineConstraints`: `UNITY_GAMECORE`, `!UNITY_GAMECORE_XBOXONE`) | `XboxSeriesModuleSettings`: the module's **Build Type** and **Deploy Method** for the build check. It registers itself with `ConsoleModule` in `NetRumble.Editor.Build`. |
| `NetRumble.Editor.Console.XboxOne` | [`Assets/NetRumble/Editor/Console.XboxOne`](../Assets/NetRumble/Editor/Console.XboxOne/) | An Editor with the XBOX One module and its build target active (`defineConstraints`: `UNITY_GAMECORE_XBOXONE`) | `XboxOneModuleSettings`: the same settings for XBOX One. It registers itself with `ConsoleModule`. |

The rest of the code reaches these assemblies through a small seam, not through a reference:

- At run time, `GameBootstrap` asks `ConsoleLifecycles.Create()` for an `IConsoleLifecycle`. When a console player has none, it logs an error and uses the PC's life cycle.
- In the Editor, the build check reads `ConsoleModule.Settings`, an `IConsoleModuleSettings`. When a console target is active and the settings are missing, the check refuses the build.

`tools/build.ps1` builds only the PC profiles, so it skips these assemblies.
Only a Unity Editor with a console module compiles them, for example in the [console compile check](console.md#check-that-the-console-code-compiles).
The XBOX One scripts compile, but an XBOX One player cannot build: the build check refuses it, because the GDK settings have no XBOX One entry.

## Add code for one platform

1. If the code runs on every platform and only behaves differently on a console, use `DevicePlatform.IsConsole`.
2. If the code calls a Windows API, use `#if UNITY_STANDALONE_WIN`.
3. If the code calls a type that only a console module has, put it in a console assembly from the table, and reach it through a seam.
4. Run `tools/build.ps1`. Then check that the project compiles in the Editor with no errors. If you changed console code, also run the [console compile check](console.md#check-that-the-console-code-compiles) for each console.
