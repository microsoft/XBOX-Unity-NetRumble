// The one entry point of Quick Match for the signed-in player: it checks the entry and opens a group or comes into one.
// Ported from Godot NetRumble net_manager.gd,
// matchmaking_service.gd and services.gd.
#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using NetRumble.Core.Diagnostics;
using NetRumble.Core.Net;
using NetRumble.Core.Online;
using NetRumble.Core.Tuning;
using NetRumble.Platform;
using NetRumble.Platform.Networking;

namespace NetRumble.Core.Matchmaking
{
    /// <summary>Why Quick Match cannot start now.</summary>
    public enum QuickMatchRefusal : byte
    {
        /// <summary>Nothing stands in the way.</summary>
        None = 0,

        /// <summary>The matchmaking adapter has no queue.</summary>
        QueueMissing = 1,

        /// <summary>The game mode of Quick Match is not a Deathmatch for a full group.</summary>
        ProfileMismatch = 2,

        /// <summary>A Quick Match of this player runs already. Leave its group first.</summary>
        GroupActive = 3,

        /// <summary>Earlier online work still owes cleanup, or a restart of the multiplayer services runs.</summary>
        CleanupPending = 4,

        /// <summary>
        /// Earlier online work needs a restart of the multiplayer services, and the game has no limit
        /// or rule for one. Online play waits until that work ends, or until the game restarts.
        /// </summary>
        CleanupStuck = 5,

        /// <summary>The multiplayer services could not recover, so online play needs a restart of the game.</summary>
        RestartRequired = 6,

        /// <summary>
        /// Another online session holds the seat of the shared cleanup, or runs its entry: Host Match, a
        /// join or an invitation. One online session runs at a time, so it ends first.
        /// </summary>
        SessionActive = 7,
    }

    /// <summary>
    /// What Quick Match needs from the start-up: this build, the game mode of its groups, its sizes
    /// and budgets, whether a queue is configured, the local player's row, the session IDs of private
    /// matches, the diagnostics of the match networks and those of the move into a match.
    /// </summary>
    public sealed class QuickMatchSetup
    {
        private readonly Func<PlayerState> _newLocalPlayer;
        private readonly Func<GroupSessionId> _newSessionId;

        /// <param name="buildId">This build, for the search properties
        /// of the group lobby and the network's handshake.</param>
        /// <param name="gameMode">The game mode of every group and match: a Deathmatch for a full group.</param>
        /// <param name="tuning">The sizes and the time budgets of Quick Match.</param>
        /// <param name="queueConfigured">
        /// True when the matchmaking adapter has a queue. The adapter knows the queue, so the rules of
        /// Quick Match never name it.
        /// </param>
        /// <param name="newLocalPlayer">
        /// Makes a new row of the local player, with its name and the look of its ship, for each new
        /// match network. Each call returns a new row.
        /// </param>
        /// <param name="newSessionId">
        /// Makes a new session ID for each private match of a full group, from 16 random bytes. Each
        /// call returns a new ID. The ID names that private match only, never a match that the
        /// matchmaking service arranged.
        /// </param>
        /// <param name="diagnostics">Where the match networks leave their breadcrumbs.</param>
        /// <param name="moveDiagnostics">Where the move into a match and
        /// its first start tell what they reach, read and decide.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="ArgumentException">The build ID is empty.</exception>
        public QuickMatchSetup(
            BuildId buildId,
            GameModeConfig gameMode,
            MatchmakingTuning tuning,
            bool queueConfigured,
            Func<PlayerState> newLocalPlayer,
            Func<GroupSessionId> newSessionId,
            IMatchDiagnostics diagnostics,
            IQuickMatchDiagnostics moveDiagnostics)
        {
            if (buildId.IsEmpty)
            {
                throw new ArgumentException("Quick Match needs this build's ID.", nameof(buildId));
            }

            BuildId = buildId;
            GameMode = gameMode ?? throw new ArgumentNullException(nameof(gameMode));
            Tuning = tuning ?? throw new ArgumentNullException(nameof(tuning));
            QueueConfigured = queueConfigured;
            _newLocalPlayer = newLocalPlayer ?? throw new ArgumentNullException(nameof(newLocalPlayer));
            _newSessionId = newSessionId ?? throw new ArgumentNullException(nameof(newSessionId));
            Diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
            MoveDiagnostics = moveDiagnostics ?? throw new ArgumentNullException(nameof(moveDiagnostics));
        }

        /// <summary>This build.</summary>
        public BuildId BuildId { get; }

        /// <summary>The game mode of every group and match.</summary>
        public GameModeConfig GameMode { get; }

        /// <summary>The sizes and the time budgets of Quick Match.</summary>
        public MatchmakingTuning Tuning { get; }

        /// <summary>True when the matchmaking adapter has a queue.</summary>
        public bool QueueConfigured { get; }

        /// <summary>Where the match networks leave their breadcrumbs.</summary>
        public IMatchDiagnostics Diagnostics { get; }

        /// <summary>Where the move into a match and its first start tell what they reach, read and decide.</summary>
        public IQuickMatchDiagnostics MoveDiagnostics { get; }

        /// <summary>A new row of the local player, for a new match network.</summary>
        /// <exception cref="InvalidOperationException">The start-up's factory gave no row.</exception>
        internal PlayerState NewLocalPlayer()
            => _newLocalPlayer()
                ?? throw new InvalidOperationException("The start-up gave no row for the local player.");

        /// <summary>A new session ID, for the private match of a full group.</summary>
        internal GroupSessionId NewSessionId() => _newSessionId();
    }

    /// <summary>
    /// What Quick Match uses for every group: the services, the shared cleanup, the clock and the setup.
    /// </summary>
    /// <remarks>The start-up makes one for each signed-in player, and gives it to <see cref="QuickMatch"/>.</remarks>
    public sealed class QuickMatchContext
    {
        /// <param name="services">The lobby, Party network and match ticket services.</param>
        /// <param name="cleanup">The shared cleanup, which says whether earlier
        /// online work stands in the way, and takes each group's leftovers.</param>
        /// <param name="clock">The clock of every deadline.</param>
        /// <param name="setup">The build, the game mode, the budgets and the local player.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public QuickMatchContext(
            MultiplayerServices services,
            MultiplayerCleanup cleanup,
            IMonotonicClock clock,
            QuickMatchSetup setup)
        {
            Services = services ?? throw new ArgumentNullException(nameof(services));
            Cleanup = cleanup ?? throw new ArgumentNullException(nameof(cleanup));
            Clock = clock ?? throw new ArgumentNullException(nameof(clock));
            Setup = setup ?? throw new ArgumentNullException(nameof(setup));
        }

        internal MultiplayerServices Services { get; }

        internal MultiplayerCleanup Cleanup { get; }

        internal IMonotonicClock Clock { get; }

        internal QuickMatchSetup Setup { get; }
    }

    /// <summary>
    /// The record of one Quick Match's end, for the log: the flow, the role, how it began, the phase,
    /// the attempt, the round and why it ended. It holds no words, no ID and no name.
    /// </summary>
    public readonly struct QuickMatchEndRecord
    {
        internal QuickMatchEndRecord(
            int flowId,
            QuickMatchRole role,
            QuickMatchEntry entry,
            GroupFlowPhase phase,
            int attempt,
            int round,
            QuickMatchResult result)
        {
            FlowId = flowId;
            Role = role;
            Entry = entry;
            Phase = phase;
            Attempt = attempt;
            Round = round;
            Result = result;
        }

        /// <summary>The number of the flow on this device.</summary>
        public int FlowId { get; }

        /// <summary>The player's role in the group.</summary>
        public QuickMatchRole Role { get; }

        /// <summary>How the Quick Match began.</summary>
        public QuickMatchEntry Entry { get; }

        /// <summary>The phase in which the Quick Match ended.</summary>
        public GroupFlowPhase Phase { get; }

        /// <summary>The attempt number when the Quick Match ended.</summary>
        public int Attempt { get; }

        /// <summary>The round of the play session when the Quick Match ended, or 0.</summary>
        public int Round { get; }

        /// <summary>Why the Quick Match ended.</summary>
        public QuickMatchResult Result { get; }

        /// <summary>
        /// The log line, in the form of Godot NetRumble's record of a flow's end. No words, no ID and no name.
        /// </summary>
        public override string ToString()
            => "flow_ended flow=" + FlowId.ToString(CultureInfo.InvariantCulture)
                + " role=" + (Role == QuickMatchRole.Owner ? "owner" : "guest")
                + " entry=" + EntryName(Entry)
                + " phase=" + ((int)Phase).ToString(CultureInfo.InvariantCulture)
                + " attempt=" + Attempt.ToString(CultureInfo.InvariantCulture)
                + " round=" + Round.ToString(CultureInfo.InvariantCulture)
                + " reason=" + Result;

#pragma warning disable CS8524 // A value outside the enumeration is not an entry. A missing name still shows as CS8509.
        // Godot NetRumble's names of the entries.
        private static string EntryName(QuickMatchEntry entry) => entry switch
        {
            QuickMatchEntry.StagingOwner => "staging_owner",
            QuickMatchEntry.StagingGuest => "staging_guest",
            QuickMatchEntry.ArrangedRematch => "arranged_rematch",
            QuickMatchEntry.PrivateRematch => "private_rematch",
        };
#pragma warning restore CS8524
    }

    /// <summary>
    /// The record of one Quick Match's beginning, for the log: the flow, the role and how it began. It
    /// holds no words, no ID and no name.
    /// </summary>
    public readonly struct QuickMatchBeginRecord
    {
        internal QuickMatchBeginRecord(int flowId, QuickMatchRole role, QuickMatchEntry entry)
        {
            FlowId = flowId;
            Role = role;
            Entry = entry;
        }

        /// <summary>The number of the flow on this device.</summary>
        public int FlowId { get; }

        /// <summary>The player's role in the group.</summary>
        public QuickMatchRole Role { get; }

        /// <summary>How the Quick Match began: this player's own start, or the entry of an invitation.</summary>
        public QuickMatchEntry Entry { get; }
    }

    /// <summary>How a start of Quick Match ended.</summary>
    /// <remarks>Zero is not an end, so an unset value never reads as one.</remarks>
    public enum QuickMatchStartEnd : byte
    {
        /// <summary>The entry passed, and a group began with this player as its owner.</summary>
        Began = 1,

        /// <summary>
        /// The entry did not pass, and nothing began. <see cref="QuickMatchStartResult.Entry"/> says why,
        /// and its words come from the string table.
        /// </summary>
        EntryRefused = 2,

        /// <summary>
        /// The player canceled or left during the entry. An entry that passed closed its seat, and
        /// nothing began. It shows no message.
        /// </summary>
        Canceled = 3,

        /// <summary>
        /// A suspend, a sign-out, a quit or a change of account ended the entry, and nothing began. It
        /// shows no message, because that event shows its own.
        /// </summary>
        Retired = 4,

        /// <summary>
        /// A newer online session took the start's place, for an invitation. An entry that passed closed
        /// its seat, and nothing began. It shows no message.
        /// </summary>
        Replaced = 5,
    }

    /// <summary>
    /// The one result of a start of Quick Match whose entry ran: how it ended, and the result of its
    /// online entry, for the log and for the words of a refused entry.
    /// </summary>
    public readonly struct QuickMatchStartResult
    {
        internal QuickMatchStartResult(QuickMatchStartEnd end, OnlineEntryResult entry)
        {
            End = end;
            Entry = entry;
        }

        /// <summary>How the start ended.</summary>
        public QuickMatchStartEnd End { get; }

        /// <summary>The result of the start's online entry.</summary>
        public OnlineEntryResult Entry { get; }

        /// <summary>True when a group began.</summary>
        public bool Began => End == QuickMatchStartEnd.Began;

        /// <summary>The result for the log. It holds no words, no ID and no name.</summary>
        public override string ToString() => End + " (" + Entry + ")";
    }


    /// <summary>
    /// The one entry point of Quick Match for the signed-in player. The screens send the player's
    /// choices here, and they read <see cref="View"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Life.</b> The start-up makes one for each signed-in player, and it calls <see cref="Tick"/>
    /// at each fixed step, in every state of the game. A sign-out, a change of account or a suspend
    /// calls <see cref="Retire"/> first. QuickMatch holds no debt: the group's state machine gives
    /// everything that it holds to the shared cleanup at its end.
    /// </para>
    /// <para>
    /// <b>The entry.</b> Before any work, Quick Match needs a queue and the game mode of a full group
    /// (<see cref="Availability"/>), and no Quick Match of this player may run. Then the player's start
    /// runs the online entry that every online session shares (<see cref="OnlineEntry"/>): it checks
    /// the device's connection, the multiplayer and communications privileges, and the earlier online
    /// work of any account, and it opens the session's seat of the shared cleanup. Quick Match acts only
    /// on the end of an entry that it began, because Host Match and the join of an invitation use the
    /// same entry. <see cref="EntryRefusal"/> tells the menu why the entry is refused now; the words
    /// come from the string table.
    /// </para>
    /// <para>
    /// <b>One group at a time.</b> QuickMatch keeps the current group's state machine, and each one
    /// owns a seat of the shared cleanup. It refuses a second group while one runs or while its start's
    /// entry runs. The shared cleanup gives one seat at a time, so Quick Match also waits while Host
    /// Match, a join or an invitation holds a seat or runs the entry.
    /// </para>
    /// <para>
    /// <b>The chat.</b> A group that the player's own start opens begins the chat of its session with
    /// the entry's answer of the communications privilege, before the player joins a network. A group
    /// that an invitation brings has its chat begun by the join of the invitation, which ran the entry.
    /// Quick Match then gives the chat the players of its network, begins and ends the chat of each
    /// match, and ends the chat at the end of the Quick Match.
    /// </para>
    /// <para>
    /// <b>Threads.</b> Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    public sealed class QuickMatch : IOnlineRoster
    {
        private readonly FlowContext _context;
        private readonly MultiplayerCleanup _cleanup;
        private readonly OnlineEntry _entry;
        private readonly MatchChat _chat;
        private readonly List<PlayerKey> _playerKeys = new List<PlayerKey>();
        private QuickMatchFlow? _flow;
        private int _flowCount;

        // True while a start of this player waits for the shared entry that it began,
        // and the first stop that the player asked for meanwhile. The stop counts when the entry ends.
        private bool _entering;
        private QuickMatchStartEnd _stopAsked;

        /// <param name="entry">The online entry that every online session of the signed-in player shares.</param>
        /// <param name="chat">The chat of the signed-in player, which every online session uses.</param>
        /// <param name="context">The services, the shared cleanup, the clock and the setup.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public QuickMatch(OnlineEntry entry, MatchChat chat, QuickMatchContext context)
        {
            _entry = entry ?? throw new ArgumentNullException(nameof(entry));
            _chat = chat ?? throw new ArgumentNullException(nameof(chat));
            if (context is null)
            {
                throw new ArgumentNullException(nameof(context));
            }

            _context = new FlowContext(context.Services, context.Clock, context.Setup);
            _cleanup = context.Cleanup;
            _entry.Ended += OnEntryEnded;
        }

        /// <summary>
        /// Something that the screens show changed: the view, the entry,
        /// or the start or the end of a group. Read <see cref="View"/> again.
        /// </summary>
        public event Action? Changed;

        /// <summary>
        /// A start that <see cref="TryStart"/> began ended: a group began, or why none did. Raised exactly once for
        /// each such start, with the result of its online entry for the log and for the words of a refused entry.
        /// A handler only reads: when the start began, its group begins right after this event.
        /// </summary>
        public event Action<QuickMatchStartResult>? StartEnded;

        /// <summary>
        /// A Quick Match began: its group's state machine starts, by this player's own start or by the entry of an
        /// invitation. Raised once for each Quick Match, before any other event of that Quick Match, with the record of
        /// its beginning for the log. A handler only reads: the group's state machine begins right after this event.
        /// </summary>
        public event Action<QuickMatchBeginRecord>? Began;

        /// <summary>
        /// The current Quick Match ended. Raised once for each Quick Match, with the record of the end for the log.
        /// </summary>
        public event Action<QuickMatchEndRecord>? Ended;

        /// <summary>
        /// An attempt of the current Quick Match ended: a search, or a full group's private start.
        /// Raised exactly once for each attempt, with its result for the log,
        /// and before <see cref="Ended"/> when the Quick Match ends during the attempt.
        /// </summary>
        public event Action<AttemptResult>? AttemptEnded;

        /// <summary>
        /// The current Quick Match committed to a match: its first match, or a later round. The start path starts that
        /// match now, on the network that the start names, and gives the host's director the gate of the first match.
        /// For a Quick Match, start a match only on this event, never on a match state that the network reports:
        /// a player who is not the host follows its host's first start only once it can read the host's choice.
        /// Do not reset the network's rows at the start: the host reset them when it came back to the lobby,
        /// and another player can report that it loaded before the host's own match begins.
        /// </summary>
        public event Action<MatchStart>? MatchCommitted;

        /// <summary>
        /// The players of the network that the current Quick Match reads changed:
        /// the group's, or its play session's. The screens read <see cref="Network"/> again.
        /// </summary>
        public event Action? RosterChanged;

        /// <summary>What the screens show now, or null while no Quick Match runs.</summary>
        public QuickMatchView? View => _flow?.View;

        /// <summary>The rules of the matches of Quick Match: the game mode of the setup.</summary>
        public GameModeConfig Rules => _context.Setup.GameMode;

        /// <summary>The sizes and the time budgets of Quick Match, from the setup.</summary>
        public MatchmakingTuning Tuning => _context.Setup.Tuning;

        /// <summary>
        /// The match network that the current Quick Match reads now: the group's, or its play session's.
        /// Its roster is the lobby's. Null while no Quick Match runs, and before the group's network opened.
        /// </summary>
        public IMatchNetwork? Network => _flow?.Network;

        /// <summary>
        /// True while a start of this player waits for its online entry. A screen shows that the game checks the entry.
        /// </summary>
        public bool IsEntering => _entering;

        /// <summary>
        /// True while a start's entry runs or a Quick Match runs. A second start is refused meanwhile.
        /// </summary>
        public bool HasOnlineSession => _entering || _flow is not null;

        /// <summary>
        /// True while a group's state machine runs: from the opening of its group,
        /// or the entry of an invitation, to the end of the Quick Match. A suspend that retires
        /// Quick Match then leaves its group or its match, so the player hears why after the resume,
        /// as Godot counts a live flow. A start's entry holds no group yet, so it leaves nothing.
        /// </summary>
        public bool HasLiveFlow => _flow is not null;

        /// <summary>
        /// Whether this build can run Quick Match at all: <see cref="QuickMatchRefusal.QueueMissing"/>
        /// when the matchmaking adapter has no queue, <see cref="QuickMatchRefusal.ProfileMismatch"/>
        /// when the game mode of Quick Match is not a Deathmatch for a full group,
        /// else <see cref="QuickMatchRefusal.None"/>. It gives no other value.
        /// </summary>
        /// <remarks>
        /// It reads only the setup, never the seat, the shared cleanup, an entry or a group.
        /// So it starts nothing, allocates nothing, and gives the same answer for the life of this object.
        /// The join of an invitation reads it once the rule for invitations names a Quick Match destination,
        /// before the join posts its member properties or joins a network: <see cref="EntryRefusal"/>
        /// cannot serve there, because it also counts the seat, which that join holds then.
        /// </remarks>
        public QuickMatchRefusal Availability => Unavailability();

        /// <summary>
        /// Why Quick Match cannot start now, or <see cref="QuickMatchRefusal.None"/>. Read it again when
        /// the shared cleanup reports a change (<see cref="MultiplayerCleanup.ReadinessChanged"/>), and
        /// when an online entry ends.
        /// </summary>
        public QuickMatchRefusal EntryRefusal
        {
            get
            {
                var refusal = Availability;
                if (refusal != QuickMatchRefusal.None)
                {
                    return refusal;
                }

                if (HasOnlineSession)
                {
                    return QuickMatchRefusal.GroupActive;
                }

                return _entry.IsRunning ? QuickMatchRefusal.SessionActive : SeatRefusal();
            }
        }

        /// <summary>
        /// The player chose Quick Match: checks the entry and, when nothing stands in the way, begins the
        /// shared online entry, which checks the device's connection, the privileges and the earlier
        /// online work, and opens the seat. Returns false with the refusal, and starts nothing, when this
        /// build cannot run Quick Match, when a Quick Match of this player runs, or while another entry
        /// runs. Otherwise the start ends once, with <see cref="StartEnded"/>: an entry that passes opens
        /// a group with this player as its owner.
        /// </summary>
        public bool TryStart(out QuickMatchRefusal refusal)
        {
            refusal = Availability;
            if (refusal == QuickMatchRefusal.None && HasOnlineSession)
            {
                refusal = QuickMatchRefusal.GroupActive;
            }

            if (refusal == QuickMatchRefusal.None && !_entry.TryBegin())
            {
                refusal = QuickMatchRefusal.SessionActive;
            }

            if (refusal != QuickMatchRefusal.None)
            {
                return false;
            }

            _entering = true;
            _stopAsked = default;
            Changed?.Invoke();
            return true;
        }

        /// <summary>
        /// The player comes into a friend's group by an invitation. The join of the invitation already
        /// opened <paramref name="seat"/> through the online entry, began the chat of the session,
        /// joined <paramref name="groupLobby"/> after <see cref="InviteDestinations"/> accepted it as a
        /// group, and joined its network, whose host admitted the player. On true, the group's state
        /// machine owns all three, and Quick Match keeps the chat. On false, with the refusal, the caller
        /// keeps them and gives them to the shared cleanup.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="seat"/>
        /// or <paramref name="network"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// The seat is closed, the lobby is <see cref="LobbyHandle.None"/>, or the network is this
        /// player's own, or it has not admitted the player.
        /// </exception>
        public bool TryEnterGroup(
            OnlineSeat seat,
            LobbyHandle groupLobby,
            PartyMatchNetwork network,
            out QuickMatchRefusal refusal)
        {
            if (seat is null)
            {
                throw new ArgumentNullException(nameof(seat));
            }

            if (network is null)
            {
                throw new ArgumentNullException(nameof(network));
            }

            if (!seat.IsOpen || groupLobby.IsNone || network.IsHost || !network.IsAdmitted)
            {
                throw new ArgumentException(
                    "A guest comes into a group with an open seat, the group lobby, and a network whose host admitted "
                        + "it.",
                    nameof(network));
            }

            refusal = Availability;
            if (refusal == QuickMatchRefusal.None && HasOnlineSession)
            {
                refusal = QuickMatchRefusal.GroupActive;
            }

            if (refusal != QuickMatchRefusal.None)
            {
                return false;
            }

            Adopt(QuickMatchRole.Guest, QuickMatchEntry.StagingGuest, seat).BeginAsGuest(groupLobby, network);
            return true;
        }

        /// <summary>
        /// The player comes into a later round of a play session by an invitation.
        /// The join of the invitation already opened <paramref name="seat"/> through the online entry,
        /// began the chat of the session, joined <paramref name="lobby"/> after <see cref="InviteDestinations"/>
        /// confirmed it as <paramref name="destination"/>, a later round of a matched lobby
        /// or of a private match, and joined its network, whose host admitted the player.
        /// On true, the Quick Match owns all three, keeps the chat, and the player waits for the round's start.
        /// On false, with the refusal, the caller keeps them and gives them to the shared cleanup.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="seat"/>
        /// or <paramref name="network"/> is null.</exception>
        /// <exception cref="ArgumentException">
        /// The seat is closed, the lobby is <see cref="LobbyHandle.None"/>, the network is this player's own or has not
        /// admitted the player, or the destination is not a later round.
        /// </exception>
        public bool TryEnterRematch(
            OnlineSeat seat,
            LobbyHandle lobby,
            PartyMatchNetwork network,
            InviteDestination destination,
            out QuickMatchRefusal refusal)
        {
            if (seat is null)
            {
                throw new ArgumentNullException(nameof(seat));
            }

            if (network is null)
            {
                throw new ArgumentNullException(nameof(network));
            }

            var entry = destination.Kind switch
            {
                InviteDestinationKind.ArrangedRematch => QuickMatchEntry.ArrangedRematch,
                InviteDestinationKind.PrivateRematch => QuickMatchEntry.PrivateRematch,
                _ => default,
            };

            if (!seat.IsOpen
                || lobby.IsNone
                || network.IsHost
                || !network.IsAdmitted
                || !destination.IsAccepted
                || entry == default)
            {
                throw new ArgumentException(
                    "An invited player comes into a later round with an open seat, the round's lobby, "
                        + "and a network whose host admitted it.",
                    nameof(destination));
            }

            refusal = Availability;
            if (refusal == QuickMatchRefusal.None && HasOnlineSession)
            {
                refusal = QuickMatchRefusal.GroupActive;
            }

            if (refusal != QuickMatchRefusal.None)
            {
                return false;
            }

            Adopt(QuickMatchRole.Guest, entry, seat).BeginAsRematchGuest(lobby, network, destination);
            return true;
        }

        /// <summary>
        /// The player pressed Ready, or took it back. Changes nothing while the player may not change it.
        /// </summary>
        public void SetReady(bool ready) => _flow?.SetReady(ready);

        /// <summary>
        /// The player chose the look of the ship. Changes nothing while the player may not change it.
        /// </summary>
        public void SetAppearance(int colorId, int styleId) => _flow?.SetAppearance(colorId, styleId);

        /// <summary>A screen showed the reason of <paramref name="attempt"/>, so no screen shows it again.</summary>
        public void MarkReasonPresented(int attempt) => _flow?.MarkReasonPresented(attempt);

        /// <summary>
        /// The player leaves the group. The Quick Match ends with no message. During the start's entry, it
        /// counts when the entry ends, as a cancel does.
        /// </summary>
        public void Leave()
        {
            if (_entering)
            {
                AskStop(QuickMatchStartEnd.Canceled);
                return;
            }

            _flow?.Leave();
        }

        /// <summary>
        /// The group's owner cancels: a search stops, and the group gathers again once the service
        /// answers; a private start that has not asked for its switch stops, and the group gathers
        /// again; a found match whose join has not started or has not answered yet ends the group, the
        /// join is given back, and nobody of this player joins it. Changes nothing while the player may
        /// not cancel (<see cref="QuickMatchView.IsCancellable"/>). During the start's entry, the cancel
        /// counts when the entry ends: an entry that passes then closes its seat and opens no group.
        /// </summary>
        public void Cancel()
        {
            if (_entering)
            {
                AskStop(QuickMatchStartEnd.Canceled);
                return;
            }

            _flow?.Cancel();
        }

        /// <summary>
        /// A newer online session takes this Quick Match's place, for an invitation: the Quick Match ends
        /// with no message (<see cref="QuickMatchEnd.Replaced"/>), as <see cref="Leave"/> ends it, and starts
        /// no work of a service. During the start's entry, it counts when the entry ends, as a cancel does.
        /// Call it first, then start the newer session only once the shared cleanup is clear.
        /// </summary>
        public void Replace()
        {
            if (_entering)
            {
                AskStop(QuickMatchStartEnd.Replaced);
                return;
            }

            _flow?.Replace();
        }

        /// <summary>
        /// The group's owner tries the restore of the group again, after it was not confirmed
        /// (<see cref="QuickMatchView.RestoreFailed"/>). The owner's wait for a retry or a leave has no
        /// deadline: nothing is in flight, so it is a wait for a person, as in Godot.
        /// </summary>
        public void RetryRestore() => _flow?.RetryRestore();

        /// <summary>
        /// The player is back in the lobby after a match of the play session: the chat of the match ends.
        /// The host opens the next round; another player waits for the host's return,
        /// at most 45 seconds, and may leave meanwhile. Changes nothing outside a match.
        /// </summary>
        public void ReturnToLobby()
        {
            if (_flow is { Phase: GroupFlowPhase.Gameplay } flow)
            {
                _chat.EndMatch();
                flow.ReturnToLobby();
            }
        }

        /// <summary>
        /// A sign-out, a change of account or a suspend. The Quick Match ends with no message, because
        /// that event shows its own, and so does a start's entry. Starts no work of a service, so the
        /// event's own callback can call it.
        /// </summary>
        public void Retire()
        {
            if (_entering)
            {
                AskStop(QuickMatchStartEnd.Retired);
                _entry.Retire();
                return;
            }

            _flow?.Retire();
        }

        /// <summary>
        /// Checks the deadlines of the current group. Call it once at each fixed step. Allocates nothing.
        /// </summary>
        public void Tick() => _flow?.Tick();

        /// <summary>
        /// Gets the key of the player of <paramref name="peerId"/> in the network that the current Quick Match reads,
        /// for the chat and for the player's confirmed name. False while no Quick Match runs, and while the
        /// network does not know the key yet. The key names a player: never write it to a log. Allocates nothing.
        /// </summary>
        public bool TryGetPlayerKey(int peerId, out PlayerKey key)
        {
            if (_flow is { } flow)
            {
                return flow.TryGetPlayerKey(peerId, out key);
            }

            key = PlayerKey.None;
            return false;
        }

        /// <summary>
        /// Fills <paramref name="lobbies"/> with the lobbies that the Quick Match holds now: the group's, the found
        /// match's while the group moves into it, and the play session's. Empty while no Quick Match runs. The
        /// start-up compares them with an invitation: an invitation to one of them changes nothing. Allocates nothing.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="lobbies"/> is null.</exception>
        public void CollectHeldLobbies(List<LobbyHandle> lobbies)
        {
            if (lobbies is null)
            {
                throw new ArgumentNullException(nameof(lobbies));
            }

            if (_flow is { } flow)
            {
                flow.CollectHeldLobbies(lobbies);
            }
            else
            {
                lobbies.Clear();
            }
        }

        // Why this build cannot run Quick Match: no queue, or a game mode that does not fit a full group.
        private QuickMatchRefusal Unavailability()
        {
            var setup = _context.Setup;
            if (!setup.QueueConfigured)
            {
                return QuickMatchRefusal.QueueMissing;
            }

            return setup.GameMode.ModeType == GameModeType.Deathmatch
                && setup.GameMode.PlayerCount == setup.Tuning.Capacity
                ? QuickMatchRefusal.None
                : QuickMatchRefusal.ProfileMismatch;
        }

        // A value outside the enumeration is not a readiness. A missing arm still shows as CS8509.
#pragma warning disable CS8524
        private static QuickMatchRefusal RefusalFor(CleanupReadiness readiness) => readiness switch
        {
            CleanupReadiness.Clear => QuickMatchRefusal.None,
            CleanupReadiness.Pending => QuickMatchRefusal.CleanupPending,
            CleanupReadiness.RecoveryLimitMissing => QuickMatchRefusal.CleanupStuck,
            CleanupReadiness.RestartRequired => QuickMatchRefusal.RestartRequired,
        };
#pragma warning restore CS8524

        // Why the shared cleanup gives no seat now.
        // Another session that holds the seat is the nearer reason, so it comes first.
        private QuickMatchRefusal SeatRefusal()
            => _cleanup.HasOpenSeat ? QuickMatchRefusal.SessionActive : RefusalFor(_cleanup.Readiness);

        // The entry is shared with Host Match and the join of an invitation,
        // so only the end of this start's entry counts here.
        private void OnEntryEnded(OnlineEntryResult result)
        {
            if (!_entering)
            {
                return;
            }

            _entering = false;
            if (!result.Passed)
            {
                EndStart(
                    result.End == OnlineEntryEnd.Retired ? QuickMatchStartEnd.Retired : QuickMatchStartEnd.EntryRefused,
                    result);
                return;
            }

            // The seat is this start's from here. A stop that the player
            // asked for during the entry closes it, and no group begins.
            var seat = result.Seat!;
            if (_stopAsked != default)
            {
                seat.Close(new SessionHandOver());
                EndStart(_stopAsked, result);
                return;
            }

            // The start's one result comes first. Then the group begins, and its chat opens before it joins a network.
            StartEnded?.Invoke(new QuickMatchStartResult(QuickMatchStartEnd.Began, result));
            _chat.BeginSession(result.Communications.Check);
            Adopt(QuickMatchRole.Owner, QuickMatchEntry.StagingOwner, seat).BeginAsOwner();
        }

        // A start that opens no group: its one result, and the screens read the entry's end.
        private void EndStart(QuickMatchStartEnd end, OnlineEntryResult entry)
        {
            StartEnded?.Invoke(new QuickMatchStartResult(end, entry));
            Changed?.Invoke();
        }

        // A cancel, a leave, a replacement or a retire during the entry. The first one counts.
        private void AskStop(QuickMatchStartEnd end)
        {
            if (_stopAsked == default)
            {
                _stopAsked = end;
            }
        }

        private QuickMatchFlow Adopt(QuickMatchRole role, QuickMatchEntry entry, OnlineSeat seat)
        {
            _flowCount++;
            var flow = new QuickMatchFlow(_flowCount, role, entry, _context, seat);
            flow.Changed += OnFlowChanged;
            flow.AttemptEnded += OnAttemptEnded;
            flow.MatchCommitted += OnMatchCommitted;
            flow.RosterChanged += OnRosterChanged;
            flow.Ended += OnFlowEnded;
            _flow = flow;
            Began?.Invoke(new QuickMatchBeginRecord(flow.Id, role, entry));
            return flow;
        }

        private void OnFlowChanged() => Changed?.Invoke();

        private void OnAttemptEnded(AttemptResult result) => AttemptEnded?.Invoke(result);

        // Each match begins the chat of the match, with the players of its network.
        private void OnMatchCommitted(MatchStart start)
        {
            _chat.BeginMatch();
            OnRosterChanged();
            MatchCommitted?.Invoke(start);
        }

        // The chat may show the texts of the current network's players only. The screens read the roster again.
        private void OnRosterChanged()
        {
            if (_flow is { } flow)
            {
                flow.CollectPlayerKeys(_playerKeys);
                _chat.SetRoster(_playerKeys);
            }

            RosterChanged?.Invoke();
        }

        private void OnFlowEnded(QuickMatchEndRecord record)
        {
            var flow = _flow;
            if (flow is not null)
            {
                flow.Changed -= OnFlowChanged;
                flow.AttemptEnded -= OnAttemptEnded;
                flow.MatchCommitted -= OnMatchCommitted;
                flow.RosterChanged -= OnRosterChanged;
                flow.Ended -= OnFlowEnded;
                _flow = null;
            }

            if (record.Result.End == QuickMatchEnd.Retired)
            {
                _chat.Retire();
            }
            else
            {
                _chat.EndSession();
            }

            Ended?.Invoke(record);
            Changed?.Invoke();
        }
    }
}
