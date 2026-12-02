# Matchmaking

This page explains Quick Match. Quick Match puts a group of 1 to 4 players into a match of 2 to 4 players. It uses PlayFab matchmaking for the search, PlayFab lobbies for the groups, and a PlayFab Party network for the match.

Read [multiplayer.md](multiplayer.md) first. It explains the lobbies, the Party network, the message protocol and the hosted session that Quick Match builds on.

## At a glance

- **Menu row:** Matchmaking.
- **Group size:** 1 to 4 players in one lobby. Friends join the group by XBOX invitation.
- **Match size:** 2 to 4 players.
- **Queue:** `unitynr_q`, with no rules, no teams and no server allocation.
- **Tickets:** one ticket for each group. The owner creates it, and the other members join it.
- **A full group:** a group of 4 does not search. It starts a private match.
- **Search time:** up to 600 seconds.
- **After a match:** a rematch in the same session, with no new ticket.

## The code

- **The flow:** [`QuickMatchFlow.cs`](../Assets/NetRumble/Core/Matchmaking/QuickMatchFlow.cs), with one `QuickMatchFlow.*.cs` file for each phase ([The rules of the flow](#the-rules-of-the-flow)). [`QuickMatch.cs`](../Assets/NetRumble/Core/Matchmaking/QuickMatch.cs) runs the entry, the flow and its end, one attempt at a time.
- **What the screens show:** [`QuickMatchView.cs`](../Assets/NetRumble/Core/Matchmaking/QuickMatchView.cs).
- **The ends:** [`QuickMatchEnd.cs`](../Assets/NetRumble/Core/Matchmaking/QuickMatchEnd.cs).
- **The group's consent:** [`GroupConsent.cs`](../Assets/NetRumble/Core/Matchmaking/GroupConsent.cs).
- **The search:** [`SearchAttempt.cs`](../Assets/NetRumble/Core/Matchmaking/SearchAttempt.cs) and [`SearchEnvelope.cs`](../Assets/NetRumble/Core/Matchmaking/SearchEnvelope.cs).
- **The private start:** [`PrivateStart.cs`](../Assets/NetRumble/Core/Matchmaking/PrivateStart.cs).
- **The move into a match:** [`ArrangedHandoff.cs`](../Assets/NetRumble/Core/Matchmaking/ArrangedHandoff.cs).
- **The start and the rematches:** [`FirstStart.cs`](../Assets/NetRumble/Core/Matchmaking/FirstStart.cs), [`PlaySession.cs`](../Assets/NetRumble/Core/Matchmaking/PlaySession.cs) and [`RematchRounds.cs`](../Assets/NetRumble/Core/Matchmaking/RematchRounds.cs).
- **The time limits:** [`MatchmakingTuning.cs`](../Assets/NetRumble/Core/Tuning/MatchmakingTuning.cs), with the values in [`TuningLibrary.cs`](../Assets/NetRumble/Core/Tuning/TuningLibrary.cs).
- **The tickets:** [`PlayFabMatchTickets.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabMatchTickets.cs), over the feature class [`Matchmaking/PlayerMatchmaking.cs`](../Assets/NetRumble/Adapters/PlayFab/Matchmaking/PlayerMatchmaking.cs). [`Matchmaking/MatchmakingCalls.cs`](../Assets/NetRumble/Adapters/PlayFab/Matchmaking/MatchmakingCalls.cs) holds the SDK calls.
- **The queue name:** [`OnlinePlay.cs`](../Assets/NetRumble/Startup/OnlinePlay.cs).
- **The screens:** [`QuickMatchScreens.cs`](../Assets/NetRumble/Screens/Online/QuickMatchScreens.cs), [`QuickMatchAttemptScreen.cs`](../Assets/NetRumble/Screens/Online/QuickMatchAttemptScreen.cs), [`QuickMatchSession.cs`](../Assets/NetRumble/Screens/Online/QuickMatchSession.cs) and [`QuickMatchDialogs.cs`](../Assets/NetRumble/Screens/Online/QuickMatchDialogs.cs).

The flow is in Core and talks only to interfaces: `ILobbies`, `IPartyNetworks` and `IMatchTickets`. So the rules of Quick Match never call PlayFab.

## The queue

The game names its queue in one place, [`OnlinePlay.cs`](../Assets/NetRumble/Startup/OnlinePlay.cs). Create the queue in PlayFab Game Manager, under the title's matchmaking queues.

The queue `unitynr_q` has these values:

- `MinMatchSize`: 2
- `MaxMatchSize`: 4
- Rules: none
- Teams: none
- Server allocation: off

Why no rules: the game checks the protocol version through lobby and member properties, not through a queue rule. Every match is a free-for-all.

Why no server allocation: the host's device runs the match over Party. NetRumble has no game servers.

Tickets that arrive a few seconds apart can form two matches of two, because the queue makes a match as soon as two tickets fit.

A test of a match of four can use a second queue, `unitynr_q4`. Its match size is 4 to 4. The game never chooses it.

If the game has no queue, the menu shows "Matchmaking is unavailable: no matchmaking queue is configured."

See [configuration.md](configuration.md) for every title setting.

## Tickets

The game's ticket service, `PlayFabMatchTickets`, uses the feature class [`PlayerMatchmaking.cs`](../Assets/NetRumble/Adapters/PlayFab/Matchmaking/PlayerMatchmaking.cs) in the PlayFab adapter. See [playfab.md](playfab.md).

`PlayerMatchmaking` holds one ticket at a time. PlayFab cancels a player's other tickets when the player starts a new one, so `PlayerMatchmaking` waits until the last ticket is final.

- **1 player:** the player creates one ticket in the queue.
- **2 or 3 players:** the owner creates the ticket, with the other members in `members_to_match_with`. The owner posts the ticket's ID in the group lobby, and each guest joins the ticket by its ID.
- **4 players:** no ticket. The queue refuses a full ticket, so the group starts a private match ([The flow](#the-flow)).

The ticket's time-out is the whole seconds that are left of the search, so every member's ticket ends with the same search.

A **cancel is binding**. When the game cancels, or the search time runs out, the ticket never becomes "matched", even when PlayFab finds a match in the same moment. `PlayerMatchmaking` then asks PlayFab to cancel the ticket and waits for the answer.

- If PlayFab matched the ticket anyway, the ticket ends as "matched after stop". The game does not join that match.
- If PlayFab does not answer within 5 seconds, `PlayerMatchmaking` marks the clean-up as overdue. The shared cleanup then restarts the multiplayer services. That restart runs only while no online session holds a seat.

A sign-out, or a sign-in as another player, cancels the ticket. A suspend ends it too.

## The flow

```text
                     Matchmaking
                          │
                          ▼
                  ┌───────────────┐  the entry checks: connection, PlayFab sign-in,
                  │ Opening group │  multiplayer privilege; then the group lobby,
                  └───────┬───────┘  its Party network and its descriptor (45 s)
                          ▼
                  ┌───────────────┐  friends join by XBOX invitation;
       ┌────────► │   Gathering   │  each player chooses a colour and a ship, and presses Ready
       │          └───────┬───────┘
       │                  │ every member is ready
       │       ┌──────────┴───────────┐
       │       │ 1 to 3 players       │ 4 players
       │       ▼                      ▼
       │ ┌───────────┐         ┌───────────────┐
       │ │ Searching │         │ Private start │  the same lobby turns private
       │ └─────┬─────┘         └───────┬───────┘
       │       │ match found           │
       │ stop  ▼                       │
       ├─ ┌──────────────┐             │
       │  │ Moving into  │  joins the  │
       │  │  the match   │  matched    │
       │  └──────┬───────┘  lobby and  │
       │         │          network    │
       │         ▼                     ▼
       │       ┌─────────────────────────┐
       │       │       First start       │  the host chooses the 2 to 4 players, locks, starts
       │       └────────────┬────────────┘
       │                    ▼
       │          Playing ──► Results ──► Rematch (same session)
       │
       └── a stop restores the group: everyone unready, with the reason
```

The player can leave at any step. The shared cleanup always leaves the lobbies and the networks, and it cancels the ticket.

| Stage | What happens |
|---|---|
| Opening group | The entry checks run: the connection, the PlayFab sign-in and the multiplayer privilege. The game creates a group lobby of 4 places and the group's Party network. The screen says "Checking online permissions", then "Opening the group". It offers no Cancel. |
| Gathering | Members join by invitation and press Ready. A change of the roster clears every Ready and starts a new consent. |
| Searching (1 to 3 players) | The owner freezes the group, creates the ticket, and the guests join it by its ID. The search runs for up to 600 seconds. |
| Private start (4 players) | A full group skips the search. It starts a private match from the same lobby. |
| Moving into the match | The players join the matched lobby, swap from the group's network to the match's network, and wait for their admission. |
| First start | The host commits the admitted 2 to 4 players and starts the match. |
| Rematch | The same players can play again in the same session, with no new ticket. |

Important behavior:

- Any stop is binding: a cancel, the end of the search time, a change of the roster or a service failure. The group goes back to an open, unready gathering.
- If the move fails after a match is found, the Quick Match ends. It does not try to recover part of the way.
- The consent is new for each attempt ([`GroupConsent.cs`](../Assets/NetRumble/Core/Matchmaking/GroupConsent.cs)). So every member must press Ready again after the group changes.
- In Quick Match, a new owner of a lobby ends the Quick Match, except while a match runs. See [The console workarounds](#the-console-workarounds).

## The rules of the flow

`QuickMatchFlow` is one partial class. Each phase has its own file in [`Core/Matchmaking`](../Assets/NetRumble/Core/Matchmaking). The class comment in `QuickMatchFlow.cs` gives the rules for every phase: one end, the deadlines and the threads.

**Owner** (`QuickMatchFlow.Opening.cs`, `QuickMatchFlow.Gathering.cs`).
The owner makes the group lobby, makes the lobby's Party network and publishes the network. Then the group gathers.
Each change of who is in the group starts a new attempt. Every player is unready again, and the owner tells the members.
The owner counts a member's Ready only after the member acknowledged the current attempt.
When the exact admitted group is ready and has consented, its size picks the route, once.
The owner answers each member's request for its state once the member is proven.

**Search** (`QuickMatchFlow.Search.cs`, `QuickMatchFlow.Ticket.cs`).
A group of 1 to 3 freezes with a new attempt number. The owner closes the group to newcomers, tells the members, posts the freeze in the group lobby and locks the lobby.
It waits for each member's acknowledgement within the freeze's time limit.
Then it makes one ticket for the frozen group and publishes the ticket's ID.
Each guest joins that ticket with the time that is left of the search.
The search has one time limit from the ticket's creation, for every member.
While the group is frozen, an unready stops the search.

**Stop** (`QuickMatchFlow.Stop.cs`).
A cancel, a member that leaves or changes, a failure or the end of the search time stops the attempt, once, with its reason.
Before the ticket exists, the owner restores the group at once. With a ticket, the owner first asks the service to cancel it.
The stop is binding: a match that comes after it closes the group, and nobody joins it.
The group stays closed until the service's clean-up of the ticket is done.
Then the owner restores the same lobby: the reason, everyone unready, the unlock.
The restore writes nothing while an earlier request can still change the lobby, so a late lock never lands on the restored gathering.
A restore that is not confirmed waits for the owner to try again or to leave.
Each guest follows each step of the owner's stop within that step's time limit.

**Private start** (`QuickMatchFlow.PrivateStart.cs`, [`PrivateStart.cs`](../Assets/NetRumble/Core/Matchmaking/PrivateStart.cs)).
A full group of four cannot search, so it starts a private match in its own lobby, with no ticket.
The owner freezes the group as for a search. One time limit covers the freeze, the switch and every member's reading of it.
The owner switches the locked lobby to private in one checked update and reads it back.
Each member reads the switch and acknowledges it. Then the owner commits the start.
Before the switch, a stop restores the group as after a stopped search.
From the switch on, a stop waits for the switch's answer, and then the owner undoes the switch.
Only a confirmed undo gives the group its gathering again. Any other answer ends the Quick Match.

**Move into the match** (`QuickMatchFlow.Move.cs`, [`ArrangedHandoff.cs`](../Assets/NetRumble/Core/Matchmaking/ArrangedHandoff.cs)).
The player joins a found match at the next tick, through the matched ticket, within the join's time limit.
Until the join answers, a cancel, a leave or a retire gives the join back.
Then the move has one time limit from the confirmed join. The player posts its marks and leaves the old group's network.
The owner of the match's lobby makes the match's network and publishes it. Each other player joins it and waits for its admission.
Each player keeps its old group lobby, unread, until the Quick Match ends ([The console workarounds](#the-console-workarounds)).

**First start** (`QuickMatchFlow.PlaySession.cs`, [`FirstStart.cs`](../Assets/NetRumble/Core/Matchmaking/FirstStart.cs)).
The host of a matched lobby admits the players who arrive. It chooses the 2 to 4 who are present and done with their old groups. It does not wait for a fourth.
The host of a private match starts with its four.
The host locks the lobby, reads everything again, publishes the choice and commits, within one time limit.
Each other player follows once it reads a choice that names it and its whole group.
A chosen player who is lost before the match runs ends the Quick Match. A player who arrives after the choice is turned away.

**Rounds** (`QuickMatchFlow.PlaySession.cs`, `QuickMatchFlow.PlayInputs.cs`, [`RematchRounds.cs`](../Assets/NetRumble/Core/Matchmaking/RematchRounds.cs)).
After the first match, the session is an ordinary hosted session.
The host opens the next round, and each other player waits for the host's return.
The round takes only invited players. It starts once 2 to 4 current players are ready.
The loss of the host ends the Quick Match. A new owner of the play lobby ends it too, except while a match runs.

**Guest** (`QuickMatchFlow.Guest.cs`, [`OwnerStateFollower.cs`](../Assets/NetRumble/Core/Matchmaking/OwnerStateFollower.cs)).
A guest comes into a group that it already joined, with that group's network.
It follows the owner's state, and it asks for that state when it does not know it.
It takes the owner's messages only while the host of its network is proven to be the owner of the group lobby.
It ends the group when the lobby shows another owner.
When its wait for the owner's state has passed, nothing that comes later syncs it.

## The console workarounds

Two problems of PlayFab lobbies on XBOX consoles shape the flow. Their cause is not known. See [known-issues.md](known-issues.md).

**A lobby leave during the move.** On XBOX consoles, a lobby leave during the move into a match can stop every lobby notification of the player who leaves. The other players then see that player as not connected, and the match does not start. So each player keeps its old group lobby, unread, until the Quick Match ends. Then the shared cleanup leaves it ([`QuickMatchFlow.Move.cs`](../Assets/NetRumble/Core/Matchmaking/QuickMatchFlow.Move.cs)).

**Lost lobby updates during a match.** On XBOX consoles, a member's lobby notifications can stop with no event. When that member owns the lobby, the lobby service makes another member the owner, while the host still runs the match over Party. So a running match ignores a change of the owner. The match plays out while the host of each player's network is still the proven host. Back in the lobby, the owner check counts again ([`QuickMatchFlow.PlayInputs.cs`](../Assets/NetRumble/Core/Matchmaking/QuickMatchFlow.PlayInputs.cs)).

## Lobby and member properties

Quick Match uses `nr_*` lobby and member properties from [`LobbyControls.cs`](../Assets/NetRumble/Core/Matchmaking/LobbyControls.cs).

| Property | Where | What it holds |
|---|---|---|
| `nr_search` | lobby | The group's search: its attempt, its state and its ticket ([`SearchEnvelope.cs`](../Assets/NetRumble/Core/Matchmaking/SearchEnvelope.cs)) |
| `nr_phase` | lobby | The lobby's phase |
| `nr_round` | lobby | The round of a play lobby: 0 for the first match, then one more at each return to the lobby |
| `nr_start_generation`, `nr_start_members` | lobby | The host's choice of players for the first match |
| `nr_play_origin` | lobby | Written only by a private match, to mark it |
| `nr_match_id` | lobby and member | The match ID of a matched lobby, and each member's mark of the match that it joined |
| `nr_session_id` | lobby and member | The session ID of a private match, and the mark of each player who joins a later round |
| `nr_protocol` | member | The member's protocol version |
| `nr_matchmaking_origin` | member | Marks a member that Quick Match brought |
| `nr_handoff_ready` | member | The match ID, once the member is ready for the swap to the match's network |
| `nr_staging_retired` | member | The match ID, once the member is done with its old group |

The flow messages are `FlowPhase`, `FlowAck`, `FlowLeave` and `FlowStateRequest` ([multiplayer.md](multiplayer.md#message-types)).

## Time limits

Every wait has a limit, so a player never waits forever. The values are in [`TuningLibrary.cs`](../Assets/NetRumble/Core/Tuning/TuningLibrary.cs).

| Step | Seconds |
|---|---|
| Open the group | 45 |
| Freeze the group | 15 |
| Restore the group after a stop | 15 |
| A member asks for the group's state again | 15 |
| Wait for the answer to a cancel, before it counts as unanswered | 5 |
| Search | 600 |
| Join the matched lobby | 30 |
| Move into the match, from the join | 90 |
| The owner creates the match's network | 30 |
| Commit the first start | 30 |
| Wait for the host to come back for a rematch | 45 |
| Switch a full group to a private match | 15 |
| One restart pass of the multiplayer services | 15 |

## The screens

The group lobby uses the same lobby screen as Host Match. Its line of players shows the state, for example "Group 2/4 · Match 2-4" while the group gathers, "Group 4/4 · Private match" for a full group, "Starting with 3 players" at the start, and "Players 3/4" in a match.

Some status lines:

- "Waiting for the group to ready up…"
- "The last search ended. Press Ready to search for a match"
- "Waiting for the host to return… You can leave at any time."

After a failed opening, the progress screen says "Cleaning up the match" until the shared cleanup is done.

The dialogs are "Cancel Search", "Cancel Private Match" and "Leave Group". A stopped search shows "Search Ended", and a failed private start shows "Private Match Not Started".

## When Quick Match ends

A Quick Match ends with one result ([`QuickMatchEnd.cs`](../Assets/NetRumble/Core/Matchmaking/QuickMatchEnd.cs)). Some results the player can read:

| Result | What the player reads |
|---|---|
| `EntryTimedOut` | "Opening the group took too long. Please try again." |
| `MatchFull` | "This match is already full. Return to Matchmaking to search again." |
| `MatchLate` | "The other players did not arrive in time." |
| `MatchHostChanged` | "The match host changed before the match began." |
| `MatchOwnerChanged` | "The match host changed, so the match was closed." |
| `LobbyLost` | "The matchmaking lobby connection was lost." |
| `PrivateNotStarted` | "The private match could not be started." |

Other results include `GroupHostLeft`, `GroupHostChanged`, `GroupHostSilent`, `GroupNotRetired`, `MatchAbandoned`, `MatchIncompatible`, `MatchMemberLost`, `CommitTimedOut`, `HostDidNotReturn`, `RematchHostLeft`, `MultiplayerRecovered` and `ServiceFailed`. The player's own leave, and an end by a suspend, a sign-out or a quit, show no words.

If the game cannot start matchmaking, the player sees "Cannot Start Matchmaking" or "Matchmaking Unavailable".

## Testing Quick Match

- You need at least two players, each on its own device with its own XBOX test account in the same sandbox. See [multiplayer.md](multiplayer.md#testing-multiplayer).
- To test a match of four with four devices, start the four searches within a few seconds, or use the development queue `unitynr_q4`. Tickets that arrive later can form two matches of two.
- To test the private start, gather four players in one group by invitation.
- See [troubleshooting.md](troubleshooting.md) when a search never finds a match.

## Learn more

- [multiplayer.md](multiplayer.md): the lobbies, the Party network and the protocol.
- [platform-services.md](platform-services.md): invitations, privileges and presence.
- [configuration.md](configuration.md): the title settings and the queues.
- [known-issues.md](known-issues.md).
