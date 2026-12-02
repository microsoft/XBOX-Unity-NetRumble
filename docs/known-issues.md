# Known issues

This page lists the limits of NetRumble for Unity that you can see when you build or play it.
Some come from the sample's setup, some from the GDK or the PlayFab SDK, and some are choices of the sample.
Each entry says what you see, why, and what you can do.

For problems that have a fix, see [Troubleshooting](troubleshooting.md).
For the garbage that the PlayFab SDK makes on hot paths, see [PlayFab SDK maintenance](sdk-maintenance.md).

## What you are most likely to hit

| What you see | Why | What to do |
|---|---|---|
| The Editor logs a null reference in GDK Discovery, and "No GDK installations found on this machine". Or a console build says that the console edition is not installed when it is. | A GDK edition without a GRDK registry key is installed, such as GDK 2610 in its default layout. | [Install it with the legacy layout, or uninstall it](#gdk-discovery-fails-with-a-gdk-edition-that-has-no-grdk-key). |
| The game closes at once, with no message. | The simplified user model: the system ends the game when it has no usable Xbox app user. | [Set the sandbox and sign in again](troubleshooting.md#the-game-closes-right-after-sign-in-with-no-error). |
| The main menu says "XBOX features may be limited". Or an XBOX profile card or invite window says "Something went wrong when loading this section". | The PC copy is not registered. | [Register it](building.md#register-the-pc-player), then start it from the Start menu. |
| Windows Defender Firewall asks about the game. | Online play opens network ports. | Allow it on private networks. |
| The Godot sample's registration goes away. | Both samples use the same identity. | [Register one at a time](#the-sample-shares-its-identity-with-godot-netrumble). |
| The Xbox app shows Unity's default logos for the game. | The shell images are placeholders. | [Replace them](#the-shell-images-are-placeholders) for your own game. |

## Platform and SDK

### GDK Discovery fails with a GDK edition that has no GRDK key

**What you see.** When the Editor opens the project, the Console shows a `NullReferenceException` in `GdkRegistryData.GetGDKData`.
Then the PlayFab SDK's Editor tool logs "Error getting GDK path", "No GDK installations found on this machine" and "GDK path is null or empty".
A console build fails with "The required GDK for the platform extension Xbox Series X|S is not installed", even when that edition is installed.

**Why.** [`Packages/manifest.json`](../Packages/manifest.json) takes GDK Discovery 1.3.0 from the Unity registry, its newest version.
Discovery accepts an edition that has a `PCDev` or `XboxDev` key in the registry, and then reads its `GRDK` key with no check.
GDK 2610 in its default, simplified layout has no `GRDK` key, with or without the XBOX extensions, so Discovery throws.
Other installed editions do not help, and pinning the edition in `Assets/Plugins/GDK/GdkEdition.json` does not help.
Unity's console module has its own copy of Discovery with the same fault.

**What to do.** Opt into the legacy layout when installing GDK 2610. This adds the `GRDK` key.
Microsoft removes that option in April 2027.
Or do not install such an edition on a PC that builds the game. If it is installed, uninstall it.
A fixed Discovery package fixes the Editor and PC builds only.
Console builds also need a Unity version whose console module has the fix
([GDK editions without a GRDK registry key](building.md#gdk-editions-without-a-grdk-registry-key)).

### The PlayFab SDK is the sample's own copy

[`Packages/microsoft.playfab.sdk`](../Packages/microsoft.playfab.sdk) holds the sample's copy of the PlayFab SDK for Unity.
That copy is the official PlayFab release 4.0.0 of the SDK, byte for byte. The Package Manager does not download it.

What this means for you:

- Keep the copy as it is. The repository checks refuse a change in it that no commit has.
- To change the SDK, see [PlayFab SDK maintenance](sdk-maintenance.md#how-to-update-the-copy).

### A player can crash in an online match with captions

**What you see.** A player can crash during an online match with voice chat, when captions are on.

**What to do.** If the game closes in an online match, keep captions off:

- **For one player:** set **Options > Accessibility > Voice Chat Transcription** to **Off** ([`OptionsRows.cs`](../Assets/NetRumble/Screens/Options/OptionsRows.cs)). The setting is saved with the profile.
- **For every player of a build:** select [`PlayFabAdapterSettings.asset`](../Assets/NetRumble/Adapters/PlayFab/Resources/NetRumble/PlayFabAdapterSettings.asset), and remove **Party Accessibility** from its enabled features. Then build again. The game then says "Voice chat transcription is not available."

A new profile has **Platform Default** ([`ProfileDefaults.cs`](../Assets/NetRumble/Core/Types/ProfileDefaults.cs)).
The game cannot read the platform's speech-to-text setting, so **Platform Default** turns captions on, as **On** does.

### Party cannot remove a device or a user

The Party library has no call that removes another device or user from a network.
NetRumble does not need one: a device that cannot take a message leaves the network itself.
In your own game, plan the leave from the side of the player who leaves.

### The first native load can freeze a frame

On a PC, the first load of a native library, or the first start of a thread, in a launch can wait about 3 seconds.
On the main thread, that freezes a frame.
The PlayFab adapter loads the multiplayer library on a thread that starts at start-up, to keep this wait off the main thread.

### The XBOX One console has no settings

The project has GDK settings for Windows and XBOX Series X|S only.
An XBOX One player build needs its own GDK settings entry. See [XBOX One](console.md#xbox-one).

## Start and sign-in

### The game closes when the Xbox app has no usable user

NetRumble uses the GDK's simplified user model (`AdvancedUserModel` is `false` in the game configuration).
The game signs in the user of the Xbox app, with no account picker.
So the system, not the game, handles a missing user:

- With no user in the Xbox app, an account that needs attention, or the wrong sandbox, the system can close the game when the sign-in starts.
- When the player signs out of the Xbox app while the game runs, the game shows "Your XBOX profile signed out. Sign in again to play.", or the system closes the game.

The game cannot show a message when the system closes it.
[Troubleshooting](troubleshooting.md#the-game-closes-right-after-sign-in-with-no-error) gives the fix.

### The sign-in goes on without PlayFab when the network is down

When the device is offline, or the PlayFab sign-in fails, the sign-in still ends with the XBOX user and the saved data ([`OnlineAccount.cs`](../Assets/NetRumble/Adapters/PlayFab/OnlineAccount.cs)).
Practice, the match history and the options work. The online choices stay unavailable.

A child, or a user whose age group is unknown, may not get a new PlayFab account.
If that user has no PlayFab account yet, online play stays unavailable.

### Windows Defender Firewall asks about the game

At the first start from a new folder, Windows Defender Firewall can ask once or twice whether the game may use the network.
Online play opens network ports for the match, so Windows asks.
Allow the game on private networks. Each new build folder can ask again.

## Online play

### The host can lose an online game

Rarely, an online game ends for every player.
The host loses its lobby and its Party connection at the same time, after about 6 seconds with no traffic in either direction.
The host sees "The match connection was lost." The other players see "The host left the match."
The cause is not known.
Start or join a new game.

### A console can stop getting lobby updates

**What you see.** On a console, an online game can end early with a message such as "The host changed, so you left the match." or "The match host changed before the match began."
Or the host waits, and then says "The other players did not arrive in time."

**Why.** A console can stop getting the updates of a lobby, with no error.
The lobby service then reads that player as gone.
When that player owns the lobby, automatic owner migration makes another player the owner, and the game ends for the players who see the change.

**What to do.** Start or join a new game.

### The lobby roster can miss a voice icon

In a lobby of three or more players, the roster can show no microphone or mute icon for a player whose microphone is muted.
The cause is not known.

### A client can lose the scoreboard in a second match

After a match, when the same players start another match from the same lobby, one client can lose the player scoreboard in the top-left corner.
The other players still see it. The cause is not known.

### An accepted invitation leaves the current match

When the player accepts an invitation, the game leaves the current lobby or match at once, with no question, and joins the new one.

### Report Player and View Profile do not show for every player

The menu of another player shows **Report Player** and **View Profile** only when XBOX services confirmed that player's XBOX user ID ([`PlayerActionsScreen.cs`](../Assets/NetRumble/Screens/Online/PlayerActionsScreen.cs)).
A leaderboard row shows **View Profile** only when PlayFab confirmed that the row's account owns its XBOX user ID ([`LeaderboardProfiles.cs`](../Assets/NetRumble/Screens/Records/LeaderboardProfiles.cs)).
The game never reports or shows a profile for an ID that a remote player only claims.

### A new gamertag does not reach a running match

When the gamertag changes while the game runs, the main menu shows the new name.
A lobby or a match that runs keeps the old name.

### Captions show only in a match

Captions of the other players' voices show only during a match ([`MatchChat.cs`](../Assets/NetRumble/Core/Online/MatchChat.cs)).
The lobby shows none.

### Refresh waits 30 seconds

The friend list and the leaderboard read again at most once in 30 seconds.
**Refresh** stays off until then.
XBOX services limit how often a game may call them, so the game spaces its reads ([`FriendJoins.cs`](../Assets/NetRumble/Core/Online/FriendJoins.cs), [`PlayFabLeaderboards.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabLeaderboards.cs)).

## The match and the menus

### Focus loss and Sleep pause the game

- When another window takes the focus, the sound mutes, and a Practice match pauses. An online match goes on.
- When the PC goes to Sleep or Hibernate, an online match ends, and a Practice match pauses. After the wake, the main menu says "The match was left when the game was suspended."

An online match cannot pause, because the other players go on.
The PC rules are in [`PcLifecycle.cs`](../Assets/NetRumble/Startup/PcLifecycle.cs), and the console rules are in [`ConsoleLifecycle.cs`](../Assets/NetRumble/Console/ConsoleLifecycle.cs).

### The screen flashes on a blast

The screen flashes when a ship or a rocket explodes. This is by design.

### The main menu shows a build line

The main menu shows "build", the build ID and the protocol version in every build, also in a release build ([`MainMenuScreen.cs`](../Assets/NetRumble/Screens/Menus/MainMenuScreen.cs)).
It helps you match a report to a build, and see why two builds cannot play together.

## The PC window

The window rules are in `WindowDisplay`, in [`SettingsEffects.cs`](../Assets/NetRumble/Startup/SettingsEffects.cs).

### The window can start smaller after a display change

When the display has no room for the chosen window size, the game fits the window to the display.
When the display has room again, the game returns to the chosen size.
But Unity saves the window size at quit. After a quit while the window was fitted, the next start uses that smaller size.
To get a size back, start the game once with `-screen-width 1280 -screen-height 720`, or another 16:9 size.

### The window moves after a drag to another monitor

When you drag the window to a monitor with another display scale, the game sets the window size again.
Unity then centres the window on that monitor, and the game does not move it back.
Drag it again to where you want it.

## Your own game

### The shell images are placeholders

The images in `Assets/GameConfig` (`StoreLogo.png`, `Square44x44Logo.png`, `Square150x150Logo.png`, `Square480x480Logo.png` and `SplashScreenImage.png`) are the default images of Unity's GDK tools.
The Xbox app and Windows show them for the game.
Replace them with your own art before you ship a game based on this sample.

### The sample shares its identity with Godot NetRumble

The game configuration uses the same title, the same identity name and the same sandbox as Godot NetRumble.
So both samples share the PlayFab title and the achievements. Each sample has its own queue, save folder and lobby game ID.
On one PC, Windows keeps one registration for each identity name.
When you register a loose build of one sample, it can replace the registration of the other.
Run `wdapp list /d /JSON` in a GDK command prompt to see what is registered.

For your own game, set your own identity, title ID and sandbox. See [Configuration](configuration.md#use-your-own-title).

### Achievements that are not published fail

When the title's achievements are not published to the sandbox, the player's achievement list is empty.
Then every report fails with `0x8000FFFF` or `0x8000000B`.
An update of an achievement that is already unlocked also fails with `E_UNEXPECTED` (`0x8000FFFF`).
These look like code errors, but they are not.

### PlayFab request text must be ASCII

Send only printable ASCII text in a request of the PlayFab Core, Services or Game Save calls.
So do not send a display name with an accent, or a gamertag in another script, as it is.

The PlayFab adapter accepts only ASCII characters in display names, leaderboard names, user data, lobby connection strings, matchmaking ticket IDs and Party invitation IDs.
It refuses other text before the call, with `KitErrorCode.InvalidText`.
The checks are in [`PlayerSignIn.Checks.cs`](../Assets/NetRumble/Adapters/PlayFab/SignIn/PlayerSignIn.Checks.cs), [`PlayerLeaderboards.cs`](../Assets/NetRumble/Adapters/PlayFab/Leaderboards/PlayerLeaderboards.cs) and [`PlayerUserData.cs`](../Assets/NetRumble/Adapters/PlayFab/CloudSaves/PlayerUserData.cs).
The sample does not test PlayFab calls with other text.

In your own game, check text from players before a PlayFab call, and send only printable ASCII.

### A PC package can include debug symbols

A PC player has `.pdb` files in its native plug-in folder, `XBOX-Unity-NetRumble_Data\Plugins\x86_64`.
A Mono player also has `.pdb` files in `XBOX-Unity-NetRumble_Data\Managed`.
The Submission Validator fails a package that includes them.
Keep only DLL files in these two folders when you make a package.

## What is not on this list

- Problems with a clear fix. See [Troubleshooting](troubleshooting.md).
- The garbage that the PlayFab SDK makes on hot paths. See [PlayFab SDK maintenance](sdk-maintenance.md).
- XBOX Requirements that the code addresses. See [XR compliance](xr-compliance.md).
- Behaviour of the GDK, the PlayFab SDK or Unity that the sample does not see.

## Found something that is not here?

Search the log for the warnings and errors around the problem ([Where to find the logs](troubleshooting.md#where-to-find-the-logs)).
Then open an issue with those lines and the steps to make it happen again.
