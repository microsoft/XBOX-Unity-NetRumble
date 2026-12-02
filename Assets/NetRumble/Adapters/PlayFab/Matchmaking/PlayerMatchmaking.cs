using NetRumble.Adapters.PlayFab.Lobby;
using NetRumble.Adapters.PlayFab.Multiplayer;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.PlayFab.SignIn;
using Unity.Profiling;

namespace NetRumble.Adapters.PlayFab.Matchmaking
{
    /// <summary>
    /// The matchmaking of the local player: a ticket for one player or for a group of up to four,
    /// a cancel that is binding, the match that PlayFab found, and the join of the match's lobby.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The player must be signed in with <see cref="PlayerSignIn"/>. Each ticket uses the player's PlayFab entity,
    /// and the PlayFab adapter uses only the entity-handle versions of the matchmaking functions.
    /// A ticket for one player needs only a queue. For a group, the group's leader calls <see cref="CreateTicket"/>
    /// with the group's lobby and the other members, and shares the ticket ID from <see cref="CopyTicketId"/>,
    /// for example in a lobby property. Each other member calls <see cref="JoinTicket"/> with that ID.
    /// </para>
    /// <para>
    /// The ticket's operation succeeds when PlayFab finds a match.
    /// Then the ticket is <see cref="MatchTicketState.Matched"/>, and <see cref="JoinMatchLobby"/>
    /// joins the lobby of the match through <see cref="PlayerLobbies"/>, as every matched player does.
    /// </para>
    /// <para>
    /// A cancel is binding. When the game cancels the ticket's operation, or its deadline passes,
    /// the search stops at once, and the ticket never becomes <see cref="MatchTicketState.Matched"/>,
    /// also when PlayFab finds a match in the same moment. The PlayFab adapter cancels the ticket in PlayFab,
    /// and waits for PlayFab's answer for at most <see cref="MatchmakingSettings.CleanupTimeLimit"/>.
    /// When PlayFab matched the ticket anyway, its state becomes <see cref="MatchTicketState.MatchedAfterStop"/>.
    /// When PlayFab does not answer in time, its state becomes <see cref="MatchTicketState.CleanupOverdue"/>,
    /// and <see cref="RestartMultiplayerLibrary"/> restarts only the PlayFab Multiplayer library.
    /// A sign-out, or a sign-in with another entity, ends the search with <see cref="KitErrorCode.Canceled"/>
    /// before the SDK gives the next events, so a result for the old player never reaches the game.
    /// </para>
    /// <para>
    /// A suspend of the game (<see cref="KitRuntime.Suspend"/>) ends the ticket at once,
    /// as an <see cref="ISuspendableSubsystem"/>: a search that runs ends with <see cref="KitErrorCode.Canceled"/>,
    /// and the ticket and a match that waits for the join become <see cref="MatchTicketState.Suspended"/>.
    /// The lobbies then stop the PlayFab Multiplayer library, which reclaims the ticket.
    /// </para>
    /// <para>
    /// One ticket exists at a time, because PlayFab cancels the other tickets of a player when the player starts a
    /// new one. A new ticket replaces a ticket whose state is final. While a ticket searches or cleans up, a new
    /// ticket waits. The ticket and the lobbies share the PlayFab Multiplayer library of <see cref="PlayerLobbies"/>.
    /// The runtime pumps the matchmaking as an <see cref="IKitSubsystem"/>. Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed partial class PlayerMatchmaking : IKitSubsystem, ISuspendableSubsystem
    {
        /// <summary>
        /// The longest ticket ID and match ID that the PlayFab adapter accepts. It is the PlayFab adapter's own limit:
        /// PlayFab gives IDs of 36 characters, and the SDK and the PlayFab reference give no limit.
        /// A buffer of this size always holds the text of <see cref="CopyTicketId"/> and <see cref="CopyMatchId"/>.
        /// </summary>
        public const int MaxIdLength = 128;

        private const string FeatureOffMessage =
            "The PlayFab adapter matchmaking needs KitFeatures.Matchmaking. Turn it on in the settings.";
        private const string StartFailedMessage = "The PlayFab adapter could not start the matchmaking ticket.";
        private const string TicketFailedMessage = "PlayFab ended the matchmaking ticket without a match.";
        private const string CancelFailedMessage =
            "The PlayFab adapter could not cancel the matchmaking ticket at once. "
                + "PlayFab still ends the ticket, and the clean-up has a time limit.";
        private const string LateMatchMessage =
            "PlayFab matched a ticket after its search had stopped. The PlayFab adapter does not keep that match.";
        private const string UnreadableMatchMessage =
            "PlayFab reported a match that the PlayFab adapter could not read, so the search failed.";
        private const string CleanupOverdueMessage =
            "PlayFab has not ended a stopped matchmaking ticket within MatchmakingSettings.CleanupTimeLimit. "
                + "Leave your lobbies, then call PlayerMatchmaking.RestartMultiplayerLibrary.";
        private const string ProcessFailedMessage =
            "The PlayFab SDK threw while it gave the matchmaking events, so the PlayFab adapter stopped the PlayFab "
                + "Multiplayer library. Each ticket and lobby ended. "
                + "The other members see the player lose the connection.";
        private const string RestartMessage =
            "The game restarted the PlayFab Multiplayer library. Each ticket and lobby ended.";
        private const string SuspendMessage = "The game was suspended, so the PlayFab adapter ended the matchmaking "
            + "ticket.";
        private const string TicketStillOpenMessage =
            "PlayFab did not end the matchmaking ticket in time. "
                + "The stop of the PlayFab Multiplayer library at the shutdown of the lobbies removes it.";
        private const string BadTicketIdMessage =
            "PlayFab gave a ticket ID that the PlayFab adapter does not accept, so the game cannot read it.";
        private const string StateChangeRefusedMessage =
            "The PlayFab adapter refused a change of a ticket state. This is a bug. Refused state:";
        private const string SlotNotFreedMessage =
            "The PlayFab adapter could not free the place of a matchmaking ticket. This is a bug.";

        private static readonly ProfilerMarker PumpMarker =
            new ProfilerMarker(KitMarkerNames.Package + "Matchmaking.Pump");

        private readonly PlayerLobbies _lobbies;
        private readonly PlayerSignIn _signIn;
        private readonly MultiplayerLibrary _library;
        private readonly MatchmakingSettings _settings;
        private readonly KitLog _log;
        private readonly IMonotonicClock _clock;
        private readonly OperationTable _operations;

        // One ticket at a time: the allocator of capacity 1 gives each ticket
        // its own generation, so an old handle never matches a new ticket.
        private readonly SlotAllocator _ticketIds;
        private readonly MatchTicket _ticket;
        private readonly MatchTicketRequest _request;

        private ServiceState _state;

        // Creation is the warm-up of the matchmaking: it allocates its tables and
        // the SDK's request objects here. A match keeps at most as many members as
        // a lobby of PlayerLobbies tracks, because the match's lobby holds them all.
        private PlayerMatchmaking(KitRuntime runtime, PlayerLobbies lobbies, MatchmakingSettings settings)
        {
            _lobbies = lobbies;
            _signIn = lobbies.SignIn;
            _library = lobbies.Library;
            _settings = settings;
            _log = runtime.Log;
            _clock = runtime.Clock;
            _operations = new OperationTable(settings.MaxOperations);
            _ticketIds = new SlotAllocator(1);
            _ticket = new MatchTicket(lobbies.MaxLobbyMembers);
            _request = new MatchTicketRequest();
        }

        private enum ServiceState
        {
            Running = 0,
            ShuttingDown = 1,
            ShutDown = 2,
        }

        /// <inheritdoc/>
        /// <remarks>
        /// It becomes true when PlayFab holds no ticket of the player any more. The PlayFab Multiplayer
        /// library calls no managed code from native code, so no callback can reach the PlayFab adapter after that.
        /// </remarks>
        public bool IsShutDown => _state == ServiceState.ShutDown;

        /// <summary>
        /// Creates the matchmaking of the local player, and adds it to the runtime as a subsystem.
        /// </summary>
        /// <param name="runtime">The running runtime.</param>
        /// <param name="lobbies">The lobbies of the local player.
        /// Create them before the matchmaking, so that they shut down after it.</param>
        /// <param name="settings">The number of operation handles and the time limit of the clean-up.</param>
        /// <param name="matchmaking">The matchmaking, or null when the creation failed.</param>
        /// <returns>
        /// Success. <see cref="KitErrorCode.InvalidArgument"/> for a null runtime, lobbies or settings.
        /// <see cref="KitErrorCode.ShutDown"/> after the shutdown of the runtime has begun.
        /// <see cref="KitErrorCode.FeatureUnavailable"/> when the settings turn <see cref="KitFeatures.Matchmaking"/>
        /// off. <see cref="KitErrorCode.AlreadyExists"/> when the lobbies have a matchmaking already.
        /// <see cref="KitErrorCode.PoolFull"/> when the runtime has no room for another subsystem.
        /// </returns>
        /// <remarks>
        /// The matchmaking allocates its tables here, so create it at start-up. It uses the PlayFab
        /// Multiplayer library of the lobbies, so the settings also need <see cref="KitFeatures.Lobby"/>.
        /// </remarks>
        public static KitResult Create(
            KitRuntime runtime,
            PlayerLobbies lobbies,
            MatchmakingSettings settings,
            out PlayerMatchmaking matchmaking)
        {
            matchmaking = null;
            if (runtime is null || lobbies is null || settings is null)
            {
                return KitResult.Failure(KitErrorCode.InvalidArgument);
            }

            if (runtime.State != KitRuntimeState.Running)
            {
                return KitResult.Failure(KitErrorCode.ShutDown);
            }

            if (!runtime.Configuration.IsEnabled(KitFeatures.Matchmaking))
            {
                runtime.Log.Write(LogLevel.Error, FeatureOffMessage);
                return KitResult.Failure(KitErrorCode.FeatureUnavailable);
            }

            if (lobbies.Library.HasMatchmaking)
            {
                return KitResult.Failure(KitErrorCode.AlreadyExists);
            }

            var created = new PlayerMatchmaking(runtime, lobbies, settings);
            KitResult added = runtime.AddSubsystem(created);
            if (added.Failed)
            {
                return added;
            }

            lobbies.Library.AttachMatchmaking(new SdkEvents(created));
            matchmaking = created;
            return KitResult.Success;
        }

        /// <summary>
        /// Gets the state of a ticket.
        /// </summary>
        /// <param name="ticket">The handle of the ticket.</param>
        /// <returns>
        /// The state, or <see cref="MatchTicketState.None"/> when the
        /// handle is not valid or a newer ticket replaced its ticket.
        /// </returns>
        [HotPath]
        public MatchTicketState GetState(MatchTicketHandle ticket) => IsCurrent(ticket)
            ? _ticket.State
            : MatchTicketState.None;

        /// <inheritdoc/>
        /// <remarks>
        /// It ends the operations whose deadline passed, and it ends the ticket of a player who
        /// signed out or signed in again. It cancels in PlayFab each ticket whose search stopped,
        /// lets the SDK give the matchmaking state changes, and marks a stop that PlayFab has not answered in time.
        /// </remarks>
        [HotPath]
        public void Pump(MonotonicTime now)
        {
            if (_state == ServiceState.ShutDown)
            {
                return;
            }

            PumpMarker.Begin();
            try
            {
                _operations.ExpireDeadlines(now);

                // Another subsystem can sign the player out after the pump of the lobbies.
                // The check stops the library before the SDK gives the events of the old player,
                // so the search ends with Canceled, and a match that PlayFab queued for it never reaches the game.
                _lobbies.CheckSignedOut();
                StopEndedSearch(now);
                ProcessLibrary();
                CheckCleanupTime(now);
                if (_state == ServiceState.ShuttingDown)
                {
                    FinishShutdownWhenIdle();
                }
            }
            finally
            {
                PumpMarker.End();
            }
        }

        /// <inheritdoc/>
        /// <remarks>
        /// The search that runs ends with <see cref="KitErrorCode.ShutDown"/>, and the PlayFab adapter
        /// cancels its ticket in PlayFab. The shutdown ends when PlayFab has ended the ticket.
        /// </remarks>
        public void BeginShutdown()
        {
            if (_state != ServiceState.Running)
            {
                return;
            }

            _state = ServiceState.ShuttingDown;
            _operations.Close();
            if (_ticket.IsSearching)
            {
                StopTicket(_clock.Now);
            }

            FinishShutdownWhenIdle();
        }

        /// <inheritdoc/>
        /// <remarks>
        /// The PlayFab adapter stops waiting for PlayFab at once. The lobbies shut down after the matchmaking,
        /// and the stop of the PlayFab Multiplayer library at their shutdown removes a ticket that PlayFab still holds.
        /// The library calls no managed code from native code, so <see cref="IsShutDown"/> is true at once.
        /// </remarks>
        public void ForceShutdown()
        {
            if (_state == ServiceState.ShutDown)
            {
                return;
            }

            if (_state == ServiceState.Running)
            {
                _operations.Close();
            }

            if (_ticket.HoldsSdkTicket)
            {
                _log.Write(LogLevel.Warning, TicketStillOpenMessage);
                EndTicket(MatchTicketState.Ended);
            }

            _state = ServiceState.ShutDown;
        }

        /// <inheritdoc/>
        /// <remarks>
        /// <para>
        /// It does short work at once, calls no PlayFab function and waits for nothing.
        /// The lobbies suspend after the matchmaking, because the game creates them first,
        /// and they stop the PlayFab Multiplayer library. That stop reclaims the ticket in the library.
        /// </para>
        /// <para>
        /// First, a deadline that has passed and a cancel of the game keep their result, as in the pump.
        /// Then the ticket ends once. A search that still runs ends with <see cref="KitErrorCode.Canceled"/>,
        /// and the ticket becomes <see cref="MatchTicketState.Suspended"/>. A ticket whose search had stopped
        /// becomes <see cref="MatchTicketState.Ended"/>, because PlayFab's answer cannot come any more.
        /// A <see cref="MatchTicketState.Matched"/> ticket becomes <see cref="MatchTicketState.Suspended"/>:
        /// its search keeps its success, but its match belongs to the session that the suspend drops,
        /// so the player joins nothing. The stop of the library then finds no ticket to end, so no ticket ends twice.
        /// </para>
        /// </remarks>
        [HotPath]
        public void Suspend()
        {
            if (_state != ServiceState.Running || _ticketIds.Count == 0)
            {
                return;
            }

            _operations.ExpireDeadlines(_clock.Now);
            if (_ticket.IsSearching && _operations.IsRunning(_ticket.Search))
            {
                _ = _operations.Complete(_ticket.Search, KitResult.Failure(KitErrorCode.Canceled));
                EndTicket(MatchTicketState.Suspended);
            }
            else if (_ticket.HoldsSdkTicket)
            {
                // The search had stopped by a cancel or a deadline:
                // in the clean-up, or so recently that no pump has seen it.
                EndTicket(MatchTicketState.Ended);
            }
            else if (_ticket.State == MatchTicketState.Matched)
            {
                EndTicket(MatchTicketState.Suspended);
            }
            else
            {
                return;
            }

            _log.Write(LogLevel.Info, SuspendMessage);
        }

        // Raises the SDK's matchmaking events of this pump. When the SDK throws,
        // it has lost the batch of state changes, and the PlayFab adapter cannot tell how the ticket ended.
        // So it stops the library through the lobbies, which run while the matchmaking runs,
        // because they shut down after it. Every ticket and lobby ends with the SDK's failure.
        [HotPath]
        private void ProcessLibrary()
        {
            KitResult processed = _library.ProcessMatchmakingStateChanges();
            if (processed.Succeeded)
            {
                return;
            }

            _log.Write(LogLevel.Error, ProcessFailedMessage, in processed);
            _ = _lobbies.StopLibrary(processed);
        }

        [HotPath]
        private void CheckCleanupTime(MonotonicTime now)
        {
            if (_ticket.State != MatchTicketState.CleaningUp || now < _ticket.CleanupDeadline)
            {
                return;
            }

            MoveTicket(MatchTicketState.CleanupOverdue);
            _log.Write(LogLevel.Warning, CleanupOverdueMessage);
        }

        // The shutdown ends when PlayFab holds no ticket of the player any more.
        [HotPath]
        private void FinishShutdownWhenIdle()
        {
            if (!_ticket.HoldsSdkTicket)
            {
                _state = ServiceState.ShutDown;
            }
        }
    }
}
