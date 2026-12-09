# Leaderboards

[Documentation index](README.md)

This page explains the leaderboard of NetRumble for Unity. It covers what the game posts, when it posts, what it reads, and the title settings that you need.

## At a glance

- One leaderboard for each XBOX sandbox, for example `GlobalScore_XDKS_1`, with one column, `Score`.
- The sandbox of the device chooses the board of each read and each post.
- It holds each player's best final score from online matches.
- The game posts only after the results of an online match, and only when the new score beats the player's best.
- Practice never posts.
- The screen reads the top 10 rows, best first.
- The game asks PlayFab for the board at most once every 30 seconds.
- The board shows on the **Leaderboards** screen.
- The game uses PlayFab entity leaderboards, not player statistics.

## The code

- **The post at the match results:** [`ScorePostFeed.cs`](../Assets/NetRumble/Screens/Flow/ScorePostFeed.cs).
- **The best-score guard and the post:** [`PlayFabScorePosts.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabScorePosts.cs).
- **The reads of the top 10:** [`PlayFabLeaderboards.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabLeaderboards.cs).
- **The board name of each sandbox:** [`ScoreBoardNames.cs`](../Assets/NetRumble/Adapters/PlayFab/ScoreBoardNames.cs).
- **The checks of the rows' XBOX profiles:** [`RowProfileChecks.cs`](../Assets/NetRumble/Adapters/PlayFab/RowProfileChecks.cs).
- **The feature class of the PlayFab adapter:** [`Leaderboards/PlayerLeaderboards.cs`](../Assets/NetRumble/Adapters/PlayFab/Leaderboards/PlayerLeaderboards.cs). [`Leaderboards/LeaderboardCalls.cs`](../Assets/NetRumble/Adapters/PlayFab/Leaderboards/LeaderboardCalls.cs) holds every SDK call of the feature.
- **The wiring and the stand-ins:** [`GameLeaderboards.cs`](../Assets/NetRumble/Startup/GameLeaderboards.cs).
- **The screen:** [`LeaderboardsScreen.cs`](../Assets/NetRumble/Screens/Records/LeaderboardsScreen.cs).
- **The interfaces:** [`ILeaderboardReader.cs`](../Assets/NetRumble/Platform/Leaderboards/ILeaderboardReader.cs) and [`IScorePoster.cs`](../Assets/NetRumble/Platform/Leaderboards/IScorePoster.cs).

See [playfab.md](playfab.md) for the PlayFab adapter.

The screen and the match code talk only to the interfaces. When the PlayFab adapter does not run, [`GameLeaderboards.cs`](../Assets/NetRumble/Startup/GameLeaderboards.cs) gives stand-ins: [`UnavailableLeaderboardReader.cs`](../Assets/NetRumble/Platform/Leaderboards/UnavailableLeaderboardReader.cs) and [`NoScorePosts.cs`](../Assets/NetRumble/Platform/Leaderboards/NoScorePosts.cs). Then the screen says "This feature is not available in this build." and offers only Back.

## How a player scores

The host keeps the scores ([`MatchDirector.Ships.cs`](../Assets/NetRumble/Core/MatchDirector.Ships.cs)).

- A player gets 1 point when their projectile destroys another player's ship.
- A player loses 1 point when their ship is destroyed in any other way, for example by their own projectile or by an asteroid.
- A score never drops below 0.
- Scores count only while the match runs.

A Deathmatch ends when a player reaches 5 points, or when its 10 minutes run out ([`MatchDirector.WinConditions.cs`](../Assets/NetRumble/Core/MatchDirector.WinConditions.cs), [`TuningLibrary.cs`](../Assets/NetRumble/Core/Tuning/TuningLibrary.cs)).

The final score of the local player is the number that goes to the leaderboard.

## Title settings

Create one leaderboard for each sandbox where the game runs, in [PlayFab Game Manager](https://learn.microsoft.com/en-us/xbox/playfab/live-service-management/gamemanager/quickstart). For example, the unmodified sample needs `GlobalScore_XDKS_1` for development, `GlobalScore_CERT` for certification, and `GlobalScore_RETAIL` for players. Give each board these values. [PlayFab Leaderboards](https://learn.microsoft.com/en-us/xbox/playfab/community/leaderboards/) on Learn explains each setting, and [configuration.md](configuration.md) covers the whole title setup.

| Setting | Value |
|---|---|
| Name | `GlobalScore_` and the sandbox ID ([The board name](#the-board-name)) |
| Kind | Standalone, not fed by a statistic |
| Columns | One column named `Score` |
| Entity type | `title_player_account` |
| Sort order | Descending |
| Reset | Manual |
| Size limit | 1000 rows |

You also need one API setting:

- **Client access to `UpdateLeaderboardEntries`** must be on, under the title's API features. The game posts its own row from the client.
- Without it, PlayFab refuses the post with the error `0x89235472`. The PlayFab adapter reports this as `ClientAccessDenied` ([`Leaderboards/LeaderboardCalls.cs`](../Assets/NetRumble/Adapters/PlayFab/Leaderboards/LeaderboardCalls.cs)).
- The setting "Allow client to post player stats" does not open this call. The game does not need that setting, because it uses no player statistics.

The game makes these PlayFab calls: `GetLeaderboard`, `GetLeaderboardAroundEntity` and `UpdateLeaderboardEntries`.

### The board name

[`ScoreBoardNames.cs`](../Assets/NetRumble/Adapters/PlayFab/ScoreBoardNames.cs) makes the name of the board from the sandbox ID of the device:

- The name starts with `GlobalScore_`.
- The sandbox ID follows. Each character that is not an ASCII letter or digit becomes `_`.
- The name has at most 128 characters.

| Sandbox | Board |
|---|---|
| `XDKS.1` | `GlobalScore_XDKS_1` |
| `CERT` | `GlobalScore_CERT` |
| `CERT.DEBUG` | `GlobalScore_CERT_DEBUG` |
| `RETAIL` | `GlobalScore_RETAIL` |

To see the sandbox ID of a PC, run `XblPCSandbox /get` in a GDK command prompt.

The game reads the sandbox ID once, when the player signs in to PlayFab. If that read fails, the game does not read or post the leaderboard in that session, and the screen shows a failed read.

The game does not read or write a board named `GlobalScore`. If your title has one, the game leaves it as it is.

Why one board for each sandbox: the game checks the XBOX user ID of each row in the sandbox of the device ([XBOX profiles](#xbox-profiles)). [`GetTitlePlayersFromXboxLiveIDs`](https://learn.microsoft.com/en-us/rest/api/playfab/profiles/account-management/get-title-players-from-xbox-live-ids) looks up the IDs in the sandbox of the players' XBOX tokens. So a row that a player posted in another sandbox fails the check, and that row gets no **View Profile**.

## When the game posts

[`ScorePostFeed.cs`](../Assets/NetRumble/Screens/Flow/ScorePostFeed.cs) posts once for each match, when an online match shows its results.

- Only the online flows post. Practice never posts.
- A match that the player never finished loading has no results, so it posts nothing.
- Each device posts only its own player's score. The host does not post for other players.
- A post needs the player's PlayFab sign-in. A post never starts a sign-in.

### The best-score guard

Each board keeps the **last** value that a player posts, even a lower one. So the game guards the best score itself ([`PlayFabScorePosts.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabScorePosts.cs)):

1. A score that is not higher than the best score that the game already knows needs no call. The game does not post it.
2. For any other score, the game reads the player's own row, with one row around it (`GetLeaderboardAroundEntity`). It keeps the greater of that row's score and the known best.
3. A failed read posts nothing. A page that has rows but no row of the player posts nothing too, because it does not prove that the player has no score. A successful empty page means that the player has no row.
4. If the new score is higher, the game posts it (`UpdateLeaderboardEntries`). Before the post, the score becomes the known best.
5. A failed post restores the known best. The game never sends a failed post again.

One guard runs at a time, and a later score waits for it. A change of the player drops the scores that wait.

The read and the post are two calls. So another device of the same player can post between them. The guard is simple on purpose, and it is not atomic across devices.

### Only a sample leaderboard

Players post their own scores, so a player can cheat. Do not use a leaderboard that clients write as a protected competitive board.

## Reading the leaderboard

[`PlayFabLeaderboards.cs`](../Assets/NetRumble/Adapters/PlayFab/PlayFabLeaderboards.cs) reads the top 10 rows of the board of the device's sandbox, best first. One read runs at a time.

### One read every 30 seconds

A read asks PlayFab at most once every 30 seconds. Within that wait, a new request gets the last answer again, with no call. The last answer can also be a failure. A request in a new sign-in session reads at once.

Why: every PlayFab call goes to one host. The XBOX services Trace Analyzer checks how often a title calls one host. More than 30 calls in 300 seconds is yellow, and 300 calls is red. One read costs one PlayFab call and up to 9 checks of XBOX user IDs. With the 30-second wait, the screen makes at most 11 reads, about 110 calls, in 300 seconds. See [xr-compliance.md](xr-compliance.md).

### The sign-in

A read needs the player's PlayFab sign-in. A player who started the game while the device was offline has none yet. So opening the screen counts as an online choice: the game asks for the PlayFab sign-in once.

- If the sign-in fails, the screen shows the same words as every online choice. A player who has no PlayFab account that the game may create reads "Online play is unavailable.", and gets only Back.
- If the device is surely offline, the read fails at once, with no sign-in.

### The rows

- A row without a PlayFab entity is left out. A page with only unusable rows is a failure, not an empty board.
- A row whose display name is empty, or is just the entity ID, gets no name. The screen shows "Unknown".
- The game removes control characters and the spaces at the ends of a name.

### XBOX profiles

For a player who signed in with an XBOX user, the PlayFab adapter writes the player's XBOX user ID into the row's metadata ([`Leaderboards/PlayerLeaderboards.cs`](../Assets/NetRumble/Adapters/PlayFab/Leaderboards/PlayerLeaderboards.cs)). A read gives it back.

Any client can write any text into its own row's metadata. So the XBOX user ID of a row is only a claim. The game checks each claim with the PlayFab adapter's XBOX ID owner lookup, one row at a time ([`RowProfileChecks.cs`](../Assets/NetRumble/Adapters/PlayFab/RowProfileChecks.cs)). The lookup asks PlayFab which account owns the XBOX user ID, in the sandbox of the device. The claim holds only when that account is the row's player. The player's own row needs no check.

A press of a row opens the actions for that player. **View Profile** shows only for a confirmed XBOX user ID. Otherwise the player reads one of these lines:

- "Checking this player's XBOX profile. Try again in a moment."
- "This score has no XBOX profile recorded."
- "This player's XBOX profile could not be confirmed."
- "XBOX profiles are not available here."
- "There is nothing to do for this player."

A row whose metadata holds no XBOX user ID has no profile ([`LeaderboardEntry.cs`](../Assets/NetRumble/Adapters/PlayFab/Leaderboards/LeaderboardEntry.cs)).

## The Leaderboards screen

Open **Leaderboards** from the main menu ([`LeaderboardsScreen.cs`](../Assets/NetRumble/Screens/Records/LeaderboardsScreen.cs)).

- While a read runs: "Loading…"
- Each row: "#{rank}: {player} - Score: {score}"
- A row with no name: "Unknown"
- An empty board: "No leaderboard entries to display."
- A build without leaderboards: "This feature is not available in this build."

The screen reads when it opens and when the player presses **Refresh**. Refresh stays turned off until the game may read again. Back always works, even during a read. A failed read shows the message of its status, and Refresh only when that message offers to try again.

Each row takes the focus, so a controller can move through the list and scroll it.

### The last score submission

The screen also shows the result of the player's last post: "Last score submission:" and one of these lines.

- **Pending:** "Score {score} pending: checking your best score, or posting."
- **Posted:** "Score {score} posted. Refresh in a moment to see it on the board."
- **Not higher:** "Score {score} is not higher than your best score, {best}, so it was not posted."
- **Failed:** "Score {score} could not be posted."

The notice shows nothing until the player's first post.

Why show this: a post happens in the background after the match. The notice tells the player why their new score is, or is not, on the board.

## Match history is separate

The game also keeps a local match history, in the player's save data ([`MatchHistory.cs`](../Assets/NetRumble/Game/Profile/MatchHistory.cs), [`MatchHistoryStore.cs`](../Assets/NetRumble/Game/Profile/MatchHistoryStore.cs)). It keeps the last 50 matches. The **Match History** screen shows it ([`MatchHistoryScreen.cs`](../Assets/NetRumble/Screens/Records/MatchHistoryScreen.cs)). It is not a PlayFab leaderboard.

## SDK note

This sample depends on the copy of the PlayFab SDK in `Packages/microsoft.playfab.sdk`. Do not change it without checking [known-issues.md](known-issues.md) and [sdk-maintenance.md](sdk-maintenance.md).

## Learn more

- [multiplayer.md](multiplayer.md): the online match that produces the score.
- [configuration.md](configuration.md): the PlayFab title and its settings.
- [platform-services.md](platform-services.md): sign-in and XBOX profiles.
- [troubleshooting.md](troubleshooting.md): what to check when posts fail.
- [PlayFab Leaderboards](https://learn.microsoft.com/en-us/xbox/playfab/community/leaderboards/) on Learn: the leaderboard service.
