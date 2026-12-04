# Platform defines

[Documentation index](README.md)

NetRumble shares its game rules between Windows and XBOX Series X|S. This page explains where to put platform-specific code when adapting the sample.

## The defines that the code uses

| Define | Use in NetRumble |
|---|---|
| `MICROSOFT_GDK_SUPPORT` | Compile code that calls the Microsoft Game Development Kit (GDK) when **Build for Microsoft GDK** is enabled for the target. It does not distinguish PC from console. |
| `UNITY_STANDALONE_WIN` | Guard Windows-specific code, such as the [Windows sleep notifications](../Assets/NetRumble/Startup/WindowsSleepNotices.cs). |
| `UNITY_EDITOR` | Include Editor-only behavior. |
| `DEVELOPMENT_BUILD` | Include development-player behavior. Release players must not depend on these features. |

## How the code finds a console

For a runtime difference, use [`DevicePlatform.IsConsole`](../Assets/NetRumble/Platform/Device/DevicePlatform.cs) rather than hard-coding a console target in shared game logic. For example, the desktop player exposes **Quit**; on console the player leaves through the system Guide.

## Code that only a console can compile

Keep calls that require a platform-specific Unity API in a target-specific assembly. The [console lifecycle adapter](../Assets/NetRumble/Console/ConsoleLifecycle.cs) delivers events to the shared [game lifecycle](../Assets/NetRumble/Startup/GameLifecycle.cs); the PC player receives focus and sleep events instead. Game rules need neither set of platform APIs. The [repository checks](../tools/repository-checks.md) reject C# files that use the console module's define directly.

See [Architecture](architecture.md#folders-and-assemblies) for the assembly boundaries and [Console development](console.md#who-can-build-for-console) for the SDK and Unity plug-ins needed to compile the console path.
