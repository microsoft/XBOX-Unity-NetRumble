// The multiplayer side of the PlayFab adapter for the game: its subsystems, NetRumble's adapters over them, and their
// restart.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab.Chat;
using NetRumble.Adapters.PlayFab.Lobby;
using NetRumble.Adapters.PlayFab.Matchmaking;
using NetRumble.Adapters.PlayFab.Networking;
using NetRumble.Adapters.PlayFab.Runtime;
using NetRumble.Adapters.PlayFab.SignIn;
using NetRumble.Adapters.Xbox;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Matchmaking;
using NetRumble.Platform.Networking;
using IMonotonicClock = NetRumble.Platform.IMonotonicClock;

namespace NetRumble.Adapters.PlayFab
{
    /// <summary>
    /// The settings of the PlayFab adapter's matchmaking, which the start-up gives from NetRumble's own values.
    /// </summary>
    public sealed class PlayFabMatchmakingSettings
    {
        /// <param name="queueName">
        /// The title's matchmaking queue. The PlayFab adapter checks its form when a ticket starts:
        /// 1 to 64 letters, digits, underscores and hyphens, the first a letter or a digit.
        /// The queue names a setting of the title, so never write it to a log.
        /// </param>
        /// <param name="cleanupTimeLimit">How long PlayFab gets to end a ticket whose search stopped.</param>
        /// <exception cref="ArgumentException">The queue name is null or empty.</exception>
        /// <exception cref="ArgumentOutOfRangeException">The time limit is not positive.</exception>
        public PlayFabMatchmakingSettings(string queueName, TimeSpan cleanupTimeLimit)
        {
            QueueName = string.IsNullOrEmpty(queueName)
                ? throw new ArgumentException("A ticket goes into a queue.", nameof(queueName))
                : queueName;
            CleanupTimeLimit = cleanupTimeLimit > TimeSpan.Zero
                ? cleanupTimeLimit
                : throw new ArgumentOutOfRangeException(
                    nameof(cleanupTimeLimit),
                    cleanupTimeLimit,
                    "The limit is positive.");
        }

        /// <summary>The title's matchmaking queue. Never write it to a log.</summary>
        public string QueueName { get; }

        /// <summary>
        /// How long PlayFab gets to end a ticket whose search stopped. Then the PlayFab adapter marks the clean-up as
        /// overdue.
        /// </summary>
        public TimeSpan CleanupTimeLimit { get; }
    }

    /// <summary>
    /// The settings of the multiplayer side of the PlayFab adapter, which the start-up gives from NetRumble's own
    /// values.
    /// </summary>
    public sealed class PlayFabMultiplayerSettings
    {
        /// <param name="maxPlayers">The players of the largest match, the local player included.</param>
        /// <param name="offlineGracePeriod">How long the device may stay surely
        /// offline before the PlayFab adapter ends an established network.</param>
        /// <param name="descriptorWait">How long a guest's join of a
        /// network waits for the host's descriptor in the lobby.</param>
        /// <param name="maxChatTextLength">The longest typed text, in characters.</param>
        /// <param name="chatSendTimeLimit">The time limit of one text check of a send.</param>
        /// <param name="leavesTimeLimit">How long the online exit waits
        /// for the leaves before it removes the player from Party.</param>
        /// <param name="lobbyKeys">The property keys that each lobby view holds.</param>
        /// <param name="matchmaking">The queue and the clean-up's time limit of the match tickets.</param>
        /// <param name="captions">The bound of the phrases that wait
        /// for their text check, and the time limit of a check.</param>
        /// <exception cref="ArgumentNullException">The keys,
        /// the matchmaking settings or the caption settings are null.</exception>
        /// <exception cref="ArgumentOutOfRangeException">A count or a time is not positive.</exception>
        public PlayFabMultiplayerSettings(
            int maxPlayers,
            TimeSpan offlineGracePeriod,
            TimeSpan descriptorWait,
            int maxChatTextLength,
            TimeSpan chatSendTimeLimit,
            TimeSpan leavesTimeLimit,
            LobbyKeys lobbyKeys,
            PlayFabMatchmakingSettings matchmaking,
            PlayFabCaptionSettings captions)
        {
            MaxPlayers = maxPlayers > 0
                ? maxPlayers
                : throw new ArgumentOutOfRangeException(nameof(maxPlayers), maxPlayers, "A match has players.");
            OfflineGracePeriod = offlineGracePeriod > TimeSpan.Zero
                ? offlineGracePeriod
                : throw new ArgumentOutOfRangeException(
                    nameof(offlineGracePeriod),
                    offlineGracePeriod,
                    "The grace is positive.");
            DescriptorWait = descriptorWait > TimeSpan.Zero
                ? descriptorWait
                : throw new ArgumentOutOfRangeException(
                    nameof(descriptorWait),
                    descriptorWait,
                    "The wait is positive.");
            MaxChatTextLength = maxChatTextLength > 0
                ? maxChatTextLength
                : throw new ArgumentOutOfRangeException(
                    nameof(maxChatTextLength),
                    maxChatTextLength,
                    "A text has characters.");
            ChatSendTimeLimit = chatSendTimeLimit > TimeSpan.Zero
                ? chatSendTimeLimit
                : throw new ArgumentOutOfRangeException(
                    nameof(chatSendTimeLimit),
                    chatSendTimeLimit,
                    "The limit is positive.");
            LeavesTimeLimit = leavesTimeLimit > TimeSpan.Zero
                ? leavesTimeLimit
                : throw new ArgumentOutOfRangeException(
                    nameof(leavesTimeLimit),
                    leavesTimeLimit,
                    "The limit is positive.");
            LobbyKeys = lobbyKeys ?? throw new ArgumentNullException(nameof(lobbyKeys));
            Matchmaking = matchmaking ?? throw new ArgumentNullException(nameof(matchmaking));
            Captions = captions ?? throw new ArgumentNullException(nameof(captions));
        }

        /// <summary>The players of the largest match, the local player included.</summary>
        public int MaxPlayers { get; }

        /// <summary>
        /// How long the device may stay surely offline before the PlayFab adapter ends an established network.
        /// </summary>
        public TimeSpan OfflineGracePeriod { get; }

        /// <summary>
        /// How long a guest's join of a network waits for the host's
        /// descriptor in the lobby, inside the join's deadline.
        /// </summary>
        public TimeSpan DescriptorWait { get; }

        /// <summary>The longest typed text, in characters.</summary>
        public int MaxChatTextLength { get; }

        /// <summary>The time limit of one text check of a send.</summary>
        public TimeSpan ChatSendTimeLimit { get; }

        /// <summary>How long the online exit waits for the leaves before it removes the player from Party.</summary>
        public TimeSpan LeavesTimeLimit { get; }

        /// <summary>The property keys that each lobby view holds.</summary>
        public LobbyKeys LobbyKeys { get; }

        /// <summary>The queue and the clean-up's time limit of the match tickets.</summary>
        public PlayFabMatchmakingSettings Matchmaking { get; }

        /// <summary>The bound of the phrases that wait for their text check, and the time limit of a check.</summary>
        public PlayFabCaptionSettings Captions { get; }
    }

    /// <summary>
    /// How the start of the multiplayer side went, with the codes of the PlayFab adapter call that failed.
    /// </summary>
    public readonly struct PlayFabMultiplayerStart
    {
        internal PlayFabMultiplayerStart(PlatformResult result, int code, string? kitError)
        {
            Result = result;
            Code = code;
            KitError = kitError;
        }

        /// <summary>Ok when the multiplayer side runs.</summary>
        public PlatformResult Result { get; }

        /// <summary>The HRESULT of the PlayFab adapter call that failed, or 0.</summary>
        public int Code { get; }

        /// <summary>The name of the PlayFab adapter's error code of the call that failed, or null.</summary>
        public string? KitError { get; }
    }

    /// <summary>How the Party part of an online exit ended. It holds counts and facts only, never a player.</summary>
    public readonly struct PartyExitEnd
    {
        internal PartyExitEnd(bool leavesEnded, bool lobbiesLeft, int openProfileBatches, TimeSpan duration)
        {
            LeavesEnded = leavesEnded;
            LobbiesLeft = lobbiesLeft;
            OpenProfileBatches = openProfileBatches;
            Duration = duration;
        }

        /// <summary>
        /// True when every network had ended before the removal from Party started;
        /// false when the limit of the leaves came first, or when only leaves that the PlayFab adapter could not
        /// confirm were left after a failed restart, and the removal ended the networks that were left.
        /// </summary>
        public bool LeavesEnded { get; }

        /// <summary>
        /// True when every lobby had ended at the end of the exit; false when the limit of the leaves came first.
        /// </summary>
        public bool LobbiesLeft { get; }

        /// <summary>The reads of gamertags whose callback had not run when the exit dropped them.</summary>
        public int OpenProfileBatches { get; }

        /// <summary>How long the exit took, from its start.</summary>
        public TimeSpan Duration { get; }
    }

    /// <summary>
    /// Wraps the two PlayFab adapter calls in which a development run can plant a failure: the read of the end of a
    /// Party network's leave, and the start of a restart of the multiplayer services. A release build wraps nothing.
    /// </summary>
    internal interface IMultiplayerCallWrappers
    {
        /// <summary>The read of the end of each Party network's leave, around the real read.</summary>
        PartyLeaveEndRead LeaveEndRead(PartyLeaveEndRead real);

        /// <summary>The start of each restart of the multiplayer services, around the real start.</summary>
        MultiplayerRestartCall RestartCall(MultiplayerRestartCall real);
    }

    /// <summary>
    /// The multiplayer side of the PlayFab adapter for the game. It adds the PlayFab adapter's Party owner, Party
    /// network, chat, lobbies and matchmaking to the running the PlayFab adapter, in that order, after the sign-in,
    /// and makes NetRumble's adapters over them. It moves their work forward once a frame, it ends the player's
    /// part of Party at the online exit, and it restarts the multiplayer services for the shared cleanup.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The order.</b> The PlayFab adapter shuts its subsystems down in reverse order, so the matchmaking ends before
    /// the lobbies, whose library it uses, the lobbies and the chat end before the network, the network before the
    /// Party owner, and the Party owner, which removes the local player, before the sign-in closes the player's entity.
    /// So the order of the PlayFab adapter's rules holds also when no frame is left at the end of the game.
    /// </para>
    /// <para>
    /// <b>Without matchmaking.</b> When the PlayFab adapter refuses its matchmaking,
    /// the rest of the multiplayer side still runs: <see cref="Tickets"/> is null,
    /// every arranged join ends with Unavailable, and <see cref="MatchmakingStart"/> says why.
    /// </para>
    /// <para>
    /// <b>The online exit.</b> <see cref="Exit"/> is the Party part of the online exit of a player who signs out,
    /// and of the quit drain. The PlayFab adapter asks that the player leaves Party before the PlayFab sign-out,
    /// and that the game does not sign the player out until the removal has ended. Its check of the XBOX user
    /// does not cover Party's own XBOX services context. So the exit waits for the leaves of the networks,
    /// at most <see cref="PlayFabMultiplayerSettings.LeavesTimeLimit"/>, then removes the player from Party,
    /// which ends every network that is left, within the Party owner's own time limit.
    /// After a failed restart of the multiplayer services, the shared cleanup asks for no other restart,
    /// so a leave that the PlayFab adapter could not confirm can no longer end: when only such leaves are left, the
    /// exit removes the player at once. Then it drops the reads of gamertags and closes the game's XBOX services
    /// context. A lobby leave also needs the player's entity, so the exit ends only when every lobby has ended,
    /// or at the limit of the leaves. When the PlayFab sign-in ends while the exit still runs, the account has
    /// stopped its wait at the exit's time limit: the exit tells that once (<see cref="ExitCut"/>) and goes on.
    /// </para>
    /// <para>
    /// <b>The restart.</b> <see cref="Restart"/> restarts only Party and the PlayFab Multiplayer library,
    /// for the shared cleanup, through the PlayFab adapter's <c>KitRuntime.RestartMultiplayerServices</c>.
    /// After a confirmed restart, the Party networks end and owe no leave any more,
    /// because Party cleaned up; the lobbies and the match tickets end through the PlayFab adapter's own ends.
    /// </para>
    /// <para>
    /// The start-up makes one, after the PlayFab adapter and its sign-in started,
    /// and calls <see cref="Update"/> once a frame, after the PlayFab adapter's pump.
    /// Use it on the main thread only. It writes no log line; its results hold codes and facts only.
    /// </para>
    /// </remarks>
    public sealed class PlayFabMultiplayer
    {
        private readonly PlayFabLobbies _lobbies;
        private readonly PlayFabPartyNetworks _networks;
        private readonly PlayFabMatchChat _chat;
        private readonly PlayFabCaptions _captions;
        private readonly PlayFabPlayerNames _names;
        private readonly PartyExit _exit;
        private readonly PlayFabMatchTickets? _tickets;
        private readonly PlayFabMultiplayerRestart _restart;

        private PlayFabMultiplayer(
            PlayFabLobbies lobbies,
            PlayFabPartyNetworks networks,
            PlayFabMatchChat chat,
            PlayFabCaptions captions,
            PlayFabPlayerNames names,
            PartyExit exit,
            XboxProfiles profiles,
            PlayFabMatchTickets? tickets,
            PlayFabMultiplayerStart matchmakingStart,
            PlayFabMultiplayerRestart restart)
        {
            _lobbies = lobbies;
            _networks = networks;
            _chat = chat;
            _captions = captions;
            _names = names;
            _exit = exit;
            Profiles = profiles;
            _tickets = tickets;
            MatchmakingStart = matchmakingStart;
            _restart = restart;
        }

        /// <summary>The Party part of the online exit began.</summary>
        public event Action? ExitBegan
        {
            add => _exit.Began += value;
            remove => _exit.Began -= value;
        }

        /// <summary>The Party part of the online exit ended.</summary>
        public event Action<PartyExitEnd>? ExitEnded
        {
            add => _exit.Ended += value;
            remove => _exit.Ended -= value;
        }

        /// <summary>
        /// The PlayFab sign-in ended while the Party part of the online exit still ran,
        /// so the player left PlayFab before the removal from Party ended.
        /// It comes at most once for each exit, with how long the Party part had run, and the exit goes on.
        /// </summary>
        public event Action<TimeSpan>? ExitCut
        {
            add => _exit.Cut += value;
            remove => _exit.Cut -= value;
        }

        /// <summary>The PlayFab adapter took a restart of the multiplayer services that the shared cleanup asked
        /// for.</summary>
        public event Action? RestartBegan
        {
            add => _restart.Began += value;
            remove => _restart.Began -= value;
        }

        /// <summary>
        /// A restart of the multiplayer services ended: confirmed,
        /// failed or refused. It holds codes, a count and a time only.
        /// </summary>
        public event Action<MultiplayerRestartEnd>? RestartEnded
        {
            add => _restart.Ended += value;
            remove => _restart.Ended -= value;
        }

        /// <summary>
        /// A match ticket ended: its view is final, or its clean-up became overdue. It comes once for each ticket,
        /// with names, codes and a time only. Nothing comes when the PlayFab adapter's matchmaking did not start.
        /// </summary>
        public event Action<MatchTicketEnd>? TicketEnded
        {
            add
            {
                if (_tickets is { } tickets)
                {
                    tickets.TicketEnded += value;
                }
            }

            remove
            {
                if (_tickets is { } tickets)
                {
                    tickets.TicketEnded -= value;
                }
            }
        }

        /// <summary>
        /// A whole phrase of the captions did not reach the game: the text check refused it or gave no answer,
        /// or newer phrases pushed it out while it waited. It comes once for each such phrase, with the reason only.
        /// </summary>
        public event Action<CaptionDrop>? CaptionDropped
        {
            add => _captions.PhraseDropped += value;
            remove => _captions.PhraseDropped -= value;
        }

        /// <summary>A lobby request failed in the PlayFab adapter.</summary>
        public event Action<LobbyCallFailure>? LobbyCallFailed
        {
            add => _lobbies.CallFailed += value;
            remove => _lobbies.CallFailed -= value;
        }

        /// <summary>The lobby service of the signed-in player.</summary>
        public ILobbies Lobbies => _lobbies;

        /// <summary>
        /// The connection strings of the lobbies that the player is in:
        /// the player's activity offers them, and the start-up compares an invitation with them.
        /// </summary>
        public ILobbyConnectionStrings ConnectionStrings => _lobbies;

        /// <summary>
        /// The match tickets of the signed-in player, or null when the PlayFab adapter's matchmaking did not start.
        /// </summary>
        public IMatchTickets? Tickets => _tickets;

        /// <summary>
        /// How the start of the PlayFab adapter's matchmaking went: Ok, or the failure with the codes of the call.
        /// </summary>
        public PlayFabMultiplayerStart MatchmakingStart { get; }

        /// <summary>The Party networks of the signed-in player.</summary>
        public IPartyNetworks Networks => _networks;

        /// <summary>The chat of the signed-in player.</summary>
        public IMatchChat Chat => _chat;

        /// <summary>
        /// The captions of the signed-in player's voice chat, over the same chat of the PlayFab adapter,
        /// each phrase after the string verification of XBOX services. They are not available
        /// when NetRumble's settings asset turns <c>KitFeatures.PartyAccessibility</c> off.
        /// </summary>
        public ICaptionSource Captions => _captions;

        /// <summary>The names of other players, from their confirmed Xbox IDs.</summary>
        public IPlayerNames Names => _names;

        /// <summary>The reads of the gamertags of other players, whose counts the start-up writes.</summary>
        public XboxProfiles Profiles { get; }

        /// <summary>The Party part of the online exit.</summary>
        public IOnlineExit Exit => _exit;

        /// <summary>
        /// The restart of only the multiplayer services,
        /// Party and the PlayFab Multiplayer library, for the shared cleanup.
        /// </summary>
        public IMultiplayerRestart Restart => _restart;

        /// <summary>
        /// True while the PlayFab adapter's background load of the PlayFab Multiplayer library's file runs,
        /// for at most 10 seconds (<see cref="PrepareLobbies"/>). A create or a join waits meanwhile.
        /// </summary>
        public bool IsPreparingLobbies => _lobbies.IsPreparingLibrary;

        /// <summary>
        /// Asks the PlayFab adapter to load the PlayFab Multiplayer library's file on its own thread,
        /// once (<c>PlayerLobbies.PrepareLibrary</c>), so the first create or join does
        /// not freeze a frame in that load. Call it when the main menu shows.
        /// </summary>
        public void PrepareLobbies() => _lobbies.PrepareLibrary();

        /// <summary>
        /// Adds the multiplayer subsystems to the running the PlayFab adapter, after its sign-in,
        /// and makes NetRumble's adapters over them. Call it once, at start-up,
        /// because the PlayFab adapter makes the pools of its subsystems when they start.
        /// </summary>
        /// <param name="playFab">The host of the PlayFab adapter, after its start.</param>
        /// <param name="xboxServices">The game's XBOX services,
        /// which Party's privacy checks need, and which the reads use.</param>
        /// <param name="settings">The sizes, the time limits, the lobby keys and the matchmaking settings.</param>
        /// <param name="clock">The clock of every deadline.</param>
        /// <param name="multiplayer">The multiplayer side, or null when it did not start.</param>
        /// <returns>
        /// Ok when the Party owner, the network, the chat and the lobbies run;
        /// the start of the matchmaking has its own result (<see cref="MatchmakingStart"/>).
        /// Unavailable when the PlayFab adapter or its sign-in does not run, or when the settings turn a feature off.
        /// Failed when the PlayFab adapter refused a subsystem. A failure names the PlayFab adapter call and its codes.
        /// </returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public static PlayFabMultiplayerStart Start(
            PlayFabRuntimeHost playFab,
            XboxServicesHost xboxServices,
            PlayFabMultiplayerSettings settings,
            IMonotonicClock clock,
            out PlayFabMultiplayer? multiplayer)
            => Start(playFab, xboxServices, settings, clock, null, out multiplayer);

        /// <summary>
        /// Starts the multiplayer side as the public overload does,
        /// with the wrappers of the PlayFab adapter calls in which a development run plants a failure.
        /// </summary>
        /// <param name="playFab">The host of the PlayFab adapter, after its start.</param>
        /// <param name="xboxServices">The game's XBOX services,
        /// which Party's privacy checks need, and which the reads use.</param>
        /// <param name="settings">The sizes, the time limits, the lobby keys and the matchmaking settings.</param>
        /// <param name="clock">The clock of every deadline.</param>
        /// <param name="wrappers">The wrappers of the planted calls, or null for the PlayFab adapter's own
        /// calls.</param>
        /// <param name="multiplayer">The multiplayer side, or null when it did not start.</param>
        /// <exception cref="ArgumentNullException">An argument other than the wrappers is null.</exception>
        internal static PlayFabMultiplayerStart Start(
            PlayFabRuntimeHost playFab,
            XboxServicesHost xboxServices,
            PlayFabMultiplayerSettings settings,
            IMonotonicClock clock,
            IMultiplayerCallWrappers? wrappers,
            out PlayFabMultiplayer? multiplayer)
        {
            _ = playFab ?? throw new ArgumentNullException(nameof(playFab));
            _ = xboxServices ?? throw new ArgumentNullException(nameof(xboxServices));
            _ = settings ?? throw new ArgumentNullException(nameof(settings));
            _ = clock ?? throw new ArgumentNullException(nameof(clock));
            multiplayer = null;

            if (playFab.Runtime is not { } runtime || playFab.SignIn is not { } signIn)
            {
                return new PlayFabMultiplayerStart(
                    PlatformResult.Fail(
                        PlatformStatus.Unavailable,
                        "The PlayFab adapter or its sign-in does not run, so the game has no online play."),
                    0,
                    null);
            }

            // The Party owner comes first, because the network and the chat attach to it, and it ends after them.
            var partySettings = new PartySettings(
                PartySettings.DefaultMaxRemoteChatPlayers,
                TimeSpan.FromSeconds(PartySettings.DefaultOperationTimeoutSeconds));
            var owner = new PartyOwner(partySettings, runtime.Log, runtime.Clock, runtime.Connectivity);
            var added = runtime.AddSubsystem(owner);

            if (added.Failed)
            {
                return Failure("KitRuntime.AddSubsystem(PartyOwner)", added);
            }

            var inbox = new PartyInbox();
            var networkSettings =
                PlayFabPartyNetworks.NetworkSettings(settings.MaxPlayers, settings.OfflineGracePeriod);
            var created = PartyNetwork.Create(runtime, owner, networkSettings, inbox, out var network);

            if (created.Failed)
            {
                return Failure("PartyNetwork.Create", created);
            }

            var profiles = new XboxProfiles(playFab.GamingRuntime, xboxServices);
            var textCheck = new XboxChatTextCheck(new XboxStringVerifier(playFab.GamingRuntime, xboxServices));
            created = PlayerChat.Create(
                runtime,
                owner,
                PlayFabMatchChat.ChatSettings(settings.MaxChatTextLength, settings.ChatSendTimeLimit),
                textCheck,
                out var chat);

            if (created.Failed)
            {
                return Failure("PlayerChat.Create", created);
            }

            // The PlayFab adapter keeps a lobby's join code in its own search key, which must be NetRumble's key of the
            // code.
            var lobbySettings = new LobbySettings().WithJoinCodeKey(settings.LobbyKeys.JoinCodeKey);
            created = PlayerLobbies.Create(runtime, signIn, lobbySettings, null, out var lobbies);

            if (created.Failed)
            {
                return Failure("PlayerLobbies.Create", created);
            }

            // The matchmaking comes after the lobbies, because it uses their library, and it ends before them.
            var matchmakingSettings =
                new MatchmakingSettings().WithCleanupTimeLimit(settings.Matchmaking.CleanupTimeLimit);
            created = PlayerMatchmaking.Create(runtime, lobbies, matchmakingSettings, out var matchmaking);
            var matchmakingStart = created.Failed
                ? Failure("PlayerMatchmaking.Create", created)
                : new PlayFabMultiplayerStart(PlatformResult.Ok(), 0, null);
            var arranged = created.Failed ? null : new ArrangedTickets(matchmaking);

            var presence = new PartyPresence(owner, signIn, xboxServices);
            var lobbyAdapter = new PlayFabLobbies(lobbies, signIn, clock, settings.LobbyKeys, arranged);
            var ticketAdapter = arranged is null
                ? null
                : new PlayFabMatchTickets(matchmaking, signIn, lobbyAdapter, arranged, clock, settings.Matchmaking);
            PartyLeaveEndRead readLeaveEnd = PlayFabPartyNetworks.ReadKitLeaveEnd;
            MultiplayerRestartCall restartServices = runtime.RestartMultiplayerServices;

            if (wrappers is not null)
            {
                readLeaveEnd = wrappers.LeaveEndRead(readLeaveEnd);
                restartServices = wrappers.RestartCall(restartServices);
            }

            var networkAdapter = new PlayFabPartyNetworks(
                network,
                inbox,
                presence,
                lobbyAdapter,
                clock,
                settings.DescriptorWait,
                readLeaveEnd);
            var chatAdapter = new PlayFabMatchChat(chat, clock);

            // The captions check each phrase as the chat checks a typed text,
            // with an instance of the check of their own, so neither waits for the other.
            var captionCheck = new XboxChatTextCheck(new XboxStringVerifier(playFab.GamingRuntime, xboxServices));
            var captions = new PlayFabCaptions(chat, captionCheck, clock, settings.Captions);
            var names = new PlayFabPlayerNames(owner, network, profiles);

            // A confirmed restart ends every Party network from before it.
            // The lobbies and the tickets end through the PlayFab adapter.
            var restart = new PlayFabMultiplayerRestart(restartServices, clock, networkAdapter.EndAllAfterRestart);
            var removalLimit = partySettings.OperationTimeout;
            var exit = new PartyExit(
                new PartyExitParts(lobbyAdapter, networkAdapter, presence, profiles, xboxServices, signIn, restart),
                clock,
                settings.LeavesTimeLimit,
                removalLimit);
            multiplayer = new PlayFabMultiplayer(
                lobbyAdapter,
                networkAdapter,
                chatAdapter,
                captions,
                names,
                exit,
                profiles,
                ticketAdapter,
                matchmakingStart,
                restart);
            return new PlayFabMultiplayerStart(PlatformResult.Ok(), 0, null);
        }

        /// <summary>
        /// Moves the work of the frame forward, in this order: the lobbies, the match tickets,
        /// the Party networks with the local player in Party, the chat and its captions, the names of other players
        /// with the reads of their gamertags, the online exit, and the restart of the multiplayer services.
        /// Call it once a frame, after the PlayFab adapter's pump and before the online flows tick.
        /// </summary>
        public void Update()
        {
            _lobbies.Update();
            _tickets?.Update();
            _networks.Update();
            _chat.Update();
            _captions.Update();
            _names.Update();
            _exit.Update();
            _restart.Update();
        }

        private static PlayFabMultiplayerStart Failure(string call, KitResult result)
        {
            var status = result.Code == KitErrorCode.FeatureUnavailable
                ? PlatformStatus.Unavailable
                : PlatformStatus.Failed;
            return new PlayFabMultiplayerStart(
                PlatformResult.Fail(status, KitCallText.Describe(call, result)),
                result.HResult,
                result.Code.ToString());
        }

        /// <summary>What the Party part of the online exit reads and ends.</summary>
        private sealed class PartyExitParts
        {
            public PartyExitParts(
                PlayFabLobbies lobbies,
                PlayFabPartyNetworks networks,
                PartyPresence presence,
                XboxProfiles profiles,
                XboxServicesHost xboxServices,
                PlayerSignIn signIn,
                IMultiplayerRestart restart)
            {
                Lobbies = lobbies;
                Networks = networks;
                Presence = presence;
                Profiles = profiles;
                XboxServices = xboxServices;
                SignIn = signIn;
                Restart = restart;
            }

            public PlayFabLobbies Lobbies { get; }

            public PlayFabPartyNetworks Networks { get; }

            public PartyPresence Presence { get; }

            public XboxProfiles Profiles { get; }

            public XboxServicesHost XboxServices { get; }

            public PlayerSignIn SignIn { get; }

            public IMultiplayerRestart Restart { get; }
        }

        /// <summary>
        /// The Party part of the online exit: one state machine. It begins once for each exit,
        /// waits for the leaves within its limit, removes the local player from Party within the Party owner's limit,
        /// and then drops the reads of gamertags and closes the game's XBOX services context. After a failed restart,
        /// it does not wait for leaves that only a restart could end. A player who holds nothing ends at once, inside
        /// <see cref="Begin"/>. A PlayFab sign-in that ends while the exit runs is told once, and the exit goes on.
        /// </summary>
        private sealed class PartyExit : IOnlineExit
        {
            private readonly PartyExitParts _parts;
            private readonly IMonotonicClock _clock;
            private readonly TimeSpan _leavesTimeLimit;
            private bool _running;
            private bool _removalAsked;
            private bool _leavesEnded;
            private bool _signedInAtBegin;
            private bool _cutTold;
            private long _begunAt;
            private Deadline _leavesEnd;

            public PartyExit(
                PartyExitParts parts,
                IMonotonicClock clock,
                TimeSpan leavesTimeLimit,
                TimeSpan removalTimeLimit)
            {
                _parts = parts;
                _clock = clock;
                _leavesTimeLimit = leavesTimeLimit;
                TimeLimit = leavesTimeLimit + removalTimeLimit;
            }

            public event Action? Began;

            public event Action<PartyExitEnd>? Ended;

            public event Action<TimeSpan>? Cut;

            /// <inheritdoc />
            /// <remarks>The limit of the leaves, then the Party owner's own limit of the removal.</remarks>
            public TimeSpan TimeLimit { get; }

            /// <inheritdoc />
            public bool HasEnded => !_running;

            // After a failed restart, the shared cleanup asks for no other restart,
            // so a leave that the PlayFab adapter could not confirm can no longer end,
            // and the wait for the limit of the leaves would only keep the player in Party.
            private bool LeavesCannotEnd
                => _parts.Restart.State == RestartState.Failed && _parts.Networks.HoldsOnlyOwedLeaves;

            /// <inheritdoc />
            /// <remarks>A second call while the exit runs joins the running exit, and keeps its limits.</remarks>
            public void Begin()
            {
                if (_running)
                {
                    return;
                }

                _running = true;
                _removalAsked = false;
                _leavesEnded = false;
                _signedInAtBegin = _parts.SignIn.State == SignInState.SignedIn;
                _cutTold = false;
                _begunAt = _clock.NowMilliseconds;
                _leavesEnd = Deadline.After(_clock, _leavesTimeLimit);
                Began?.Invoke();
                Advance();
            }

            /// <summary>Moves the exit forward. The owner calls it once a frame.</summary>
            public void Update()
            {
                if (_running)
                {
                    Advance();
                }
            }

            private void Advance()
            {
                // The account signs the player out of PlayFab only after the exit has ended, or at the exit's time
                // limit. So a sign-in that ended while the exit runs means that the account stopped its wait first.
                if (_signedInAtBegin && !_cutTold && _parts.SignIn.State != SignInState.SignedIn)
                {
                    _cutTold = true;
                    Cut?.Invoke(Elapsed());
                }

                var leavesOver = _leavesEnd.HasPassed(_clock);

                // The other players see a normal leave only when the network ends before the removal.
                if (!_removalAsked && (_parts.Networks.IsIdle || leavesOver || LeavesCannotEnd))
                {
                    _removalAsked = true;
                    _leavesEnded = _parts.Networks.IsIdle;

                    if (!_parts.Presence.IsRemoved)
                    {
                        _parts.Presence.BeginRemoval();
                    }
                }

                // The PlayFab adapter's own time limit of the removal bounds this wait.
                if (!_removalAsked || !_parts.Presence.IsRemoved)
                {
                    return;
                }

                var lobbiesLeft = _parts.Lobbies.IsIdle;

                if (!lobbiesLeft && !leavesOver)
                {
                    return;
                }

                var openBatches = _parts.Profiles.Counts.Open;
                _parts.Profiles.Clear();
                _parts.XboxServices.CloseContext();
                _running = false;
                Ended?.Invoke(new PartyExitEnd(_leavesEnded, lobbiesLeft, openBatches, Elapsed()));
            }

            private TimeSpan Elapsed() => TimeSpan.FromMilliseconds(_clock.NowMilliseconds - _begunAt);
        }
    }
}
