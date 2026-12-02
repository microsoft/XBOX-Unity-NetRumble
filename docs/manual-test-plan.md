# Manual test plan

This plan checks that NetRumble uses the Microsoft GDK and PlayFab correctly.
Run the parts that your change touches before you open a pull request.
Most cases test the platform services: sign-in, saves, achievements, presence, invitations, lobbies, matchmaking, chat and leaderboards.
The [secondary gameplay regression](#secondary-gameplay-regression) covers the game rules.
Run it too when you change the simulation, the tuning or the network messages.

The tables hold **expected outcomes, not recorded passes**.
Each run must [record its own results](#recording-a-run).
A static check, an icon on the screen or a file on the disk does not prove a live service, real audio or roaming.
For the source and the API of each flow, see [Walkthroughs](walkthroughs.md).
For the certification test cases behind these checks, see [XBOX Requirements](xr-compliance.md).

[Build and run](building.md) explains how to open, play and build the game.
[Troubleshooting](troubleshooting.md) explains the common failures.
Read [Known issues](known-issues.md) before you file a bug.
The [glossary](glossary.md) explains the XBOX, GDK and PlayFab terms.

## Prerequisites

| Tier | Needs |
|---|---|
| 1: Local | Windows 10 or 11, 64-bit. The Microsoft GDK, edition 260400. Unity 6000.3.25f1, the version in [`ProjectVersion.txt`](../ProjectSettings/ProjectVersion.txt), with Windows Build Support. Git, to clone the repository. Cases 1.1 to 1.3 need no account. From case 1.4, the PC needs the sandbox `XDKS.1` and a test account of that sandbox, signed in to the Xbox app, because every build signs in an XBOX user before any play. |
| 2: XBOX services | Tier 1, with its sandbox and its test account. Use Play mode in the Editor, or a PC player. A second test account for the account cases. |
| 3: Multiplayer | Two to four players on separate PCs or consoles, each with its own test account and ready saves. A microphone and speakers or a headset on at least two devices for voice. Two test accounts that are friends for the invitation and friend cases. |
| 4: Console | Tier 2, plus development consoles in Developer Mode, the console Editor with the XBOX console modules, the console packages, and test accounts signed in on each console. An XBOX Series X and an XBOX Series S development console for the generation cases. |

One PC is one XBOX player, because the game uses the simplified user model (`AdvancedUserModel` is `false` in [`MicrosoftGameConfig.mgc`](../Assets/GameConfig/MicrosoftGameConfig.mgc)).
So each online player needs a separate device.

`XblPCSandbox /set` changes the sandbox of the whole PC.
Do not change the identifiers in the game configuration or the PlayFab settings asset for a test run.
See [Configuration](configuration.md).

## Static checks

Run the static checks before any live tier.
They do not reach any service.

```powershell
.\tools\build.ps1
```

[`tools/build.ps1`](../tools/build.ps1) runs every static check of the repository.
It checks the platform defines, the development code, the line length, the PlayFab SDK pin and the release dependencies.
It builds the game without the Editor, with Microsoft.Unity.Analyzers, and it runs the allocation gate on the hot paths.
[Repository checks](../tools/repository-checks.md) explains each check, what it needs, and its output.

Then open the project in the Unity Editor.
The Console must show no compile error once the packages have loaded.

---

## Tier 1: Local setup and readiness failures

Run these cases in Play mode in the Editor.
Open [`Assets/NetRumble/Scenes/Start.unity`](../Assets/NetRumble/Scenes/Start.unity), make Windows the active build profile, and press **Play**.
Before case 1.4, do the steps of [Set up the PC for XBOX sign-in](building.md#set-up-the-pc-for-xbox-sign-in).
No build has an offline sign-in, so Practice needs the XBOX sign-in too.
Tier 2 checks each step of that sign-in.

| # | Check | Expected |
|---|---|---|
| 1.1 | Open the project for the first time | The packages load. The Console shows no compile error. A warning that the tracked GDK edition is newer than the recommended edition can show. It is expected. |
| 1.2 | Make another platform the active build target, press **Play**, and press any key | The sign-in fails. The Console says "Play Mode has no active game configuration." No play mode starts. |
| 1.3 | Stop Play mode, then press **Play** again at once | Play mode can wait. The Console says "Play Mode does not start yet, because the Xbox Gaming Runtime of the last session cannot stop yet". Play starts after the runtime has stopped. |
| 1.4 | Press **Play** | The sign-in screen says "Press any key or button to continue". It shows no other choice. |
| 1.5 | Press any key | The game signs in the user of the Xbox app and loads the XBOX saves. Then the main menu shows the gamertag. |
| 1.6 | Choose **Practice** | The lobby shows. You can pick a ship, its color and up to seven bots. **Space** or **X** gets you ready, and the match starts after a countdown. |
| 1.7 | Play the Practice match to its end | The first player with 5 points wins. With no winner, the best score after 10 minutes wins ([`TuningLibrary.cs`](../Assets/NetRumble/Core/Tuning/TuningLibrary.cs)). The results show "Match Complete", and the lobby comes back. |
| 1.8 | Open **Match History** and **Options** | Both open and work. |
| 1.9 | Use only the keyboard on every menu, then only a gamepad | The arrow keys, the left stick or the D-pad move the focus, and the focus stays visible. **Enter**, **Space** or **A** chooses. **Escape** or **B** goes back. The mouse works too. |

Unity can reload the scripts while a GDK call runs.
Then restart the Editor before you go on.

## Tier 2: Identity and single-player services

Set the PC to `XDKS.1` first.
Open an administrator Gaming Command Prompt, run `XblPCSandbox /set XDKS.1`, and check it with `XblPCSandbox /get`.
Then sign out of the Xbox app and sign in with a test account of that sandbox.

Run each case in Play mode in the Editor.
Repeat the cases about sign-in, focus, Sleep and Quit in a PC player.
To make a PC player, choose **File > Build Profiles > Windows > Build**.
To run it as a packaged game, register its folder with `wdapp register <folder>`, find it with `wdapp list`, and start it with `wdapp launch`.
NetRumble uses the package identity of Godot NetRumble (`41336MicrosoftATG.GodotNetRumble` in the `.mgc` file), so one registration replaces the other.
Allow private networks when Windows Firewall asks on the first run from a new folder.

| # | Check | Expected |
|---|---|---|
| 2.1 | Press **Play**, and press any key on the sign-in screen | The screen shows each stage: "Starting the Microsoft GDK", "Signing in to XBOX", "Signing in to PlayFab", "Publishing your gamertag to PlayFab" and "Syncing your saved data". It then says "Signed in as {player}", and the main menu shows the gamertag. No account picker shows. |
| 2.2 | Look at the main menu | It shows the gamertag and the line "build {build} · protocol {protocol}". |
| 2.3 | Start a release PC player | The screen says "Press any key or button to continue". A key signs in the user of the Xbox app. The screen shows no other way to sign in. |
| 2.4 | Set the PC to another sandbox, sign in to the Xbox app again, then sign in to the Editor or a development player | The game says "This device is not in the sandbox that NetRumble uses. Switch it to the XDKS.1 sandbox, then try again." Set the sandbox back to `XDKS.1` after this case. |
| 2.5 | Start the PC player outside its own folder, so it has no `MicrosoftGame.config` | The game says "NetRumble could not get the identity of its title, so it cannot sign you in." and does not sign in. |
| 2.6 | A sign-in stage fails | The screen shows "Profile not ready" and the reason. **Retry** shows when a retry can help. **Back** works. |
| 2.7 | Keep a stage waiting for more than 25 seconds, for example on a slow network | The screen says "{step} is taking longer than expected." and offers to keep waiting or go back. **Back** ends the attempt. |
| 2.8 | Pull the network cable or turn off the network, then start the sign-in | The sign-in still ends with the XBOX user and the saved data. The main menu says "No connection - online play unavailable". **Practice**, **Match History** and **Options** work. |
| 2.9 | Choose an online row while the device is offline | The game says "NetRumble cannot reach the network. Check your network connection, then try again." It does not wait. |
| 2.10 | Connect the network again, then choose **Host Match** | The main menu says "Connection restored". The online choice runs the PlayFab sign-in first, and then the lobby opens. |
| 2.11 | In a PC player, sign out of the Xbox app while the game runs | With the simplified user model, the game can close with no message of its own ([known issues](known-issues.md)). If the game still runs, the sign-in screen says "Your XBOX profile signed out. Sign in again to play." |
| 2.12 | Change the test account's gamertag while the game runs | The main menu shows the new gamertag. A lobby or a match that runs keeps the old name ([known issues](known-issues.md)). PlayFab gets the new gamertag at the next sign-in. |
| 2.13 | Sign in with an account that has no multiplayer privilege, for example no active XBOX subscription, and choose an online row | The system's window opens first when the system can fix it. Then the game shows the reason, such as "This profile needs an active XBOX subscription to play online." No lobby opens. |
| 2.14 | Sign in with a child account, or an account of unknown age group, that has no PlayFab account yet | Online play is unavailable. Practice still works. |
| 2.15 | Play Practice, and earn an achievement, such as **Shakedown Cruise** (finish a match) | The achievement unlocks for the signed-in player. |
| 2.16 | Check rich presence in the Xbox app of a friend or of another device | It shows "Browsing the menus" on the menus, "In a Lobby" in a lobby, and "Playing a Game" in Practice or a running match ([`XboxPresence.cs`](../Assets/NetRumble/Adapters/Xbox/XboxPresence.cs)). |
| 2.17 | Open **Leaderboards** | The screen shows "Loading…", then up to 10 rows with the rank, the player and the score. With no rows, it says "No leaderboard entries to display." |
| 2.18 | Choose **Refresh** on **Leaderboards** twice in a row | The board is read again at most once every 30 seconds. **Back** always works. |
| 2.19 | Choose a leaderboard row | **View Profile** shows only when PlayFab confirmed that the row's account owns its Xbox ID. It opens the system's profile card. Otherwise the game says "There is nothing to do for this player." |
| 2.20 | Finish a Practice match, then open **Leaderboards** | Practice never posts a score. "Last score submission:" does not change. |
| 2.21 | Click outside the game window during a Practice match | The sound mutes, and Practice pauses. It goes on when the window has the focus again. |
| 2.22 | Put the PC to Sleep during a Practice match, then wake it | Practice pauses and goes on after the wake. |
| 2.23 | Press **F9** in the Editor or a development player during a Practice match, then **F9** again | The first **F9** suspends the game as a console does, and the match ends ([`SuspendTestKey.cs`](../Assets/NetRumble/Development/Practice/SuspendTestKey.cs)). After the resume, the main menu shows "Match Ended". |
| 2.24 | Unplug the gamepad that the player uses | "Controller Disconnected" and "Please reconnect your controller to continue." show over every screen. Nothing pauses. The notice goes when you plug the gamepad back in. |
| 2.25 | Choose **Quit** in a PC player, then confirm "Exit NetRumble?" | The game commits the saves, finishes its work, then quits with exit code 0. |

If no achievement unlocks, check that the achievements are published to the sandbox. See [Troubleshooting](troubleshooting.md).

### Leaderboard post after an online match

These cases need one online match from [Tier 3](#tier-3-multiplayer).

| # | Check | Expected |
|---|---|---|
| 2.26 | Finish an online match with a score higher than your best | The device posts only its own player's score. **Leaderboards** says "Score {score} posted. Refresh in a moment to see it on the board." After a **Refresh**, the board shows the new score. |
| 2.27 | Finish an online match with a score that is not higher than your best | The game posts nothing. **Leaderboards** says "Score {score} is not higher than your best score, {best}, so it was not posted." |
| 2.28 | Open **Leaderboards** right after the results | "Last score submission:" can show "Score {score} pending: checking your best score, or posting." until the post ends. |
| 2.29 | A post fails, for example on a title that does not allow leaderboard writes from clients | The post fails with `0x89235472` ([`LeaderboardCalls.cs`](../Assets/NetRumble/Adapters/PlayFab/Leaderboards/LeaderboardCalls.cs)). **Leaderboards** says "Score {score} could not be posted." |

## Account-owned saves: PC and console

The game keeps its saves in the XBOX save folder of the signed-in user, in the subfolder `NetRumbleUnity` ([`XboxGameSaves.cs`](../Assets/NetRumble/Adapters/Xbox/XboxGameSaves.cs)).
Each save has a second slot, so a failed write keeps the last good save ([`SaveEnvelope.cs`](../Assets/NetRumble/Adapters/Xbox/SaveEnvelope.cs)).
Godot NetRumble uses another folder, so the two games do not share saves.

| Case | Expected |
|---|---|
| First sign-in of a new test account | The game starts with the default options. **Match History** says "No match history yet." |
| Change **Options**, leave **Options**, quit, and start the game again with the same account | The options come back. This includes the control bindings of **Options > Controls** and **Voice Chat Transcription**. |
| Finish matches, then open **Match History** | Each finished match shows. |
| Earn progress toward a counting achievement, such as **Rock Breaker**, then start the game again | The progress stays. It belongs to this account. |
| Sign in with a second test account on the same PC | The second account sees its own options, history and progress, not those of the first account. |
| A save write fails | The dialog "Could Not Save" says "Your changes have not been saved. Try saving again before leaving this profile." The last good save stays. |
| Sign in with the same account on a second PC or a console, after the first device has synced | The second device shows the options, the match history and the achievement progress of the first device. Check them on the screen of the second device, not in a local file. |
| Suspend on a console, then resume | The saves load again before the main menu shows. |

## Tier 3: Multiplayer

Use two to four devices, each with its own test account in `XDKS.1`.

### Host Match and Join Match

| # | Check | Expected |
|---|---|---|
| 3.1 | Player A chooses **Host Match** | The lobby opens within 45 seconds. It shows a join code of 5 characters with no I, O, 0 or 1 ([`JoinCode.cs`](../Assets/NetRumble/Core/Online/JoinCode.cs)). The status says "Waiting for players…". |
| 3.2 | Player B chooses **Join Match > Lobby Code** and types the code | "Enter Join Code" takes the code. Player B joins the lobby. Both rosters show both players by gamertag. |
| 3.3 | Type a code of the wrong length | The game says "Join codes are 5 characters long." |
| 3.4 | Type a code that no lobby has | The game says "No match found for code {code}." |
| 3.5 | Both players press **Space** or **X** to get ready | With 2 to 4 players, all ready, the status shows "Closing the match to new players…", then "Match starting in {seconds}…". The match starts with no Start button. |
| 3.6 | Only one of two players gets ready | The status says "Waiting for all players to ready up…". The match does not start. |
| 3.7 | Play the match to its end | Both devices show the same scores and the same results, and both go back to the lobby. The status says "Reopening the match to new players…". |
| 3.8 | Play a second match in the same lobby | The match starts and ends on both devices as before. |
| 3.9 | A fifth player types the code of a full lobby | The game says "That match is full." |
| 3.10 | A player types the code of a lobby whose match has started | The game says "That match has already started. Ask the host for the code again once it ends." |
| 3.11 | A device with another build version joins | A dialog explains the version mismatch. The network never connects. |
| 3.12 | A client leaves the lobby | The client goes back to the main menu. The host's roster drops that player. |
| 3.13 | The host quits the game during a match | The other players see "The match host left or is no longer available, so the match was closed." The game does not move the host. |
| 3.14 | Pull the network cable of a client during a match | After a few seconds offline, that device loses the session. |
| 3.15 | Connect the cable again, then choose **Host Match** | Online play works again with no restart of the game. |
| 3.16 | Click outside the game window during an online match | The sound mutes. The match goes on. |
| 3.17 | Put a PC to Sleep during an online match, then wake it | The match ends for that device. The main menu says "The match was left when the game was suspended." |

### Invitations, friends and player actions

| # | Check | Expected |
|---|---|---|
| 3.18 | In a hosted lobby, choose an empty slot that says "Invite To Game..." | The system's invitation window opens. |
| 3.19 | Player B accepts the invitation while on the main menu | Player B joins player A's lobby. |
| 3.20 | During a match, player B gets an invitation and does not accept it in the system's window | The game asks "Leave the current match and join your friend's match?". If player B agrees, the game leaves the match and joins. Otherwise player B stays. |
| 3.21 | Player B accepts the invitation while the game shows the start screen | The screen says "Press any key or button to sign in and join your friend's match". A key signs in and joins. **Back** declines. |
| 3.22 | Player B accepts an invitation after the lobby closed | The game says "That invitation expired. Ask your friend to invite you again." or "That match is no longer available to join." |
| 3.23 | Player B joins player A from the Xbox app or the system's friend list | Player B joins while the lobby takes players. A lobby whose match has started offers no join. |
| 3.24 | Player B chooses **Join Match > Join Friend** | "Looking for friends to join…" shows, then one row for each joinable friend. With no joinable friend, it says "None of your friends have a joinable match right now." **Refresh** reads again only after 30 seconds. |
| 3.25 | Open the actions of another player in the lobby, the results or the game menu | **View Profile** opens the system's profile card. **Mute Player** shows while the XBOX rules allow voice. **Report Player** asks for a reason, then says "Report sent. Thanks for helping keep XBOX safe." **View Profile** and **Report Player** show only for a player whose Xbox ID the services confirmed. |
| 3.26 | After a session, check the recent players in the Xbox app | Each other player of the session shows in the recent players. |

### Chat

| # | Check | Expected |
|---|---|---|
| 3.27 | Two players with microphones meet in a lobby | The microphone starts muted. **T** or **Y** turns it on ([`GameInputActions.cs`](../Assets/NetRumble/Game/Input/GameInputActions.cs)). The other player hears the voice, and a talk mark shows who speaks. |
| 3.28 | Talk during the match | Voice goes on in the match. |
| 3.29 | Press **T** or **Y** in a match, type a text, and send it | The other player sees the text. A text has 1 to 100 characters. An empty text says "Messages must contain between 1 and 100 characters." |
| 3.30 | Send a text that the XBOX text check refuses | The game says "That message can't be sent. Please rephrase it." Nobody sees the text. |
| 3.31 | Try to type a text in the lobby | Typed text works only in a match. The game says "Text chat is available only in an online match." |
| 3.32 | Mute player B with **Mute Player** | Player A no longer hears player B. |
| 3.33 | Player A blocks player B, or changes the XBOX privacy settings so that player B may not chat with player A | Player A neither hears nor reads player B. The game checks voice and text apart. |
| 3.34 | Sign in with an account that has no communications privilege, then join a match | The match starts, and chat is off in this session. |
| 3.35 | Keep **Voice Chat Transcription** at its default, then talk in a match | Captions show at most 6 rows, each for 6 seconds ([`CaptionLog.cs`](../Assets/NetRumble/Core/Online/CaptionLog.cs)). Captions never show in the lobby. When transcription is not available, the game says "Voice chat transcription is not available." |
| 3.36 | Start a new match | The text log of the last match is clear. |

### Matchmaking

The **Matchmaking** row of the main menu starts Quick Match.
The queue is `unitynr_q`, for 2 to 4 players ([`OnlinePlay.cs`](../Assets/NetRumble/Startup/OnlinePlay.cs)).
See [Matchmaking](matchmaking.md).

| # | Check | Expected |
|---|---|---|
| 3.37 | Choose **Matchmaking** | "Opening the group" shows. The group lobby opens within 45 seconds. It has no join code. Friends join it by invitation. |
| 3.38 | Press **Ready** in the group | "Searching for a match of 2 to 4 players…" shows. The search lasts up to 600 seconds. |
| 3.39 | Two devices search at the same time | Each shows "Match found. Joining…", then "Starting with {count} players". The match starts on both. |
| 3.40 | Choose **Cancel Search** and confirm "Stop searching for a match?" | "Still cancelling the search…" can show. Then the game says "The search was cancelled." The group stays. |
| 3.41 | Search alone until no match is found | The game says "No match was found. Press Ready to search again." |
| 3.42 | Invite 3 friends into the group, so it has 4 players | The game says "Your group is full. When everyone is ready, a private match starts without searching." When all are ready, it says "Starting a private match…". |
| 3.43 | After a match, the players go back to the group | Players wait with "Waiting for the host to return… You can leave at any time." When the host is back and all are ready, the next match starts in the same session, with no new search. |
| 3.44 | Choose **Leave Group** and confirm "Leave the matchmaking group?" | The player goes back to the main menu. |
| 3.45 | Choose **Host Match** while still in a group | The game says "Leave the matchmaking group before starting another match." |

### Tier 3 fast path

When time is short, run 3.1, 3.2, 3.5, 3.7, 3.13, 3.18, 3.19, 3.27, 3.29, 3.39 and 3.40.
Then run 2.26.
A fast path is not a full multiplayer pass.

## Tier 4: Console

Read [Console](console.md) first.
Add the console packages to your copy with [`Enable-ConsoleOverlay.ps1`](../tools/console-overlay/Enable-ConsoleOverlay.ps1) and its `-PackagesFolder` parameter.
Build from the console Editor with IL2CPP and the platform XBOX Series X|S.
Make a Development Player for these cases, and a Master Player for the release cases.
Sign a test account in on the development console first.
Deploy the build with `xbapp deploy`, start it with `xbapp launch`, and stop it with `xbapp terminate`.

| # | Check | Expected |
|---|---|---|
| 4.1 | Start the game on the development console | The user who started the game signs in with no account picker. The main menu shows the gamertag. |
| 4.2 | Look for a Quit row on the main menu | A console has no Quit. The platform owns leaving the game. |
| 4.3 | Press the XBOX button to open the Guide during Practice | The game is constrained. The sound mutes, and Practice freezes. Both come back when the Guide closes. |
| 4.4 | Open the Guide during an online match | The sound mutes. The match goes on. |
| 4.5 | Suspend the game during a match, then resume it | The suspend ends the match, online or Practice. After the resume, the saves load again, and the main menu shows "Match Ended". |
| 4.6 | Change **Options**, leave **Options**, then quit the game from the Guide | The game closes with no hang. On the next start, the options come back. |
| 4.7 | Turn off the controller during a match | "Controller Disconnected" shows over the screen. Nothing pauses. The notice goes when the controller is back. |
| 4.8 | Sign the user out from the Guide while the game runs | The game saves, ends play and goes back to sign-in. |
| 4.9 | Host a match on a console, and join it from a PC with the code | The match runs on both. Chat follows XBOX privacy on both. |
| 4.10 | Run the same build on an XBOX Series X and an XBOX Series S development console | Both have the same modes. The saves load on both. Players of both consoles meet in one match. |
| 4.11 | Accept an invitation on the console | The game routes it into the join flow, as in 3.19 to 3.22. |
| 4.12 | Start a Master Player | There is no development key, such as **F9**. |

## Secondary gameplay regression

Run these checks when you change the simulation, the tuning, the network messages or the screens.
Use Practice for the single-player rows, and two devices for the online rows.
Record the network conditions. The game makes no promise about a slow network.

| Check | Expected |
|---|---|
| Practice layout and movement | The ships and the asteroids spawn. **W**, **A**, **S** and **D** or the left stick fly the ship. |
| Aim and fire | The arrow keys or the right stick aim and fire. |
| Mines | A mine drops, and its explosion matches on every device. |
| Asteroids | Shots break asteroids on every device, also shots of a client. |
| Power-ups | A power-up changes the weapon or adds a buff. It goes away for every player, and only the player who took it gets it. |
| Death and respawn | A destroyed ship explodes and comes back. The host and the clients agree on the ship's state. |
| Bots | Bots fly and shoot. Practice with no bots up to seven bots stays playable. |
| Scoring | Every device shows the same scores. |
| Match end | A match ends at 5 points, or when the 10-minute clock runs out. Every device shows the results and goes back to the lobby. |
| Late join | A player cannot join a match that has started. |
| Load wait | When a player does not finish loading, the match ends with "Match Canceled" and "A player failed to finish loading." |
| Game menu | **Escape** or **Start** opens and closes the game menu in a match: **Resume**, **Controls**, **Options** and **Leave Match**. |
| Options and controls | Each option, and each binding of **Options > Controls**, stays after you leave **Options** and start again. **Reset Controls to Defaults** puts the bindings back. |
| Repeated matches | Many matches in a row leave no old ships, no double sounds and no screen of an earlier match. |

---

## Recording a run

Write down these facts for each run:

- The commit and any local change. A build writes them in its build record, `netrumble-build.json`: the commit, whether the tree was clean, and the source and commit of the PlayFab SDK ([`BuildRecord.cs`](../Assets/NetRumble/Editor/Build/BuildRecord.cs)). The main menu shows "build {build} · protocol {protocol}".
- The Unity version and the GDK edition.
- The platform: Editor Play mode, PC player (registered or not), or console (Development or Master, Series X or Series S).
- The sandbox, from `XblPCSandbox /get` on a PC.
- The accounts, by role only, such as "account A" and "account B". Do not write real gamertags in a public record.
- The devices, the audio devices and the network setup.
- The cases that you ran, what you did, and what you saw.

Keep the logs of each failed case:

| Log | Where |
|---|---|
| Editor log | The **Console** window, or `%LOCALAPPDATA%\Unity\Editor\Editor.log` |
| PC player log | `%USERPROFILE%\AppData\LocalLow\DefaultCompany\XBOX-Unity-NetRumble\Player.log`. The run before is in `Player-prev.log`. |

Remove chat texts, tokens and account IDs from any log that you share.

Mark each case **passed**, **failed**, **blocked** or **not exercised**, with the evidence or the reason.
Put the record in your pull request.
Keep apart what you saw on the device and what a file shows.
A local save file does not prove roaming.
A sent text does not prove that the other player saw it.
A talk mark does not prove that the other player heard the voice.
A constrain is not a suspend.
A change that passes only the static checks and Tier 1 has not passed the multiplayer tier.
