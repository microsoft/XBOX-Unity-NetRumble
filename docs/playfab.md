# PlayFab in NetRumble

[Documentation index](README.md)

> **You do not need this page to run the sample.** It shows where each PlayFab feature lives in the code, for people who read or change it.

NetRumble uses PlayFab for sign-in, cloud saves, lobbies, matchmaking, Party networks, chat and leaderboards.
All of its PlayFab code is in one place: the PlayFab adapter, in [`Assets/NetRumble/Adapters/PlayFab`](../Assets/NetRumble/Adapters/PlayFab).
The adapter uses only the public C# API of the PlayFab SDK for Unity.
It declares no native calls into the SDK, uses no internal SDK members, and uses no reflection to reach them.

See also: [Architecture](architecture.md) · [Configuration](configuration.md#the-playfab-settings-asset) · [Multiplayer](multiplayer.md) · [Matchmaking](matchmaking.md) · [Leaderboards](leaderboards.md) · [SDK maintenance](sdk-maintenance.md)

- [Where the code lives](#where-the-code-lives)
- [Sign-in](#sign-in)
- [Cloud saves](#cloud-saves)
- [Lobbies](#lobbies)
- [Matchmaking](#matchmaking)
- [Party networks](#party-networks)
- [Chat and XBOX privacy](#chat-and-xbox-privacy)
- [Leaderboards](#leaderboards)
- [The runtime and the pump](#the-runtime-and-the-pump)
- [The settings asset](#the-settings-asset)
- [No garbage on hot paths](#no-garbage-on-hot-paths)
- [The PlayFab SDK](#the-playfab-sdk)

---

## Where the code lives

Each feature has three parts:

1. **A game service** at the root of the adapter. It implements an interface of the game, from [`Assets/NetRumble/Platform`](../Assets/NetRumble/Platform).
2. **The feature's state**, in the feature's folder. It runs the feature's operations and keeps their results.
3. **A calls file**, in the feature's folder. It holds the feature's SDK calls, so you can read every call in one place.

| Feature | Game service | State | Calls file |
|---|---|---|---|
| Sign-in | [`OnlineAccount`](../Assets/NetRumble/Adapters/PlayFab/OnlineAccount.cs) | [`SignIn/PlayerSignIn`](../Assets/NetRumble/Adapters/PlayFab/SignIn/PlayerSignIn.cs) | [`SignIn/SignInCalls`](../Assets/NetRumble/Adapters/PlayFab/SignIn/SignInCalls.cs) |
| Cloud saves | [`PlayFabCloudSaves`](../Assets/NetRumble/Adapters/PlayFab/PlayFabCloudSaves.cs) | [`CloudSaves/PlayerUserData`](../Assets/NetRumble/Adapters/PlayFab/CloudSaves/PlayerUserData.cs) | [`CloudSaves/UserDataCalls`](../Assets/NetRumble/Adapters/PlayFab/CloudSaves/UserDataCalls.cs) |
| Lobbies | [`PlayFabLobbies`](../Assets/NetRumble/Adapters/PlayFab/PlayFabLobbies.cs) | [`Lobby/PlayerLobbies`](../Assets/NetRumble/Adapters/PlayFab/Lobby/PlayerLobbies.cs) | [`Lobby/LobbyCalls`](../Assets/NetRumble/Adapters/PlayFab/Lobby/LobbyCalls.cs) |
| Matchmaking | [`PlayFabMatchTickets`](../Assets/NetRumble/Adapters/PlayFab/PlayFabMatchTickets.cs) | [`Matchmaking/PlayerMatchmaking`](../Assets/NetRumble/Adapters/PlayFab/Matchmaking/PlayerMatchmaking.cs) | [`Matchmaking/MatchmakingCalls`](../Assets/NetRumble/Adapters/PlayFab/Matchmaking/MatchmakingCalls.cs) |
| Party networks | [`PlayFabPartyNetworks`](../Assets/NetRumble/Adapters/PlayFab/PlayFabPartyNetworks.cs), [`PartyMatchTransport`](../Assets/NetRumble/Adapters/PlayFab/PartyMatchTransport.cs) | [`Networking/PartyOwner`](../Assets/NetRumble/Adapters/PlayFab/Networking/PartyOwner.cs), [`Networking/PartyNetwork`](../Assets/NetRumble/Adapters/PlayFab/Networking/PartyNetwork.cs) | [`Networking/PartyCalls`](../Assets/NetRumble/Adapters/PlayFab/Networking/PartyCalls.cs), [`Networking/PartyNetworkCalls`](../Assets/NetRumble/Adapters/PlayFab/Networking/PartyNetworkCalls.cs) |
| Chat | [`PlayFabMatchChat`](../Assets/NetRumble/Adapters/PlayFab/PlayFabMatchChat.cs), [`PlayFabCaptions`](../Assets/NetRumble/Adapters/PlayFab/PlayFabCaptions.cs) | [`Chat/PlayerChat`](../Assets/NetRumble/Adapters/PlayFab/Chat/PlayerChat.cs) | [`Networking/PartyCalls`](../Assets/NetRumble/Adapters/PlayFab/Networking/PartyCalls.cs) |
| Leaderboards | [`PlayFabLeaderboards`](../Assets/NetRumble/Adapters/PlayFab/PlayFabLeaderboards.cs), [`PlayFabScorePosts`](../Assets/NetRumble/Adapters/PlayFab/PlayFabScorePosts.cs) | [`Leaderboards/PlayerLeaderboards`](../Assets/NetRumble/Adapters/PlayFab/Leaderboards/PlayerLeaderboards.cs) | [`Leaderboards/LeaderboardCalls`](../Assets/NetRumble/Adapters/PlayFab/Leaderboards/LeaderboardCalls.cs) |

Other folders:

- `Multiplayer` starts and stops the PlayFab Multiplayer library, which the lobbies and the matchmaking share. Its calls are in [`Multiplayer/MultiplayerCalls`](../Assets/NetRumble/Adapters/PlayFab/Multiplayer/MultiplayerCalls.cs).
- `Privacy` holds the XBOX privacy checks of the chat.
- `Runtime` holds what the features share: the runtime, the pump, the settings, the results, the pools and the log. The start and stop of PlayFab Services are in [`Runtime/PlayFabServices`](../Assets/NetRumble/Adapters/PlayFab/Runtime/PlayFabServices.cs).

Some names in the adapter start with `Kit`, such as `KitRuntime`, `KitSettings` and `KitConnectivity`.
They are parts of the PlayFab adapter.

---

## Sign-in

`OnlineAccount` signs the player in to XBOX first and then to PlayFab.
[`PlayerSignIn`](../Assets/NetRumble/Adapters/PlayFab/SignIn/PlayerSignIn.cs) does the PlayFab part with the XBOX user.

SDK calls, in [`SignInCalls`](../Assets/NetRumble/Adapters/PlayFab/SignIn/SignInCalls.cs):

- `AuthenticationLoginWithXUserAsync` signs the player in with the XBOX user.
- `AuthenticationReLoginWithXUserAsync` refreshes the sign-in. It signs the same player in again and replaces the token in place.
- `AccountManagementSetDisplayNameAsync` sets the PlayFab display name to the XBOX gamertag.
- `AccountManagementGetTitlePlayersFromXboxLiveIDsAsync` finds which PlayFab player owns an XBOX user ID. The chat uses it. See [Chat and XBOX privacy](#chat-and-xbox-privacy).

What to watch for:

- When the PlayFab sign-in fails, the attempt goes on without PlayFab. The XBOX sign-in and the saves still work.
- When the display name fails, the log has a warning, and the attempt still ends well.
- The adapter creates a PlayFab account for a teen or an adult who has none. For a child, it signs in only to an account that exists.
- A display name has printable ASCII characters only.
- Each PlayFab sign-in operation has a time limit of 30 seconds.
- The XBOX user is the only way to sign in to PlayFab, in every build.

[Platform services](platform-services.md#playfab-sign-in) shows what the player sees.

---

## Cloud saves

`PlayFabCloudSaves` keeps a copy of the player's saves in PlayFab player data.
The XBOX saves stay the main copy.

SDK calls, in [`UserDataCalls`](../Assets/NetRumble/Adapters/PlayFab/CloudSaves/UserDataCalls.cs):

- `PlayerDataManagementClientGetUserDataAsync`
- `PlayerDataManagementClientUpdateUserDataAsync`

What to watch for:

- Each key starts with `NetRumbleUnity.`. The value is Base64 text.
- A value can hold at most 750 bytes, which is 1,000 characters of Base64.
- The cloud copy runs only when the `PlayerData` feature is on in the settings asset. It is off in the sample's asset. See [The settings asset](#the-settings-asset).

[Platform services](platform-services.md#the-playfab-cloud-copy) explains how the copies merge.

---

## Lobbies

`PlayFabLobbies` creates, finds and joins the lobbies of a match.

SDK calls, in [`LobbyCalls`](../Assets/NetRumble/Adapters/PlayFab/Lobby/LobbyCalls.cs), on `PlayFabMultiplayer`:

- `CreateAndJoinLobby`
- `FindLobbies`
- `JoinLobby`
- `JoinArrangedLobby`, for a lobby that the matchmaking made

The lobby holds the descriptor of the match's Party network, which only the lobby's members can read.
Every lobby that the game makes gets automatic owner migration.
The PlayFab Multiplayer library processes the lobby changes in the pump, through [`MultiplayerLibrary`](../Assets/NetRumble/Adapters/PlayFab/Multiplayer/MultiplayerLibrary.cs).

[Multiplayer](multiplayer.md) explains the lobby flow.

---

## Matchmaking

`PlayFabMatchTickets` runs the match tickets of Quick Match.

SDK calls, in [`MatchmakingCalls`](../Assets/NetRumble/Adapters/PlayFab/Matchmaking/MatchmakingCalls.cs):

- `CreateMatchmakingTicket`
- `JoinMatchmakingTicketFromId`
- The cancel of a ticket
- `GetMatchDetails`

The matchmaking uses the same PlayFab Multiplayer library as the lobbies, so it starts after them.

[Matchmaking](matchmaking.md) explains the queue and the flow.

---

## Party networks

The match runs over a PlayFab Party network.
`PlayFabPartyNetworks` creates and joins the network.
`PartyMatchTransport` sends and receives the game's messages over it.

The adapter calls the SDK's lower-level Party layer, `PartyCSharpSDK.SDK`.
It does not use the Party component `PlayFabMultiplayerManager`.
So the adapter does the XBOX chat work itself: the chat permissions, the voice devices and the XBOX user ID checks.

SDK calls:

- [`PartyCalls`](../Assets/NetRumble/Adapters/PlayFab/Networking/PartyCalls.cs): `PartyInitialize`, `PartyCleanup`, `PartyCreateLocalUser` and the chat controls.
- [`PartyNetworkCalls`](../Assets/NetRumble/Adapters/PlayFab/Networking/PartyNetworkCalls.cs): `PartyCreateNewNetwork`, `PartyConnectToNetwork`, `PartyNetworkAuthenticateLocalUser` and `PartyEndpointSendMessage`.

[`PartyOwner`](../Assets/NetRumble/Adapters/PlayFab/Networking/PartyOwner.cs) owns the Party library for the whole adapter.
The tests for `PartyMatchTransport` are in [`Tests/EditMode`](../Assets/NetRumble/Tests/EditMode).

---

## Chat and XBOX privacy

`PlayFabMatchChat` runs the voice chat and the text chat of a match.
`PlayFabCaptions` gives the game the captions of the voice chat.

How the code does it:

- **Permissions.** [`Privacy/GdkXboxPrivacy`](../Assets/NetRumble/Adapters/PlayFab/Privacy/GdkXboxPrivacy.cs) reads the XBOX privacy settings through Unity's Microsoft Game Development Kit (GDK) package. It calls `XblPrivacyBatchCheckPermissionAsync`, `XblPrivacyGetMuteListAsync` and `XblPrivacyGetAvoidListAsync`. The chat sets the Party chat permissions from the answers.
- **Voice devices.** [`XboxChatPolicy`](../Assets/NetRumble/Adapters/PlayFab/Privacy/XboxChatPolicy.cs) picks the player's default audio input and output, with the player's XBOX user ID. So the voice uses the headset of that player.
- **Checked XBOX user IDs.** [`SignIn/PlayFabXboxIdOwnerLookup`](../Assets/NetRumble/Adapters/PlayFab/SignIn/PlayFabXboxIdOwnerLookup.cs) asks PlayFab which player owns the XBOX user ID that a remote player claims. Each failure denies the chat.
- **Text.** [`XboxChatTextCheck`](../Assets/NetRumble/Adapters/PlayFab/XboxChatTextCheck.cs) checks each text with XBOX string verification. A text passes only when XBOX services answer that it is acceptable. Otherwise the adapter neither sends nor shows it.
- **Captions.** [`Chat/ChatCaptions`](../Assets/NetRumble/Adapters/PlayFab/Chat/ChatCaptions.cs) sets the Party transcription options when the `PartyAccessibility` feature is on. Each caption tells whether it came from the speaker's microphone or from text-to-speech.
- **Volume.** The voice volume goes to Party through `PartyChatControlSetAudioRenderVolume`.

[Platform services](platform-services.md#privileges-permissions-and-age-group) explains the privileges that the chat needs.

---

## Leaderboards

`PlayFabLeaderboards` reads the leaderboard.
`PlayFabScorePosts` posts the player's score.

SDK calls, in [`LeaderboardCalls`](../Assets/NetRumble/Adapters/PlayFab/Leaderboards/LeaderboardCalls.cs):

- `LeaderboardsGetLeaderboardAsync`
- `LeaderboardsGetLeaderboardAroundEntityAsync`
- `LeaderboardsUpdateLeaderboardEntriesAsync`

What to watch for:

- Each XBOX sandbox has its own leaderboard, for example `GlobalScore_XDKS_1` ([`ScoreBoardNames`](../Assets/NetRumble/Adapters/PlayFab/ScoreBoardNames.cs)). The game reads its top 10 rows.
- The game reads the leaderboard at most once every 30 seconds.
- The game posts a score only when it is higher than the player's best.
- When the leaderboards cannot start, [`GameLeaderboards`](../Assets/NetRumble/Startup/GameLeaderboards.cs) gives stand-ins. The reader answers each read as unavailable, so the Leaderboards screen says that this build does not have the feature. The stand-in poster posts nothing.

[Leaderboards](leaderboards.md) explains the PlayFab setup of the leaderboard.

---

## The runtime and the pump

[`KitRuntime`](../Assets/NetRumble/Adapters/PlayFab/Runtime/KitRuntime.cs) runs the features of the adapter.
The game owns it.

- [`PlayFabRuntimeHost`](../Assets/NetRumble/Adapters/PlayFab/PlayFabRuntimeHost.cs) loads the settings and creates the runtime in manual pump mode.
- The game calls `PlayFabRuntimeHost.Pump` once a frame, right after the GDK callbacks run. See [The frame loop](architecture.md#the-frame-loop).
- The runtime holds at most 16 subsystems. [`PlayFabMultiplayer`](../Assets/NetRumble/Adapters/PlayFab/PlayFabMultiplayer.cs) adds them in this order: the Party owner, the Party network, the chat, the lobbies and the matchmaking.

Each pump has three steps:

1. Read the SDK tasks that ended.
2. Pump each subsystem.
3. Write the queued log lines to the Unity Console, when that output is on.

What to watch for:

- **Suspend.** Each subsystem drops its sessions, in the reverse order of its start. The resume goes through the pump.
- **Shutdown.** The subsystems stop in reverse order. Each step has a time limit of 5 seconds. While the SDK shuts down, the adapter holds a quit for at most 30 seconds ([`KitRuntime.QuitWaitLimitSeconds`](../Assets/NetRumble/Adapters/PlayFab/Runtime/KitRuntime.cs)). The game's own quit work has a separate limit of 8 seconds.
- **Restart.** When the PlayFab Multiplayer services fail, the game can restart them. The default time limit is 10 seconds.
- **The Gaming Runtime.** The adapter never starts or stops the Gaming Runtime. The game does that, through [`GamingRuntimeHost`](../Assets/NetRumble/Adapters/Xbox/GamingRuntimeHost.cs).

---

## The settings asset

The PlayFab settings are in [`PlayFabAdapterSettings.asset`](../Assets/NetRumble/Adapters/PlayFab/Resources/NetRumble/PlayFabAdapterSettings.asset).
Its script is [`KitSettings.cs`](../Assets/NetRumble/Adapters/PlayFab/Runtime/KitSettings.cs).
`PlayFabRuntimeHost` loads it from `Resources` as `NetRumble/PlayFabAdapterSettings`.

| Field | Value in the sample | What it does |
|---|---|---|
| Title ID | `17C9B6` | The PlayFab title |
| Log level | 2 (`Warning`) | How much the adapter logs: failures, and problems that it could handle |
| Enabled features | 253 | The features that the adapter starts (see below) |
| Operation capacity | 32 | The pool size of the live operations of a feature that has no settings of its own, such as the sign-in |
| Listener capacity | 8 | The pool size of the listeners of a feature that has no settings of its own |
| Log message capacity | 64 | The most log lines that the adapter keeps between two writes to the Unity Console |
| Diagnostics | 0 | The diagnostics that allocate, such as the log's output to the Unity Console. They are off. |

Each pool is made at start-up, and a full pool never grows by itself.
The asset never holds a secret key.

The value 253 turns on these features of [`KitFeatures`](../Assets/NetRumble/Adapters/PlayFab/Runtime/KitFeatures.cs):

| Feature | On in the sample |
|---|---|
| `XboxSignIn` | Yes |
| `Lobby` | Yes |
| `Matchmaking` | Yes |
| `PartyNetwork` | Yes |
| `PartyChat` | Yes |
| `PartyAccessibility` (captions and text-to-speech) | Yes |
| `Leaderboards` | Yes |
| `GameSave` | No |
| `PlayerData` | No |

[Configuration](configuration.md#the-playfab-settings-asset) explains how to point the sample at your own PlayFab title.

---

## No garbage on hot paths

The adapter's own code makes no garbage on its hot paths.
A hot path is code that runs every frame, or in a steady state such as a match.

- The adapter marks each hot-path method with `[HotPath]`, from [`HotPathAttribute.cs`](../Assets/NetRumble/Adapters/PlayFab/Runtime/HotPathAttribute.cs). The attribute does nothing at run time.
- A static allocation gate scans from each marked method. It fails the build when a marked method can reach an allocation that its allow list does not permit.
- The adapter keeps its objects in fixed pools, such as [`FixedPool`](../Assets/NetRumble/Adapters/PlayFab/Runtime/FixedPool.cs), with sizes from [`KitPoolSizes`](../Assets/NetRumble/Adapters/PlayFab/Runtime/KitPoolSizes.cs).
- The adapter's log writes into a reused buffer, through [`LogTextWriter`](../Assets/NetRumble/Adapters/PlayFab/Runtime/LogTextWriter.cs).

The PlayFab SDK makes some garbage of its own on hot paths.
The gate lists each hot-path call into the SDK as an SDK call, and it does not fail for it.
The adapter does not work around that garbage.

[SDK maintenance](sdk-maintenance.md#the-allocation-gate) explains the gate, and [Repository checks](../tools/repository-checks.md#the-build-checks-buildps1) explains how to run it.

---

## The PlayFab SDK

NetRumble uses the PlayFab SDK for Unity, `microsoft.playfab.sdk`.
The repository holds its own copy of the SDK in [`Packages/microsoft.playfab.sdk`](../Packages/microsoft.playfab.sdk): the official release 4.0.0 of `PlayFab/PlayFabSDK_Unity`, byte for byte.

- Only `NetRumble.Adapters.PlayFab` references the SDK's assembly, `PlayFabAssembly`.
- Without the SDK, the adapter does not compile. Unity takes the copy as an embedded package, so it needs no download.
- `tools/build.ps1` checks that the copy is the one that [`tools/release-dependencies.json`](../tools/release-dependencies.json) records.

[SDK maintenance](sdk-maintenance.md) explains how to update the copy.
