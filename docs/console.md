# NetRumble on XBOX Series X|S

[Documentation index](README.md)

NetRumble supports XBOX Series X|S as well as XBOX on PC. Both use the same game rules, XBOX sign-in and saves, and PlayFab multiplayer. A PC player and a console player can play together with compatible builds, separate test accounts and access to the same titles and sandbox. The [feature matrix](../README.md#what-works-where) describes intended behavior, not a certification result.

## Who can build for console

The public Microsoft Game Development Kit (GDK) and Unity Registry packages are sufficient for the [Windows build](building.md). They do not include the software needed to build for console.

1. Join the [XBOX Developer Program](https://developer.microsoft.com/en-us/games/partner), for example through ID@XBOX, if your organization is not already enrolled.
2. [Request middleware access](https://developer.microsoft.com/games/support/request-gdkx-middleware) for Unity. Program membership alone does not grant access to the Unity console plug-ins or to the sample's test accounts.
3. Once approved, use the NDA console SDK (the Microsoft GDK with XBOX Extensions, or **GDKX**), a valid Unity license for console development, the matching Unity Editor console add-on and Unity console packages. Use an authorized XBOX Series X|S development kit to run and test the player.

[Getting started with Unity on Microsoft Learn](https://learn.microsoft.com/en-us/gaming/gdk/docs/gdk-dev/pc-dev/tutorials/get-started-with-unity-pc/gdk-unity-end-to-end-guide?view=gdk-2610) distinguishes the shared API and Tools packages from console-only packages such as **Microsoft GDK Tools for XBOX** and **GXDK Input System**. It also explains how the Editor add-ons relate to the Unity version. For installation, packaging and deployment procedures, follow the documentation supplied through your approved Microsoft and Unity channels. The restricted SDK and plug-ins are not distributed with this sample.

## The GDK edition

| Component | NetRumble configuration |
|---|---|
| Unity Editor | [6000.3.25f1](../ProjectSettings/ProjectVersion.txt) |
| Microsoft GDK | [Edition 260400](../Assets/Plugins/GDK/GdkEdition.json) (April 2026); console requires the XBOX extensions for that edition |
| Scripting backend | IL2CPP on console; Windows uses Mono by default and IL2CPP for a release player |

These are the sample's pins, not the minimum versions for all Unity games. A different installed edition, such as 260402, is not a validated substitute. If an installed GDK 2610 (edition 261000) is not detected, see the [GDK Discovery compatibility note](known-issues.md#gdk-discovery-fails-with-a-gdk-edition-that-has-no-grdk-key) before changing your project settings.

## Build a console player

The sample's [console overlay](../tools/console-overlay/README.md) keeps the authorized console dependencies separate from the public Windows setup. It does not download the SDK or grant access. Use your approved toolchain to build, package and run the Series X|S player on your development kit. `wdapp register` in [Build and run](building.md#register-the-pc-player) is a Windows step, not a console deployment step.

Use the [configuration guide](configuration.md) for your title and sandbox. Console tooling access and authorization to play against a particular title are separate requirements.

## The console's life cycle

Opening the Guide constrains the game: audio mutes, Practice pauses and an online match continues. Suspending the title ends either kind of match. On resume the game reloads the user's saves before returning to the menu. On Windows, Sleep ends online play but pauses Practice instead. See [Platform services](platform-services.md#constrain-suspend-resume-and-connectivity) and the [console test cases](manual-test-plan.md#tier-4-console).

## XBOX One

Unity's GDK integration also supports XBOX One, but the settings shipped in [this project](../Assets/GDKSettings.asset) configure Windows and XBOX Series X|S, not XBOX One. Do not treat XBOX One as a supported target of the unmodified sample.
