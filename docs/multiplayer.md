# Multiplayer

[Documentation index](README.md)

This page explains how NetRumble for Unity plays online. It covers the network model, the message protocol, Host Match and Join Match, the PlayFab Party network, and chat. Quick Match has its own page: [matchmaking.md](matchmaking.md).

NetRumble for Unity is the Unity version of XBOX Godot NetRumble. It shares that game's rules and flows, but it has its own XBOX and PlayFab titles. It does not play with Godot NetRumble. Each game has its own message format, its own game ID and its own version numbers ([`NetProtocol.cs`](../Assets/NetRumble/Core/Net/NetProtocol.cs)).

- [At a glance](#at-a-glance)
- [How the code is layered](#how-the-code-is-layered)
- [The network model](#the-network-model)
- [The message protocol](#the-message-protocol)
- [Lobbies](#lobbies)
- [Starting online play](#starting-online-play)
- [Host Match](#host-match)
- [Join Match](#join-match)
- [The hosted session](#the-hosted-session)
- [The PlayFab Party network](#the-playfab-party-network)
- [How the PlayFab adapter wraps Party](#how-the-playfab-adapter-wraps-party)
- [Chat](#chat)
- [Testing multiplayer](#testing-multiplayer)
- [Time limits](#time-limits)
- [Learn more](#learn-more)

## At a glance

- An online match has 2 to 4 players. Practice has 1 player and bots.
- The host runs the match. The other players send input and show the host's world.
- Players find each other through PlayFab lobbies: a join code for Host Match, and matchmaking for Quick Match.
- The game data goes over a PlayFab Party network, through Party's relay.
- The messages use NetRumble's own binary format.
- Voice chat runs in the lobby and the match. Typed text runs in the match only. Captions show other players' voices.
- One online session runs at a time.

## How the code is layered

The online code has three layers. The layers keep the game rules apart from the services, so you can read each part alone.

```text
Core (Assets/NetRumble/Core)            the game rules, the online flows and the message protocol
  │  talks only to small interfaces
  ▼
Platform (Assets/NetRumble/Platform)    the interfaces: ILobbies, IPartyNetworks, IMatchTransport,
  │                                     IMatchChat, IMatchTickets, ILeaderboardReader, ...
  ▼
Adapters (Assets/NetRumble/Adapters)    the classes that implement the interfaces:
  │                                     PlayFab and XBOX services
  ▼
PlayFab SDK and Unity's GDK package     the services that the adapters call
```

- **Core** holds the flows, such as [`HostMatchFlow.cs`](../Assets/NetRumble/Core/Online/HostMatchFlow.cs), [`JoinMatchFlow.cs`](../Assets/NetRumble/Core/Online/JoinMatchFlow.cs) and [`HostedSession.cs`](../Assets/NetRumble/Core/Online/HostedSession.cs). It also holds the match network, [`PartyMatchNetwork.cs`](../Assets/NetRumble/Core/Net/PartyMatchNetwork.cs), and the message code in `Core/Net/Wire`.
- **Platform** holds the interfaces that Core calls, for example [`ILobbies.cs`](../Assets/NetRumble/Platform/Networking/ILobbies.cs), [`IPartyNetworks.cs`](../Assets/NetRumble/Platform/Networking/IPartyNetworks.cs) and [`IMatchTransport.cs`](../Assets/NetRumble/Platform/Networking/IMatchTransport.cs).
- **Adapters** implement each interface. Examples are [`PlayFabLobbies.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabLobbies.cs), [`PlayFabPartyNetworks.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabPartyNetworks.cs) and [`PartyMatchTransport.cs`](../Assets/NetRumble/Adapters/PlayFab/PartyMatchTransport.cs). The PlayFab adapter in `Assets/NetRumble/Adapters/PlayFab` has one folder for each feature. For example, [`Lobby/PlayerLobbies.cs`](../Assets/NetRumble/Adapters/PlayFab/Lobby/PlayerLobbies.cs) wraps the lobbies, and [`Lobby/LobbyCalls.cs`](../Assets/NetRumble/Adapters/PlayFab/Lobby/LobbyCalls.cs) holds every SDK call of that feature. See [playfab.md](playfab.md).

Why this matters: a game rule never calls PlayFab. You can swap the service behind an interface, and the rule does not change. Practice uses the same match code with an offline network ([`OfflineMatchNetwork.cs`](../Assets/NetRumble/Core/Net/OfflineMatchNetwork.cs)). See [architecture.md](architecture.md) for the full picture.

## The network model

NetRumble uses a **host-authoritative** model. One player's game is the host. The host owns the true state of the match.

- **The host** runs the simulation, owns the object IDs, decides every hit and every score, and sends the world state.
- **The other players** send their input. They move their own ship at once, and they smooth the rest of the world toward the host's state.

Why a host model: it is simple, and it needs no game server. One device decides every hit and every score, so players never disagree about the result. The cost is that a player sees other ships a little late. Smoothing hides most of that delay.

The match code calls the same methods in Practice and online. In Practice, [`OfflineMatchNetwork.cs`](../Assets/NetRumble/Core/Net/OfflineMatchNetwork.cs) says that the local game is the host. Its broadcasts do nothing, and bots fill the other places.

### Rates

The simulation runs at 60 ticks per second ([`MatchTiming.cs`](../Assets/NetRumble/Core/Types/MatchTiming.cs)). The network rates are in [`NetworkRates.cs`](../Assets/NetRumble/Core/Types/NetworkRates.cs):

| What | Rate | Who sends it |
|---|---|---|
| World snapshot | 30 per second | the host |
| Match clock | 2 per second | the host |
| Ship input | 60 per second | each other player |

### What the snapshot holds

A `WorldSnapshot` carries one row for each ship and each asteroid: its ID, position, velocity and rotation. A ship row also carries the ship's own state: its health, its shield, its weapon, its ammunition and its power-ups ([`WorldCodec.cs`](../Assets/NetRumble/Core/Net/Wire/WorldCodec.cs)).

The snapshot leaves some things out on purpose:

- **Projectile positions.** A projectile flies in a straight line, so each player moves it from `ProjectileSpawned`. The host sends `ProjectileDetonated` when it hits.
- **Power-ups, spawns, deaths, scores and the match state.** They change rarely, so each has its own reliable message.

Why: a snapshot goes often and can be lost. Rare events go once and reliably, so they are never missed.

### How a player smooths the world

The code is in [`World.Replication.cs`](../Assets/NetRumble/Core/World.Replication.cs), and the values are in [`SnapshotSmoothing.cs`](../Assets/NetRumble/Core/Types/SnapshotSmoothing.cs).

- Other ships and the asteroids move toward the latest snapshot by a factor of 0.35 each frame.
- The player's own ship moves at once from the player's input. The snapshot pulls it back gently, by a factor of 0.12. When the ship is more than 250 pixels off, it snaps to the host's position.
- A player reads a whole message before it applies any part of it. A bad message changes nothing.

### Input

A player sends its full input every time, not only the changes. Input travels unreliably, so a lost packet must not leave a key "stuck". The host checks each input ([`ShipInput.cs`](../Assets/NetRumble/Core/Objects/ShipInput.cs)):

- Each input carries a rising sequence number. The host drops an older input.
- The host drops an input whose named player is not the sender.
- Real input is a stick plus keys, so it is at most about 1.4 long. The host clamps any input that is longer than 4.0.
- When a moving ship gets no input for 1 second, the host stops it. Silence means that the player stalled or dropped.

### Reliable and unreliable delivery

Each message type has one delivery kind ([`MessageRules.cs`](../Assets/NetRumble/Core/Net/Wire/MessageRules.cs)).

- **Unreliable and sequenced:** `WorldSnapshot`, `MatchClock` and `ShipInput`. A newer message replaces an older one.
- **Unreliable:** `GameplayEvent`. It carries one event type and a position, such as a laser shot or a blast, for the effects ([`NRTypes.cs`](../Assets/NetRumble/Core/Types/NRTypes.cs)).
- **Reliable and in order:** every other type.

## The message protocol

All online messages use a small binary format in `Assets/NetRumble/Core/Net/Wire`. All numbers are little-endian.

### Header

Every message starts with a 7-byte header ([`MessageHeader.cs`](../Assets/NetRumble/Core/Net/Wire/MessageHeader.cs)):

| Bytes | Field |
|---|---|
| 0-1 | The magic bytes `N` and `R` |
| 2-3 | The wire version |
| 4 | The message type |
| 5-6 | The payload length |

A message is at most 16,384 bytes, header included.

### The message gate

Every received message passes [`MessageGate.cs`](../Assets/NetRumble/Core/Net/Wire/MessageGate.cs) first. The gate checks, in this order: the header, the type, the version, the sender, the roster and the payload length. [`MessageRules.cs`](../Assets/NetRumble/Core/Net/Wire/MessageRules.cs) gives each type its one sender (the host or a player), its delivery and its limits. Then the reader checks every field: IDs are positive, enumerations name a member, numbers are finite, and counts fit the payload.

The sender of a message comes from Party's authenticated endpoint, never from the bytes.

### Message types

The full list is in [`MessageType.cs`](../Assets/NetRumble/Core/Net/Wire/MessageType.cs). The types fall into these groups:

- **Join and roster:** `RequestIdentity`, `SubmitIdentity`, `RosterEntry`, `PlayerLeft`, `JoinAccepted`, `JoinRefused`, `JoinAdmission`.
- **Lobby choices:** `SubmitReady`, `ReadyState`, `SubmitAppearance`, `Appearance`, `GameMode`.
- **Loading:** `SubmitLoaded`, `PlayerLoaded`.
- **Match state:** `MatchState`, `Countdown`, `MatchClock`, `ScoreUpdated`, `MatchCompleted`, `MatchReset`, `MatchCanceled`.
- **The world:** `MatchCreated`, `MatchStarting`, `WorldSnapshot`, `ProjectileSpawned`, `ProjectileDetonated`, `PowerUpSpawned`, `PowerUpCollected`, `ShipSpawned`, `ShipDestroyed`, `AsteroidSplit`, `GameplayEvent`.
- **Quick Match group flow:** `FlowPhase`, `FlowAck`, `FlowLeave`, `FlowStateRequest`.
- **Input:** `ShipInput`.

### Version and build

The wire version is `NetProtocol.WireVersion`, now `3` ([`NetProtocol.cs`](../Assets/NetRumble/Core/Net/NetProtocol.cs)). A player on another version cannot join. Three messages never change their layout: `RequestIdentity`, `SubmitIdentity` and `JoinRefused`. So a player on any version can still read why the host refused it.

The build ID ([`BuildId.cs`](../Assets/NetRumble/Core/Net/BuildId.cs)) is for information only. It shows in the refusal text, but it never refuses a join.

### The join handshake

1. The host sends `RequestIdentity`.
2. The player sends `SubmitIdentity`, with its name, its claimed XBOX user ID and its look.
3. The host sends the roster and `JoinAccepted`, or it sends `JoinRefused` with a reason.

When the chosen colour is taken, the player gets the first free colour.

The refusal reasons are in [`JoinRefusal.cs`](../Assets/NetRumble/Core/Net/JoinRefusal.cs):

| Reason | What the player reads |
|---|---|
| `MatchInProgress` | "That match has already started. Ask the host for the code again once it ends." |
| `ProtocolMismatch` | "That match is running a different version of the game…", with both versions |
| `SessionFull` | "That match is full." |
| `GroupSearching` | "That matchmaking group has already started searching." |
| `MatchAlreadyStarted` | Used by Quick Match |

The XBOX user ID in `SubmitIdentity` is only a claim. The game never trusts it until the PlayFab adapter checks it ([Chat](#chat)).

## Lobbies

A PlayFab lobby is how players find each other. The lobby holds the search properties, the members and the network descriptor. The game data never goes through the lobby. It goes through the Party network.

### Search properties

Every NetRumble lobby sets these search keys ([`LobbySearch.cs`](../Assets/NetRumble/Core/Net/LobbySearch.cs)):

| Key | Value |
|---|---|
| `string_key1` | The join code, for a hosted match only |
| `string_key2` | The game mode, `DEATHMATCH` |
| `string_key3` | The protocol version, `NetProtocol.VersionString` |
| `string_key4` | The kind of a Quick Match lobby: `matchmaking_staging`, `arranged` or `private_group` |
| `string_key5` | The game ID, `netrumble-unity` |
| `string_key6` | The build ID of the host |

A search filters only on the game ID, plus the code for a search by code. The player checks the version itself, after it joins the lobby and before it joins the network (`LobbySearch.Check`).

Why: a filter on the version would hide the lobby, and the player would read only "No match found". A check after the join can tell the player that the versions differ.

The Party network descriptor is in the lobby property `party_descriptor` ([`LobbyKeys.cs`](../Assets/NetRumble/Adapters/PlayFab/LobbyKeys.cs)). Only members of the lobby can read it.

### Automatic owner migration

Every lobby that NetRumble makes uses **automatic owner migration** ([`PlayFabLobbies.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabLobbies.cs)). That includes each lobby that a search can find: the hosted match and the Quick Match group. When the owner drops, the lobby service picks a new owner, so the lobby does not end.

Why: the game treats the owner as the host, so each lobby that a search finds needs an owner. Automatic owner migration keeps an owner while members stay, and NetRumble's PlayFab adapter skips a search result with no owner ([`LobbyCalls.cs`](../Assets/NetRumble/Adapters/PlayFab/Lobby/LobbyCalls.cs)). Godot NetRumble uses no owner migration for these lobbies, so this is a known difference.

The owner can change, so the game reacts to a change of the owner. See [When the host leaves or changes](#when-the-host-leaves-or-changes).

### The join code

A join code has 5 characters from `ABCDEFGHJKLMNPQRSTUVWXYZ23456789` ([`JoinCode.cs`](../Assets/NetRumble/Core/Online/JoinCode.cs)). The alphabet leaves out `I`, `O`, `0` and `1`, so players can read a code aloud without confusion.

- The start-up makes each code from random bytes.
- The game never writes a code to the log.
- When a player types a code, the game ignores case, white space and every character outside the alphabet.
- The code of a hosted match is also its Party invitation ID.

## Starting online play

Host Match, Join Match and Quick Match all start with the same online entry ([`OnlineEntry.cs`](../Assets/NetRumble/Core/Online/OnlineEntry.cs)). The entry checks these things, in order:

1. **The connection.** The entry refuses only a device that is surely offline.
2. **The PlayFab sign-in.** A player who has no PlayFab sign-in yet, for example after a start while the device was offline, gets it now. When that sign-in fails, the entry refuses.
3. **The multiplayer privilege.** A denial that the platform can fix opens the system window. A denial that stands refuses the entry with its own words ([`PrivilegeStep.cs`](../Assets/NetRumble/Core/Online/PrivilegeStep.cs)).
4. **The communications privilege.** It never refuses the entry. It only allows or stops chat for this session.
5. **Earlier online work.** While earlier work is still ending, the entry refuses with "The previous session operation is still finishing. Please try again."

The game waits at most 5 minutes for the player to answer a privilege window. Each entry checks the privileges again, so a change in the system's settings counts at once.

**One online session at a time.** The shared cleanup gives out one seat at a time ([`MultiplayerCleanup.cs`](../Assets/NetRumble/Core/Net/MultiplayerCleanup.cs)). Each end of a flow hands its lobby, its network and its open requests to that cleanup, once.

## Host Match

The host creates the lobby and the network, and then it waits for players ([`HostMatchFlow.cs`](../Assets/NetRumble/Core/Online/HostMatchFlow.cs)). The screen says "Creating match", with Cancel.

```text
          Host Match
              │
              ▼
      ┌───────────────┐  creates a public lobby with 4 places and the search properties,
      │ CreatingLobby │  without the code
      └───────┬───────┘
              ▼
      ┌──────────────────┐  creates the Party network with the code as its invitation;
      │ PreparingNetwork │  the local player joins it first
      └───────┬──────────┘
              ▼
      ┌────────────┐  writes the descriptor and the code to the lobby
      │ Publishing │  in one checked update
      └─────┬──────┘
            ▼
      ┌─────────────────┐  the match counts at the next tick,
      │ StartingSession │  so a cancel that comes first wins
      └────────┬────────┘
               ▼
           Hosted ──► the lobby shows the code
```

The whole flow has 45 seconds. A time-out reads "Creating the match timed out. Please try again." A failed attempt offers Practice instead: "… Play a practice match offline instead?"

Why the code is written last: a player can find the lobby only by its code. So no player can find the lobby before its network takes players.

## Join Match

The player types the code, and the game joins the match ([`JoinMatchFlow.cs`](../Assets/NetRumble/Core/Online/JoinMatchFlow.cs)). The code entry is [`JoinCodeScreen.cs`](../Assets/NetRumble/Screens/Online/JoinCodeScreen.cs). A player who last pressed a gamepad button types the code in the system keyboard.

```text
          Join Match (code)
              │  a code that is not 5 characters stops here:
              │  "Join codes are 5 characters long."
              ▼
      ┌──────────────┐  searches by code and game ID; joins the first lobby found
      │ JoiningLobby │──── no lobby ──► "No match found for code {code}."
      └──────┬───────┘
             │ checks the version properties
             ├──── another game or version ──► Incompatible (both versions are shown)
             │ pins the lobby owner as the host
             ▼
      ┌────────────────┐  waits up to 20 s for the descriptor, then joins Party
      │ JoiningNetwork │──── no descriptor ──► NoNetwork
      └──────┬─────────┘
             ▼
      ┌───────────────────┐  the handshake: SubmitIdentity, then JoinAccepted
      │ AwaitingAdmission │──── JoinRefused ──► Refused (the reason is shown)
      └──────┬────────────┘
             ▼
      ┌────────────────────┐  the admission counts at the next tick, once the host is
      │ ConsumingAdmission │  proven: peer 1 is the pinned owner, and the lobby still says so
      └──────┬─────────────┘
             ▼
          Joined ──► the lobby
```

The whole flow has 45 seconds. It can also end with these results:

| End | What the player reads |
|---|---|
| `JoinFailed` | The words for the kind of failure, such as "That match is full." or "That match is full or has already started." |
| `HostChangedBeforeJoin` | "The host changed before you could join the match." |
| `HostLeftBeforeJoin` | "The host left or is no longer available." |
| `TimedOut` | "The join attempt timed out. Please try again." |
| `Offline`, `ServiceFailed`, `NetworkLost` | The words of the connection or the service |
| `Canceled`, `Replaced`, `Retired` | No words: the player canceled, a newer join took its place, or a suspend, a sign-out or a quit ended it |

The screen titles are "Cannot Join" for a refused entry and "Join Failed" for a failed join. An XBOX invitation joins a lobby by its connection string through the same steps. See [platform-services.md](platform-services.md) for invitations.

## The hosted session

After Host Match or Join Match, the players share a session ([`HostedSession.cs`](../Assets/NetRumble/Core/Online/HostedSession.cs)). [`HostAndJoin.cs`](../Assets/NetRumble/Core/Online/HostAndJoin.cs) runs the entry, the opening and the session, one attempt at a time.

| Step | Who | What happens | Time limit |
|---|---|---|---|
| `Lobby` | all | The players choose a colour and a ship, and press Ready. The host shows the code. | none: a wait for people |
| `Locking` | host | The host closes its admission, then locks the lobby. After the lock, it checks the start rule again. | 15 s |
| `LockFailed` | host | "Could Not Start Match", with Try Again and Stay In Lobby. | none: a wait for a person |
| `Playing` | all | The match runs, then each player reads the results. | the loads: 60 s |
| `AwaitingRequestsSettled`, `Unlocking` | host | Back in the lobby, every player is unready. The host waits until no earlier lock can still change the lobby. Then it unlocks the lobby and opens its admission. | 15 s for both |
| `UnlockFailed` | host | "Match Still Closed", with Try Again and Leave Match. | none: a wait for a person |

There is no Start button. The host starts a match as soon as 2 to 4 players are in the network and all of them are ready ([`MatchStart.cs`](../Assets/NetRumble/Core/MatchStart.cs)). Quick Match uses the same start rule and the same start path.

Why the lobby is locked during play: a locked lobby takes no new members. A player who comes late reads "That match has already started. Ask the host for the code again once it ends." or "That match is full or has already started."

**Loading.** Each player sends `SubmitLoaded` once its match is built. The host starts the 5-second countdown when every player has loaded. If some player has not loaded after 60 seconds, the host cancels the match and sends `MatchCanceled`. Every player then reads "Match Canceled".

**A lock that does not answer.** A failure dialog with nothing in flight has no deadline. But if a lock or an unlock does not answer in time while its work can still run, the session ends at once: "The match service did not confirm the change in time." The game cannot prove the state of the lobby then.

The lobby screen ([`LobbyScreen.cs`](../Assets/NetRumble/Screens/Lobby/LobbyScreen.cs)) shows the state:

- "Waiting for players…"
- "Waiting for all players to ready up…"
- "Closing the match to new players…"
- "Match starting in {seconds}…"
- "Reopening the match to new players…"

When a session ends by itself, the play screens close, and "Disconnected" over the main menu gives the reason.

### When the host leaves or changes

The host is the lobby owner. The game pins the owner when the player joins ([`HostAuthority.cs`](../Assets/NetRumble/Core/Online/HostAuthority.cs)). A player trusts peer 1 only while peer 1's authenticated entity is that pinned owner.

- **In the lobby,** an owner change ends the session. A guest reads "The host changed, so you left the match." The host ends with "The match lobby connection was lost."
- **During a match,** an owner change ends nothing. The match goes on over Party while peer 1 is still the pinned host. Each player checks the lobby again when it is back in it.
- **When the host leaves,** a guest reads "The match host left or is no longer available, so the match was closed."
- **When the device is offline for 8 seconds,** the session ends with the reason of the connection.

Why the game does not move the host: the host holds the whole simulation. A new host would have no world to go on from. Closing the match is clear and safe.

The lobby and the Party network are separate. When a [console stops receiving lobby updates](known-issues.md#a-console-can-stop-getting-lobby-updates), the service may change the lobby owner while the same host is still running the match over Party. The game checks lobby ownership again when players return to the lobby.

## The PlayFab Party network

The game sends its messages over a PlayFab Party network. The game's service is [`PlayFabPartyNetworks.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabPartyNetworks.cs). It uses the feature class [`Networking/PartyNetwork.cs`](../Assets/NetRumble/Adapters/PlayFab/Networking/PartyNetwork.cs), and [`Networking/PartyNetworkCalls.cs`](../Assets/NetRumble/Adapters/PlayFab/Networking/PartyNetworkCalls.cs) holds the SDK calls.

### Create, publish and join

```text
Host                                     Lobby                          Player
 │ PrepareHost: create the network         │                               │
 │ (only the lobby owner may)              │                               │
 │ Publish: write party_descriptor ──────► │                               │
 │                                         │ ◄── reads party_descriptor ── │ (waits up to 20 s)
 │ ◄─────────────── joins the network with the same invitation ID ──────── │
 │ the player checks that the host's player is in the network              │
```

- The adapter holds one network at a time. A new network waits while the last one ends.
- Each request returns at once with an ID. The adapter's `Update` does the work over the next frames, and each request gets exactly one answer.
- When Party moves the network to another server, the adapter publishes the new descriptor again.
- All traffic goes through Party's relay. Players never connect to each other directly, so no player sees another player's IP address.

### Peer IDs

[`PartyMatchTransport.cs`](../Assets/NetRumble/Adapters/PlayFab/PartyMatchTransport.cs) turns Party's players into the game's peer IDs:

- The host is always peer 1.
- Every other player gets Party's peer ID plus 2. So the ID is the same on every device, and it is never the host's.
- A guest takes game messages only from the host. It drops the game messages of other guests.
- Each peer's key comes from the entity that Party authenticated, never from a message. A guest knows the key of every other player too, so it can name, mute and report them.

### Deliveries and held messages

- "Reliable" goes as Party's guaranteed and sequential delivery ([`Networking/PartyMessageDelivery.cs`](../Assets/NetRumble/Adapters/PlayFab/Networking/PartyMessageDelivery.cs)). A reliable message that Party refuses removes that player on the host, and ends the match on a guest.
- [`PartyInbox.cs`](../Assets/NetRumble/Adapters/PlayFab/PartyInbox.cs) copies each message into one buffer of a fixed size, with room for eight of the largest messages. A best-effort message uses only the first half of the buffer. A reliable message that finds no room ends the network, so nothing is dropped without a word.

### Network loss

A network ends with one reason ([`ConnectionEnd.cs`](../Assets/NetRumble/Platform/Networking/ConnectionEnd.cs)):

- `ConnectivityLost`: the device was offline for longer than the 8-second grace.
- `Suspended`: the game was suspended.
- `Lost`: Party lost the network, or refused a reliable message.
- `HostLeft`: the host's player left the network.
- `Failed`: any other end of Party.

Every loss ends the session.

## How the PlayFab adapter wraps Party

The PlayFab adapter uses Party's lower-level layer, `PartyCSharpSDK.SDK`, not the `PlayFabMultiplayerManager` component ([`Networking/PartyOwner.cs`](../Assets/NetRumble/Adapters/PlayFab/Networking/PartyOwner.cs)). The game rules never call either one. [PlayFab Party](https://learn.microsoft.com/en-us/xbox/playfab/multiplayer/networking/) on Learn explains Party itself.

Why: the lower-level layer lets the adapter do the XBOX chat jobs itself, as Godot NetRumble and MonoGame NetRumble do, with no hidden objects and no garbage on hot paths. `PartyOwner`:

1. Starts Party for the signed-in player, and creates the local user and its chat control.
2. Selects the voice devices that belong to the player's XBOX user ID.
3. Checks each other player's XBOX user ID claim against the entity that Party authenticated.
4. Reads XBOX privacy for voice and for text separately, with the mute list and the avoid list.
5. Sets Party's chat permissions from those checks. Chat with a player stays off until both checks answer.
6. Cleans Party up when the game is suspended. A restart of the multiplayer services removes the local player and cleans Party up too.

`PartyNetwork` creates or joins one network. It makes its tables and buffers when it is created. After that, a send, a received message, and a player who joins or leaves make no garbage in the adapter's own code.

The network settings are immutable. You build them with `With…` methods ([`Networking/PartyNetworkSettings.cs`](../Assets/NetRumble/Adapters/PlayFab/Networking/PartyNetworkSettings.cs)):

```csharp
var settings = new PartyNetworkSettings().WithMaxPlayers(4);
```

Every build uses these XBOX privacy checks. The adapter's only chat policy is [`Privacy/XboxChatPolicy.cs`](../Assets/NetRumble/Adapters/PlayFab/Privacy/XboxChatPolicy.cs).

## Chat

The game's chat logic is in [`MatchChat.cs`](../Assets/NetRumble/Core/Online/MatchChat.cs). The screens talk only to `MatchChat`. The adapter is [`PlayFabMatchChat.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabMatchChat.cs). It uses the feature class [`Chat/PlayerChat.cs`](../Assets/NetRumble/Adapters/PlayFab/Chat/PlayerChat.cs), and [`Networking/PartyCalls.cs`](../Assets/NetRumble/Adapters/PlayFab/Networking/PartyCalls.cs) holds the SDK calls.

| Part | Where | How it works |
|---|---|---|
| Voice | lobby and match | The microphone starts muted. The voice key (T, or Y on a gamepad) mutes and unmutes it. |
| Typed text | match only | 1 to 100 characters. One send runs at a time, with a 10-second limit. |
| Chat log | match only | 4 rows of plain text ([`ChatLog.cs`](../Assets/NetRumble/Core/Online/ChatLog.cs)). A fifth text drops the oldest row. The log clears at the start and the end of each match. |
| Mute | lobby and match | A player's own mute never lifts what the XBOX rules stop. |
| Captions | match | Party transcribes other players' voices ([Captions](#captions)). |

The lobby is voice only. In a match, the chat key opens "Chat Message" ([`ChatEntryScreen.cs`](../Assets/NetRumble/Screens/Online/ChatEntryScreen.cs)). A player who last pressed a gamepad button types in the system keyboard. The log shows at the bottom right of the match ([`ChatLogView.cs`](../Assets/NetRumble/Screens/Gameplay/ChatLogView.cs)).

### Permissions

Chat follows the XBOX rules:

- Before online play, the entry checks the communications privilege. It never refuses online play. It only allows or stops chat. When the privilege comes back, chat comes back at once.
- The PlayFab adapter checks XBOX privacy for each other player, for voice and for text separately, through Unity's Microsoft Game Development Kit (GDK) package ([`Privacy/GdkXboxPrivacy.cs`](../Assets/NetRumble/Adapters/PlayFab/Privacy/GdkXboxPrivacy.cs), [`Privacy/XboxChatPolicy.cs`](../Assets/NetRumble/Adapters/PlayFab/Privacy/XboxChatPolicy.cs)).
- Each sent and each received text goes through the XBOX text check ([`XboxChatTextCheck.cs`](../Assets/NetRumble/Adapters/PlayFab/XboxChatTextCheck.cs), [`XboxStringVerifier.cs`](../Assets/NetRumble/Adapters/Xbox/XboxStringVerifier.cs)). The check fails closed: only the service's "success" lets a text go.
- The game never writes a text to the log.

Some texts the player can read:

- "That message can't be sent. Please rephrase it."
- "That message couldn't be checked right now. Please try again."
- "Messages must contain between 1 and 100 characters."
- "Text chat is available only in an online match."
- "This profile is not allowed to use voice and text chat."

A failed send shows no raw reason to the player. The reason goes to the log only.

### Checked XBOX user IDs and names

Another player's XBOX user ID is a claim. The PlayFab adapter asks PlayFab which account owns the claimed ID ([`Privacy/IXboxIdOwnerLookup.cs`](../Assets/NetRumble/Adapters/PlayFab/Privacy/IXboxIdOwnerLookup.cs)). The claim holds only when that account is the entity that Party authenticated for the player. Until then, chat with that player stays off.

The screens show a gamertag only for a confirmed XBOX user ID ([`PlayFabPlayerNames.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabPlayerNames.cs), [`XboxProfiles.cs`](../Assets/NetRumble/Adapters/Xbox/XboxProfiles.cs)). Until the gamertag comes, they show "Player {number}". They never show the name that a player claims.

### Microphone marks and player actions

Each roster slot shows the player's microphone mark. A player who talks shows a microphone with sound waves. A muted voice shows a red microphone with a slash.

A press on another player's slot opens [`PlayerActionsScreen.cs`](../Assets/NetRumble/Screens/Online/PlayerActionsScreen.cs): "Mute Player" or "Unmute Player", and "Report Player" and "View Profile" for a player with a confirmed XBOX user ID. Report and View Profile act only on a confirmed ID.

### Captions

Captions show what other players say ([`PlayFabCaptions.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabCaptions.cs), [`CaptionLog.cs`](../Assets/NetRumble/Core/Online/CaptionLog.cs), [`CaptionOverlayView.cs`](../Assets/NetRumble/Screens/Gameplay/CaptionOverlayView.cs)).

- Party transcribes the voices of the other players.
- Each phrase passes the same XBOX text check as a typed text. A phrase that the check refuses, or does not answer, is dropped.
- A phrase comes only from a player in the match whom the local player may hear.
- The game shows at most 6 rows. Each row shows for 6 seconds.
- The option **Voice Chat Transcription** has three values: Platform Default, On and Off. The PlayFab adapter cannot read the platform's speech-to-text setting, so it treats Platform Default as On ([`Chat/CaptionMode.cs`](../Assets/NetRumble/Adapters/PlayFab/Chat/CaptionMode.cs)).
- Captions need the Party accessibility feature in the PlayFab settings asset. See [configuration.md](configuration.md).
- When transcription cannot start, the player reads "Voice chat transcription is not available."

Why captions matter: XBOX players who cannot hear, or who play without sound, still get the voice chat. See [xr-compliance.md](xr-compliance.md).

## Testing multiplayer

The project does not include Unity's Multiplayer Play Mode package. To test with more than one player:

- **Two or more devices:** use a PC or an [authorized Series X|S development kit](console.md) for each player, each with its own XBOX test account in the same sandbox.
- **Practice:** a local match with bots and no network. It needs the XBOX sign-in too. A development build starts the sign-in and then Practice with `--practice` ([`StartupArguments.cs`](../Assets/NetRumble/Startup/StartupArguments.cs)).
- **Shorter matches:** a development build takes `--match-seconds=<n>`, with `n` from 30 to 600. Give each device the same value.

## Time limits

Each online step has a time limit, so the player never waits forever. The values are in [`OnlineTimeBudgets.cs`](../Assets/NetRumble/Core/Types/OnlineTimeBudgets.cs) and [`MatchTiming.cs`](../Assets/NetRumble/Core/Types/MatchTiming.cs).

| Step | Seconds |
|---|---|
| Host Match or Join Match, from the start to the lobby | 45 |
| Wait for the network descriptor | 20 |
| Lobby lock, or unlock | 15 |
| Shared cleanup of a lobby or a network | 15 |
| Offline grace | 8 |
| One chat send | 10 |
| Wait for a privilege window | 300 |
| Wait for every player to load, before "Match Canceled" | 60 |
| Countdown before a match | 5 |
| A match, by default | 600 |

## Learn more

- [matchmaking.md](matchmaking.md): Quick Match.
- [leaderboards.md](leaderboards.md): the GlobalScore leaderboard.
- [platform-services.md](platform-services.md): sign-in, privileges, invitations and presence.
- [playfab.md](playfab.md): the PlayFab adapter, one section for each feature.
- [configuration.md](configuration.md): the PlayFab title and the PlayFab settings asset.
- [troubleshooting.md](troubleshooting.md) and [known-issues.md](known-issues.md).
- [PlayFab Lobby](https://learn.microsoft.com/en-us/xbox/playfab/multiplayer/lobby/) and [PlayFab Party](https://learn.microsoft.com/en-us/xbox/playfab/multiplayer/networking/) on Learn: the services behind online play.
