# XBOX Requirements and where the code is

[Documentation index](README.md)

NetRumble for Unity is a sample of integration with the Microsoft Game Development Kit (GDK) and PlayFab.
Much of that integration exists because of the XBOX Requirements (XRs).
The XRs are the certification rules that a game must meet to ship on XBOX.
This page maps selected XRs to NetRumble's code on Windows PC and XBOX Series X|S.
Use it to find the place in your own game where the same work belongs.

Each heading links to the requirement on Microsoft Learn.
The descriptions here are short summaries in plain words. The Learn page is the rule.
[Certification tested XBOX Requirements][xr-tests] gives the full text of each XR and says how certification tests it.

**This page is a map of the code, not a certification result.**
It says what the code does. It does not say that the game passes an XR.
Your own game needs its own tests and its own submission.
The [manual test plan](manual-test-plan.md) has the checks that a contributor can run.

The game code is in `Assets/NetRumble`. The PlayFab adapter, the game's code for PlayFab, is in `Assets/NetRumble/Adapters/PlayFab`. See [PlayFab](playfab.md).
New to a word on this page? See the [glossary](glossary.md).

[xr-tests]: https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests

## The tested XRs

This page follows the Learn page [Certification tested XBOX Requirements][xr-tests].
That page changes over time, so check it for the current list of XRs and test cases.
Each section names relevant case IDs, such as 001-01. Use Learn for the current case list and platform applicability; use the [console test tier](manual-test-plan.md#tier-4-console) for checks on authorized hardware.

## The user model decides which tests apply

The game configuration, [`MicrosoftGameConfig.mgc`](../Assets/GameConfig/MicrosoftGameConfig.mgc), sets `AdvancedUserModel` to `false`.
This is the **simplified user model**.
The platform gives the game one user: the user who started it.
The game adds that user with no account picker.

This choice makes several test cases of XR-052, XR-112 and XR-115 not apply.
Those test cases cover the account picker and a change of user, which only the advanced user model has.
Under the simplified model, the platform itself closes or suspends the game when its user goes.
Keep the simplified model unless your game needs several local users.

## Index

| XR | Requirement | Main code |
|---|---|---|
| [001](#xr-001-title-stability) | Title Stability | [`GameLifecycle.cs`](../Assets/NetRumble/Startup/GameLifecycle.cs) |
| [003](#xr-003-title-quality-for-submission) | Title Quality for Submission | [`ConfigurationBuildCheck.cs`](../Assets/NetRumble/Editor/Build/ConfigurationBuildCheck.cs) |
| [013](#xr-013-linking-microsoft-accounts-with-publisher-accounts) | Linking Microsoft Accounts with Publisher Accounts | [`OnlineAccount.cs`](../Assets/NetRumble/Adapters/PlayFab/OnlineAccount.cs) |
| [014](#xr-014-player-data-and-personal-information) | Player Data and Personal Information | [`SessionPlayerNames.cs`](../Assets/NetRumble/Screens/Online/SessionPlayerNames.cs) |
| [015](#xr-015-managing-player-communication) | Managing Player Communication | [`XboxChatPolicy.cs`](../Assets/NetRumble/Adapters/PlayFab/Privacy/XboxChatPolicy.cs) |
| [018](#xr-018-user-generated-content) | User-Generated Content | [`XboxChatTextCheck.cs`](../Assets/NetRumble/Adapters/PlayFab/XboxChatTextCheck.cs) |
| [022](#xr-022-official-naming-standards) | Official Naming Standards | [`EnglishText.cs`](../Assets/NetRumble/Text/EnglishText.cs) |
| [037](#xr-037-dependencies-on-content-packages) | Dependencies on Content Packages | Does not apply |
| [045](#xr-045-xbox-network-and-account-privileges) | XBOX Network and Account Privileges | [`XboxPrivileges.cs`](../Assets/NetRumble/Adapters/Xbox/XboxPrivileges.cs) |
| [046](#xr-046-display-name-and-gamerpic) | Display Name and Gamerpic | [`XboxProfiles.cs`](../Assets/NetRumble/Adapters/Xbox/XboxProfiles.cs) |
| [047](#xr-047-user-profile-access) | User-Profile Access | [`XboxProfileCards.cs`](../Assets/NetRumble/Adapters/Xbox/XboxProfileCards.cs) |
| [048](#xr-048-profile-settings-usage) | Profile Settings Usage | [`OnlineAccount.cs`](../Assets/NetRumble/Adapters/PlayFab/OnlineAccount.cs) |
| [052](#xr-052-user-state-and-title-save-location) | User State and Title-Save Location | [`XboxGameSaves.cs`](../Assets/NetRumble/Adapters/Xbox/XboxGameSaves.cs) |
| [055](#xr-055-achievements-and-gamerscore) | Achievements and Gamerscore | [`XboxAchievementReporter.cs`](../Assets/NetRumble/Adapters/Xbox/XboxAchievementReporter.cs) |
| [057](#xr-057-unlocking-achievements) | Unlocking Achievements | [`AchievementTracker.cs`](../Assets/NetRumble/Game/Profile/AchievementTracker.cs) |
| [064](#xr-064-joinable-game-sessions-and-online-play) | Joinable Game Sessions and Online Play | [`ActivityPublisher.cs`](../Assets/NetRumble/Core/Online/ActivityPublisher.cs) |
| [067](#xr-067-maintaining-recently-played-with-interactions) | Maintaining Recently Played With Interactions | [`RecentPlayers.cs`](../Assets/NetRumble/Core/Online/RecentPlayers.cs) |
| [070](#xr-070-friends-lists) | Friends Lists | [`FriendListScreen.cs`](../Assets/NetRumble/Screens/Online/FriendListScreen.cs) |
| [074](#xr-074-loss-of-connectivity-to-xbox-and-partner-services) | Loss of Connectivity to XBOX and Partner Services | [`KitConnectivity.cs`](../Assets/NetRumble/Adapters/PlayFab/KitConnectivity.cs) |
| [112](#xr-112-establishing-a-user-and-controller-during-initial-activation-and-resume) | Establishing a User and Controller | [`XboxUsers.cs`](../Assets/NetRumble/Adapters/Xbox/XboxUsers.cs) |
| [115](#xr-115-addition-and-removal-of-users-or-controllers-during-gameplay) | Addition and Removal of Users or Controllers | [`ControllerWatch.cs`](../Assets/NetRumble/Startup/ControllerWatch.cs) |
| [117](#xr-117-beta-and-game-preview) | Beta and Game Preview | Does not apply |
| [130](#xr-130-xbox-series-xs-generation) | XBOX Series X\|S Generation | [Console test plan](manual-test-plan.md#tier-4-console) |
| [132](#xr-132-service-access-limitations) | Service Access Limitations | [`FriendJoins.cs`](../Assets/NetRumble/Core/Online/FriendJoins.cs) |

---

## XR-001: Title Stability

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-001-title-stability>

**What it asks.** The game starts, runs and closes with no crash and no hang.
It also survives a suspend and a resume, and a lost network.

**What the code does.**
One class owns the game's process flow: [`GameLifecycle.cs`](../Assets/NetRumble/Startup/GameLifecycle.cs).
When the platform suspends the game, it runs the steps of the suspend at once, in a fixed order, and it starts no wait.
After the resume, it runs the steps of the resume in the next frame.
A step that throws an exception does not stop the next step.

The platform adapters feed the same lifecycle:

- [`PcLifecycle.cs`](../Assets/NetRumble/Startup/PcLifecycle.cs) turns Windows' Sleep and Hibernate notices into a suspend ([`WindowsSleepNotices.cs`](../Assets/NetRumble/Startup/WindowsSleepNotices.cs)).
- A window without focus constrains the game ([`FocusLifecycle.cs`](../Assets/NetRumble/Startup/FocusLifecycle.cs)).
- On Series X|S, [`ConsoleLifecycle.cs`](../Assets/NetRumble/Console/ConsoleLifecycle.cs) supplies the console events. Opening the Guide pauses Practice; a title suspend ends the match, including Practice.

When a PC sleeps, an online match ends, the play screens close over the main menu, and the menu says why. A Practice match only freezes, and it goes on after the wake ([`PlayFlowRunner.cs`](../Assets/NetRumble/Screens/Flow/PlayFlowRunner.cs)).
While the game is constrained, [`GameAudio.cs`](../Assets/NetRumble/Startup/GameAudio.cs) mutes the sound, and a Practice match freezes. An online match goes on.

At quit, [`XboxServicesHost.cs`](../Assets/NetRumble/Adapters/Xbox/XboxServicesHost.cs) cleans up the XBOX services library.
When the Gaming Runtime stays open at quit, [`WindowsProcessEnd.cs`](../Assets/NetRumble/Adapters/Xbox/WindowsProcessEnd.cs) ends the process, so the game does not hang.

**Test cases.** 001-01 and 001-02.

## XR-003: Title Quality for Submission

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-003-title-quality-for-submission>

**What it asks.** The game you submit is complete. It shows no debug or test features.

**What the code does.**
The development tools live in their own assemblies, in the `Practice` and `Startup` folders of `Assets/NetRumble/Development`.
They hold the Practice diagnostics, the options for development players and the development keys.
Each of these assemblies has the define constraint `UNITY_EDITOR || DEVELOPMENT_BUILD`.
So they compile only in the Editor and in development builds, and a release player cannot reach them.
No build has an offline sign-in: the sign-in screen offers only the XBOX sign-in ([`AcquireUserScreen.cs`](../Assets/NetRumble/Screens/Menus/AcquireUserScreen.cs)).
Before a GDK build, [`ConfigurationBuildCheck.cs`](../Assets/NetRumble/Editor/Build/ConfigurationBuildCheck.cs) checks the configuration.
For a release build, [`ReleaseSettings.cs`](../Assets/NetRumble/Editor/Build/ReleaseSettings.cs) refuses a project define that turns on development, debug or test code, and the Debug configuration of IL2CPP.
[Repository checks](../tools/repository-checks.md) explains the static checks that keep development code out of the game files.

**Test cases.** 003-02, 003-16, 003-17 and 003-18.
003-20 (streaming install) does not apply.

## XR-013: Linking Microsoft Accounts with Publisher Accounts

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-013-linking-microsoft-accounts-with-publisher-accounts>

**What it asks.** The game handles links between the player's Microsoft account and a publisher account in the way the XR describes.

**What the code does.**
The game signs the XBOX user in to PlayFab with no account form and no password ([`OnlineAccount.cs`](../Assets/NetRumble/Adapters/PlayFab/OnlineAccount.cs)).
The player never sees the PlayFab account.
Before a sign-in that can make a PlayFab account, the game reads the user's age group ([`XboxUsers.cs`](../Assets/NetRumble/Adapters/Xbox/XboxUsers.cs)).
It lets PlayFab make an account silently only for a teen or an adult ([`PlatformAgeGroup.cs`](../Assets/NetRumble/Platform/Identity/PlatformAgeGroup.cs)).
A child, or a user whose age group is unknown, signs in only to an account that already exists. With no such account, online play is unavailable for that player.

**Test cases.** 013-01.

## XR-014: Player Data and Personal Information

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-014-player-data-and-personal-information>

**What it asks.** The game shows no player's personal information to other players. It asks a player for no personal data that it does not need.

**What the code does.**
The game shows other players by gamertag only, never by XBOX user ID or PlayFab entity ID ([`SessionPlayerNames.cs`](../Assets/NetRumble/Screens/Online/SessionPlayerNames.cs)).
It asks the player for no personal data.
The PlayFab adapter never logs tokens, session tickets or passwords ([`KitLog.cs`](../Assets/NetRumble/Adapters/PlayFab/Runtime/KitLog.cs)).

**Test cases.** 014-01 and 014-02.

## XR-015: Managing Player Communication

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-015-managing-player-communication>

**What it asks.** Voice and text chat follow each player's XBOX privacy settings, mute list and block list.

**What the code does.**
The PlayFab adapter's Party code applies the XBOX chat rules ([`XboxChatPolicy.cs`](../Assets/NetRumble/Adapters/PlayFab/Privacy/XboxChatPolicy.cs), [`PartyOwner.cs`](../Assets/NetRumble/Adapters/PlayFab/Networking/PartyOwner.cs)). See [PlayFab](playfab.md).
For each other player whose XBOX user ID Party confirmed, it checks voice and text separately, and it reads the mute and avoid lists ([`GdkXboxPrivacy.cs`](../Assets/NetRumble/Adapters/PlayFab/Privacy/GdkXboxPrivacy.cs)).
Chat with a player stays off until those checks answer.
The game checks the player's communication privilege when chat starts ([`XboxPrivileges.cs`](../Assets/NetRumble/Adapters/Xbox/XboxPrivileges.cs)).
The player can mute another player from the player actions popup ([`PlayerActionsScreen.cs`](../Assets/NetRumble/Screens/Online/PlayerActionsScreen.cs)).

**Test cases.** 015-01, 015-02 and 015-03.

## XR-018: User-Generated Content

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-018-user-generated-content>

**What it asks.** The game filters text that players write, and players can report another player.

**What the code does.**
Each chat message goes through XBOX services' string verification before other players see it ([`XboxChatTextCheck.cs`](../Assets/NetRumble/Adapters/PlayFab/XboxChatTextCheck.cs), [`XboxStringVerifier.cs`](../Assets/NetRumble/Adapters/Xbox/XboxStringVerifier.cs)).
Voice chat captions go through the same check ([`PlayFabCaptions.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabCaptions.cs)).
Report Player sends a report to XBOX services ([`XboxPlayerReports.cs`](../Assets/NetRumble/Adapters/Xbox/XboxPlayerReports.cs)).
When no report can go, the game opens the player's profile card, which has the platform's own report.

**Test cases.** 018-01.

## XR-022: Official Naming Standards

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-022-official-naming-standards>

**What it asks.** The game uses the official names of XBOX terms, such as gamertag and XBOX network.

**What the code does.**
All the text that the player sees is in one file, [`EnglishText.cs`](../Assets/NetRumble/Text/EnglishText.cs), keyed by [`TextId.cs`](../Assets/NetRumble/Text/TextId.cs).
So you can review all the game's words in one place.

**Test cases.** 022-01.

## XR-037: Dependencies on Content Packages

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-037-dependencies-on-content-packages>

**What it asks.** The base game and its saves do not depend on extra content packages.

**What the code does.** Nothing. The game has no extra content packages.

**Test cases.** 037-01, 037-02, 037-03 and 037-04 do not apply.

## XR-045: XBOX Network and Account Privileges

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-045-xbox-network-and-account-privileges>

**What it asks.** The game checks the player's privileges before multiplayer and chat. When a privilege is missing, the game tells the player, and it lets the system offer a fix.

**What the code does.**
Each online entry checks the multiplayer privilege first ([`PrivilegeStep.cs`](../Assets/NetRumble/Core/Online/PrivilegeStep.cs)).
When the check says no and the system can fix it, the game opens the system's window, and then checks again ([`XboxPrivileges.cs`](../Assets/NetRumble/Adapters/Xbox/XboxPrivileges.cs)).
When the answer is still no, the game shows a message for the reason, such as a missing subscription or a family setting ([`EnglishText.cs`](../Assets/NetRumble/Text/EnglishText.cs)).

**Test cases.** 045-01 and 045-02.

## XR-046: Display Name and Gamerpic

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-046-display-name-and-gamerpic>

**What it asks.** The game shows the player's gamertag as the display name. Where it shows a picture, it uses the gamerpic.

**What the code does.**
The game reads gamertags from the XBOX profile service ([`XboxProfiles.cs`](../Assets/NetRumble/Adapters/Xbox/XboxProfiles.cs)) and gamerpics from the platform ([`XboxGamerPictures.cs`](../Assets/NetRumble/Adapters/Xbox/XboxGamerPictures.cs)).
Lists of players show both ([`PlayerPictureView.cs`](../Assets/NetRumble/Screens/Focus/PlayerPictureView.cs)).

**Test cases.** 046-01.

## XR-047: User-Profile Access

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-047-user-profile-access>

**What it asks.** Where the game lists other players, the player can open the system's profile card of each one.

**What the code does.**
View Profile opens the system's profile card ([`XboxProfileCards.cs`](../Assets/NetRumble/Adapters/Xbox/XboxProfileCards.cs)).
It is in the player actions popup of a match or lobby ([`PlayerActionsScreen.cs`](../Assets/NetRumble/Screens/Online/PlayerActionsScreen.cs)), in the actions of a leaderboard row ([`LeaderboardPlayerScreen.cs`](../Assets/NetRumble/Screens/Records/LeaderboardPlayerScreen.cs)), and in the friend list ([`FriendProfilesScreen.cs`](../Assets/NetRumble/Screens/Online/FriendProfilesScreen.cs)).
It shows only for a player whose XBOX user ID the services confirmed.
Each sandbox has its own leaderboard, so the game can confirm the XBOX user ID of each row in the sandbox of the device ([The board name](leaderboards.md#the-board-name)).

**Test cases.** 047-01.

## XR-048: Profile Settings Usage

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-048-profile-settings-usage>

**What it asks.** When a player changes the gamertag, the game and its services show the new one.

**What the code does.**
At each sign-in, the game gives the player's gamertag to PlayFab as the display name ([`OnlineAccount.cs`](../Assets/NetRumble/Adapters/PlayFab/OnlineAccount.cs)).
So leaderboards and lobbies show the gamertag of the last sign-in.
When the gamertag changes during play, the game's own name changes ([`OnlineAccount.Changes.cs`](../Assets/NetRumble/Adapters/PlayFab/OnlineAccount.Changes.cs)).

**Test cases.** 048-01.

## XR-052: User State and Title-Save Location

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-052-user-state-and-title-save-location-roaming-and-dependencies>

**What it asks.** The game keeps each player's data with that player's XBOX account, so it roams with the player.

**What the code does.**
The game saves its data in the XBOX save folder that the GDK gives the signed-in user ([`XboxGameSaves.cs`](../Assets/NetRumble/Adapters/Xbox/XboxGameSaves.cs), [`SaveSlot.cs`](../Assets/NetRumble/Adapters/Xbox/SaveSlot.cs)).
The saves hold the options, the achievement counters and the match history ([`ProfilePayload.cs`](../Assets/NetRumble/Game/Profile/ProfilePayload.cs)).
The sign-in reads the saves before the main menu shows.

**Test cases.** 052-05 and 052-06.
052-01 and 052-02 cover the advanced user model, so they do not apply.

## XR-055: Achievements and Gamerscore

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-055-achievements-and-gamerscore>

**What it asks.** The game's achievements work as configured in Partner Center, and the game reports progress correctly.

**What the code does.**
[`XboxAchievementReporter.cs`](../Assets/NetRumble/Adapters/Xbox/XboxAchievementReporter.cs) reports the percent of each achievement.
It uses the Achievements Manager once that has synced the player ([`XboxAchievementsManager.cs`](../Assets/NetRumble/Adapters/Xbox/XboxAchievementsManager.cs)), and the plain call `XblAchievementsUpdateAchievementAsync` before that.
[`AchievementReports.cs`](../Assets/NetRumble/Adapters/Xbox/AchievementReports.cs) and [`CachedAchievement.cs`](../Assets/NetRumble/Adapters/Xbox/CachedAchievement.cs) keep what the service already holds, so the game sends only a change.

**Test cases.** 055-01.

## XR-057: Unlocking Achievements

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-057-unlocking-achievements>

**What it asks.** An achievement unlocks only for the player who earned it, and needs no extra purchase.

**What the code does.**
[`AchievementTracker.cs`](../Assets/NetRumble/Game/Profile/AchievementTracker.cs) keeps the local player's lifetime counters, and turns them into a percent for each achievement.
Only gameplay events move the counters.
The counters live in that player's saves ([`AchievementStore.cs`](../Assets/NetRumble/Game/Profile/AchievementStore.cs)).
The game sells nothing.

**Test cases.** 057-01.

## XR-064: Joinable Game Sessions and Online Play

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-064-joinable-game-sessions-and-online-play>

**What it asks.** Friends can join the player's session from outside the game and through invitations. When a join fails, for example because the session is full, the player learns why.

**What the code does.**
While the player's lobby takes players, the game offers it to friends as a multiplayer activity, and it clears the offer when the lobby stops taking players ([`ActivityPublisher.cs`](../Assets/NetRumble/Core/Online/ActivityPublisher.cs), [`XboxActivity.cs`](../Assets/NetRumble/Adapters/Xbox/XboxActivity.cs)).
Accepted invitations and joins from the system come in through [`XboxInvitations.cs`](../Assets/NetRumble/Adapters/Xbox/XboxInvitations.cs).
An invitation can also start or wake the game through protocol activation ([`GameActivationEvents.cs`](../Assets/NetRumble/Adapters/Xbox/GameActivationEvents.cs)).
[`InviteRouter.cs`](../Assets/NetRumble/Startup/InviteRouter.cs) routes each one into the join flow.
During play, a pending invitation makes the game ask whether to leave the current match and join the friend's match.
An invitation that the player accepted in the system's window joins with no question.
A failed or full join shows a message from [`EnglishText.cs`](../Assets/NetRumble/Text/EnglishText.cs).
[Walkthroughs](walkthroughs.md) traces the invitation flow.

**Test cases.** 064-01, 064-02, 064-03 and 064-04.

## XR-067: Maintaining Recently Played With Interactions

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-067-maintaining-recently-played-with-interactions>

**What it asks.** The game adds the players of an online session to the player's recent players.

**What the code does.**
[`RecentPlayers.cs`](../Assets/NetRumble/Core/Online/RecentPlayers.cs) collects each other player whose XBOX user ID the services confirmed.
It sends them in one batch two seconds after the first player, so a match whose players all arrive at its start costs one send.
[`XboxActivity.cs`](../Assets/NetRumble/Adapters/Xbox/XboxActivity.cs) makes the platform call.

**Test cases.** 067-01.

## XR-070: Friends Lists

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-070-friends-lists>

**What it asks.** A friend list in the game uses the player's XBOX friends.

**What the code does.**
**Join Match**, then **Join Friend**, opens [`FriendListScreen.cs`](../Assets/NetRumble/Screens/Online/FriendListScreen.cs).
It lists the XBOX friends whose match the player can join now, from their multiplayer activities ([`FriendJoins.cs`](../Assets/NetRumble/Core/Online/FriendJoins.cs)).
The game keeps no friend list of its own.

**Test cases.** 070-01.

## XR-074: Loss of Connectivity to XBOX and Partner Services

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-074-loss-of-connectivity-to-xbox-and-partner-services>

**What it asks.** When the network or a service goes away, the game tells the player and does not hang. Features that need no network still work.

**What the code does.**
[`KitConnectivity.cs`](../Assets/NetRumble/Adapters/PlayFab/KitConnectivity.cs) gives the game the device's connection.
It reads the PlayFab adapter's one connectivity gate, [`ConnectivityGate.cs`](../Assets/NetRumble/Adapters/PlayFab/Runtime/ConnectivityGate.cs), which reads the platform's connectivity hint and says "offline" only when the hint is sure.
The main menu shows a line when the connection goes and when it comes back.
An online choice with no connection shows a message instead of a wait.
Practice, the match history and the options need no network.
One class drains what an online session leaves behind ([`MultiplayerCleanup.cs`](../Assets/NetRumble/Core/Net/MultiplayerCleanup.cs)).
When it must, it restarts only the multiplayer services, Party and the PlayFab Multiplayer library ([`PlayFabMultiplayerRestart.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabMultiplayerRestart.cs)).
So online play can work again without restarting the game.

**Test cases.** 074-01, 074-02, 074-03 and 074-04.
074-07 and 074-08 do not apply.

## XR-112: Establishing a User and Controller During Initial Activation and Resume

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-112-establishing-a-user-and-controller-during-initial-activation-and-resume>

**What it asks.** The game establishes a user and a controller at start. It shows which user is active.

**What the code does.**
Under the simplified user model, the game adds the user who started it, with no picker ([`XboxUsers.cs`](../Assets/NetRumble/Adapters/Xbox/XboxUsers.cs)).
The main menu shows that user's gamertag.
[`ControllerPairing.cs`](../Assets/NetRumble/Adapters/Xbox/ControllerPairing.cs) reads the controllers that the system pairs with that user.

**Test cases.** 112-04.
112-02, 112-03, 112-05, 112-06 and 112-08 cover the advanced user model, so they do not apply.

## XR-115: Addition and Removal of Users or Controllers During Gameplay

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-115-addition-and-removal-of-users-or-controllers-during-gameplay>

**What it asks.** When the player's controller goes away during play, the game reacts, and play can go on when it comes back.

**What the code does.**
[`ControllerWatch.cs`](../Assets/NetRumble/Startup/ControllerWatch.cs) watches the signed-in player's controller.
When it goes, a notice shows over every screen ([`ControllerNotice.cs`](../Assets/NetRumble/Screens/ControllerNotice.cs)).
When the player's XBOX account signs out, [`AccountReactions.cs`](../Assets/NetRumble/Startup/AccountReactions.cs) saves, ends play and returns to sign-in.
On PC the platform can close the game first ([known issues](known-issues.md)).

**Test cases.** 115-02.
115-03 covers the advanced user model, so it does not apply.

## XR-117: Beta and Game Preview

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-117-betagame-preview-notification>

**What it asks.** A beta or a Game Preview tells its players so.

**What the code does.** Nothing. The game is not a beta or a Game Preview.

**Test cases.** 117-01 does not apply.

## XR-130: XBOX Series X|S Generation

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-130-xbox-series-xs-generation>

**What the code does.** Series X and Series S use the same game modes, account-owned saves and PlayFab multiplayer pools. [Console test case 4.10](manual-test-plan.md#tier-4-console) checks those expectations across the two devices.

**Test cases.** 130-02 (save roaming), 130-03 (online segmentation) and 130-04 (featured game modes) apply to Series X|S.

## XR-132: Service Access Limitations

<https://learn.microsoft.com/en-us/gaming/gdk/docs/store/policies/console/console-certification-requirements-and-tests#xr-132-service-access-limitations>

**What it asks.** The game calls XBOX services within their rate limits.

**What the code does.**
The friend list reads the friends' activities at most once every 30 seconds ([`FriendJoins.cs`](../Assets/NetRumble/Core/Online/FriendJoins.cs)).
The leaderboards do the same ([`PlayFabLeaderboards.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabLeaderboards.cs)).
The PlayFab adapter keeps each privacy list answer until the session ends ([`GdkXboxPrivacy.cs`](../Assets/NetRumble/Adapters/PlayFab/Privacy/GdkXboxPrivacy.cs)).
Recent players go in one batch ([`RecentPlayers.cs`](../Assets/NetRumble/Core/Online/RecentPlayers.cs)), and achievements go only when they change.

**Test cases.** None. Learn keeps XR-132 as a requirement, but it retired the test case 132-01.
