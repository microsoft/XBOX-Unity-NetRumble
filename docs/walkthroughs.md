# Platform walkthroughs (Unity + XBOX + PlayFab)

[Documentation index](README.md)

Each walkthrough lists the steps and what you should see.
Record real runs with the [manual test plan](manual-test-plan.md#recording-a-run).

Source paths are relative to this repository.
When this page names a game class, that class is a sample wrapper.
When it names `Unity.XGamingRuntime` or PlayFab SDK APIs, those are the platform and SDK boundaries that the wrapper calls.
The [glossary](glossary.md) explains the XBOX, Microsoft Game Development Kit (GDK) and PlayFab terms.

## XBOX sign-in and PlayFab identity exchange

- **Prerequisites:** The GDK is installed, the Windows build target is active, and the PC uses the title's sandbox and a test account ([configuration](configuration.md)).
- **Action:** Open [`Start.unity`](../Assets/NetRumble/Scenes/Start.unity), press **Play**, then press any key or button. A player build waits for the same key.
- **Source / API:** [`SignInServices.cs`](../Assets/NetRumble/Startup/SignInServices.cs) builds the route. [`TitleCheck.cs`](../Assets/NetRumble/Adapters/Xbox/TitleCheck.cs) checks the title and the sandbox. [`XboxUsers.cs`](../Assets/NetRumble/Adapters/Xbox/XboxUsers.cs) adds the default user with `XUserAddAsync`. [`OnlineAccount.cs`](../Assets/NetRumble/Adapters/PlayFab/OnlineAccount.cs) runs the sign-in chain. [`PlayerSignIn.cs`](../Assets/NetRumble/Adapters/PlayFab/SignIn/PlayerSignIn.cs) signs in to PlayFab with `PFServiceConfig.AuthenticationLoginWithXUserAsync` in [`SignInCalls.cs`](../Assets/NetRumble/Adapters/PlayFab/SignIn/SignInCalls.cs). [`AcquireUserScreen.cs`](../Assets/NetRumble/Screens/Menus/AcquireUserScreen.cs) shows each stage.
- **Observable outcome:** The sign-in screen names each stage: "Signing in to XBOX", "Signing in to PlayFab", "Publishing your gamertag to PlayFab" and "Syncing your saved data" ([`EnglishText.cs`](../Assets/NetRumble/Text/EnglishText.cs)). Then the main menu opens with the player's gamertag.
- **Unavailable or failure:** In a wrong sandbox, the sign-in stops before any service call. When PlayFab cannot be reached, the sign-in goes on without PlayFab, and online play waits for it. A slow stage says that it "is taking longer than expected". With the simplified user model, a sign-out in the XBOX app while the game runs closes the game ([known issues](known-issues.md)).

## Host Match and Join Match by code

- **Prerequisites:** Two signed-in test accounts on separate devices, with the same build and protocol.
- **Action:** Player A chooses **Host Match** and shares the five-character join code. Player B chooses **Join Match**, then **Lobby Code**, and types the code in "Enter Join Code".
- **Source / API:** [`HostMatchFlow.cs`](../Assets/NetRumble/Core/Online/HostMatchFlow.cs) creates the lobby, then the Party network, then publishes the network's descriptor and the code. [`JoinMatchFlow.cs`](../Assets/NetRumble/Core/Online/JoinMatchFlow.cs) joins the lobby, checks compatibility, joins Party, and waits for the host's admission. [`PlayFabLobbies.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabLobbies.cs) and [`LobbyCalls.cs`](../Assets/NetRumble/Adapters/PlayFab/Lobby/LobbyCalls.cs) call `CreateAndJoinLobby` and `JoinLobby`. [`PlayFabPartyNetworks.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabPartyNetworks.cs) creates and joins the network.
- **Observable outcome:** Each player sees "Checking online permissions", then "Creating match" or "Joining". Both players reach the same lobby roster, and the match starts when each player is ready.
- **Unavailable or failure:** An invalid code, a full match, a started match, an incompatible build, a timeout and the loss of the host are each a join outcome. The join has one budget of 45 seconds ([`JoinMatchFlow.cs`](../Assets/NetRumble/Core/Online/JoinMatchFlow.cs)). When Host Match fails, the game offers a practice match offline instead.

## Quick Match and ticket flow

- **Prerequisites:** The title has the matchmaking queue `unitynr_q` ([`OnlinePlay.cs`](../Assets/NetRumble/Startup/OnlinePlay.cs), [configuration](configuration.md)).
- **Action:** Choose **Matchmaking**, gather the group, press Ready, and wait for the search.
- **Source / API:** [`QuickMatchFlow.cs`](../Assets/NetRumble/Core/Matchmaking/QuickMatchFlow.cs) and its partial files (`QuickMatchFlow.*.cs`) own the phases and steps. [`OnlinePlay.cs`](../Assets/NetRumble/Startup/OnlinePlay.cs) names the queue. [`PlayFabMatchTickets.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabMatchTickets.cs) maps game tickets to PlayFab ticket states. [`PlayerMatchmaking.cs`](../Assets/NetRumble/Adapters/PlayFab/Matchmaking/PlayerMatchmaking.cs) owns the one active ticket and its cancel. [`MatchmakingCalls.cs`](../Assets/NetRumble/Adapters/PlayFab/Matchmaking/MatchmakingCalls.cs) calls `CreateMatchmakingTicket` and `JoinMatchmakingTicketFromId`.
- **Observable outcome:** The lobby says "Searching for a match of 2 to 4 players…". A group of 1 to 3 searches with a ticket. A full group of 4 starts a private match in its own lobby, with no ticket.
- **Unavailable or failure:** A missing queue, a search timeout, a group change, a late ticket cleanup and a restart of the multiplayer services are each an outcome. A cancel holds, even when a match arrives after it ([`MatchTicketState.cs`](../Assets/NetRumble/Adapters/PlayFab/Matchmaking/MatchTicketState.cs)).

## Invitations and Join Friend routing

- **Prerequisites:** The test accounts are friends, and the host publishes a joinable activity.
- **Action:** Send an invitation from a lobby with **Invite To Game...**, then accept it from the shell or in the game. Test **Join Match**, then **Join Friend**, from the main menu.
- **Source / API:** [`XboxActivity.cs`](../Assets/NetRumble/Adapters/Xbox/XboxActivity.cs) publishes the activity with `XblMultiplayerActivitySetActivityAsync`, and opens the invitation UI with `XGameUiShowMultiplayerActivityGameInviteAsync`. [`XboxInvitations.cs`](../Assets/NetRumble/Adapters/Xbox/XboxInvitations.cs) takes the accepted and pending invitation events. [`InviteRouter.cs`](../Assets/NetRumble/Startup/InviteRouter.cs) keeps each request until the game can act. [`InviteJoin.cs`](../Assets/NetRumble/Core/Online/InviteJoin.cs) runs the online entry, the lobby join and the handoff. [`FriendJoins.cs`](../Assets/NetRumble/Core/Online/FriendJoins.cs) reads the friends' joinable activities, at most once each 30 seconds.
- **Observable outcome:** An invitation join passes the online entry checks. When the player is in a match and gets an invitation that they have not accepted in the system's window, the game asks "Leave the current match and join your friend's match?". An invitation accepted in the system's window joins with no question.
- **Unavailable or failure:** A missing activity, a stale invitation, a privilege that is not granted and the offline state each end with a request or join outcome.

## Privileges, privacy, and chat safety

- **Prerequisites:** A signed-in XBOX user and an online path.
- **Action:** Start an online path, and watch the privilege and chat behavior. You can also test with an account that has no multiplayer or communication privilege.
- **Source / API:** [`PrivilegeStep.cs`](../Assets/NetRumble/Core/Online/PrivilegeStep.cs) checks the privilege, lets the system UI resolve it when it can, then checks again. [`XboxPrivileges.cs`](../Assets/NetRumble/Adapters/Xbox/XboxPrivileges.cs) calls `XUserCheckPrivilege` and `XUserResolvePrivilegeWithUiAsync`. [`PlayFabMatchChat.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabMatchChat.cs) sends and receives text and keeps each player's voice state. [`GdkXboxPrivacy.cs`](../Assets/NetRumble/Adapters/PlayFab/Privacy/GdkXboxPrivacy.cs) applies XBOX privacy with `XblPrivacyBatchCheckPermissionAsync`. [`XboxStringVerifier.cs`](../Assets/NetRumble/Adapters/Xbox/XboxStringVerifier.cs) checks typed text with `XblStringVerifyStringAsync`.
- **Observable outcome:** The multiplayer privilege gates the online entry. The communication privilege and the privacy settings gate chat. The text check can refuse a message without ending the match.
- **Unavailable or failure:** A failed privilege check has its own outcome. Chat can be off while the match goes on.

## Leaderboards and score posting

- **Prerequisites:** A signed-in PlayFab session, and the leaderboard of the device's sandbox on the title, for example `GlobalScore_XDKS_1` ([leaderboards](leaderboards.md)).
- **Action:** Choose **Leaderboards** to read the top rows. Finish an online match with a score to post it.
- **Source / API:** [`GameLeaderboards.cs`](../Assets/NetRumble/Startup/GameLeaderboards.cs) wires the PlayFab feature or its stand-in. [`PlayFabLeaderboards.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabLeaderboards.cs) reads the top 10 rows of the board of the device's sandbox, at most once each 30 seconds, and checks the rows' XBOX user IDs. [`PlayFabScorePosts.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabScorePosts.cs) posts a score only when it is higher than the player's best. The calls go through [`LeaderboardCalls.cs`](../Assets/NetRumble/Adapters/PlayFab/Leaderboards/LeaderboardCalls.cs).
- **Observable outcome:** The screen says "Loading…", then shows one row for each player with the rank, the name and the score. **Refresh** stays off for 30 seconds after each read. After an online match, the screen says where the last score submission is. Practice posts no score.
- **Unavailable or failure:** The offline state, no PlayFab sign-in, or a title that denies the client API stop a post, and each has its own outcome.

## Lifecycle, suspend, and resume behavior

- **Prerequisites:** A running session in Practice or in online play.
- **Action:** Put the PC to Sleep or suspend the title on a Series X|S development kit, then resume. On PC, **F9** in the Editor or a development player simulates a full suspend rather than Windows Sleep.
- **Source / API:** [`GameBootstrap.cs`](../Assets/NetRumble/Startup/GameBootstrap.cs) orders the frame updates and the shutdown. [`GameLifecycle.cs`](../Assets/NetRumble/Startup/GameLifecycle.cs) runs the suspend and resume steps. [`PlayFabRuntimeHost.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabRuntimeHost.cs) tells the PlayFab adapter about the suspend. [`OnlineAccount.cs`](../Assets/NetRumble/Adapters/PlayFab/OnlineAccount.cs) handles the saves and the user after a suspend.
- **Observable outcome:** A console suspend or the [F9 simulation](../Assets/NetRumble/Development/Practice/SuspendTestKey.cs) ends every match, even Practice. On resume, saves reload and the main menu shows "Match Ended". PC Sleep ends online play but pauses Practice; waking the PC continues that Practice match.
- **Unavailable or failure:** The resume still depends on the account and the services. A resumed game is not ready for online play until the online entry checks pass again.
