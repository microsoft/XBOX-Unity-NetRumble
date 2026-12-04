# Console overlay

The overlay adds the separately licensed Unity console dependencies to an authorized developer's local NetRumble checkout. The shared [Unity manifest](../../Packages/manifest.json) stays usable on PCs without console access. You do not need the overlay to open the project or build a Windows player.

**Before using it:** join the [XBOX Developer Program](https://developer.microsoft.com/en-us/games/partner) and [request Unity middleware access](https://developer.microsoft.com/games/support/request-gdkx-middleware). The overlay does not provide the NDA SDK, plug-ins, license or devkit. See [Console development](../../docs/console.md) for prerequisites and Microsoft's public Unity guide.

## Compatibility

The overlay definition identifies the project and Unity Editor version, the expected local packages and their integrity checks, the reference package lock, and the GDK edition used by the console tools. For this sample the Editor is **6000.3.25f1** and the GDK edition is **260400** (April 2026). See [The GDK edition](../../docs/console.md#the-gdk-edition) before using a different installation.

## What the tools do

| Tool | Purpose |
|---|---|
| `Enable-ConsoleOverlay.ps1` | Prepares this checkout using packages you already have permission to use. |
| `Disable-ConsoleOverlay.ps1` | Restores the shared project configuration after console work. |
| `Save-ConsoleOverlayLock.ps1` | Records the resolved dependencies for maintainers updating the console configuration. |

The release checks distinguish the expected local overlay changes from unrelated edits, so a console build can be traced to its source commit. Keep licensed package files out of commits. Use the instructions supplied with the authorized SDK and Unity plug-ins for package installation, devkit setup and deployment.
