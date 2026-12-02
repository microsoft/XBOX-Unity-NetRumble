// The online play of the game: the XBOX side, the PlayFab adapter's multiplayer side, the cleanup, and the features on
// them.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab;
using NetRumble.Adapters.Xbox;
using NetRumble.Core;
using NetRumble.Core.Matchmaking;
using NetRumble.Core.Net;
using NetRumble.Core.Online;
using NetRumble.Core.Tuning;
using NetRumble.Game.Input;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Matchmaking;
using NetRumble.Platform.Networking;
using NetRumble.Platform.Social;
using NetRumble.Screens.Flow;
using NetRumble.Screens.Online;

namespace NetRumble.Startup
{
    /// <summary>
    /// The online play of the game. It makes the XBOX side of online play, the multiplayer side of the PlayFab adapter,
    /// the shared cleanup, the player's online sessions with their exit, Host Match, Join Match and Quick
    /// Match with the chat, the requests to join with the join of an invitation, the player's activity,
    /// the reports and profile cards of other players, and the system keyboard of the entries of a text.
    /// It moves their work forward once a frame, in one order, and it writes their outcome lines.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Two steps.</b> The start-up makes it before the sign-in services, because the online account
    /// ends the player's online session through <see cref="Exit"/> before the PlayFab sign-out.
    /// Right after the sign-in services, the start-up starts XBOX services with the SCID that the title check read,
    /// and then calls <see cref="Start"/>: it makes the entry, the chat and the flows of Host Match,
    /// Join Match and Quick Match, with the parts that their screens need (<see cref="ScreenParts"/>).
    /// Until then, no flow exists, and nothing has an online session.
    /// </para>
    /// <para>
    /// <b>Without the PlayFab adapter.</b> When the PlayFab adapter or one of its multiplayer subsystems does not run,
    /// the game has no online play in this session: no flow exists, the exit has no Party part, and the outcome
    /// line of the start says why. When only the PlayFab adapter's matchmaking does not run, the flows use a stand-in
    /// whose tickets stop at once, and Quick Match refuses each start with
    /// <see cref="QuickMatchRefusal.QueueMissing"/>.
    /// </para>
    /// <para>
    /// <b>The frame.</b> <see cref="Update"/> runs after the PlayFab adapter's pump: the privilege windows, the profile
    /// cards, the reports, the gamer pictures and the windows of the system keyboard, the multiplayer side (the
    /// lobbies, the match tickets, the networks, the chat, the names, the Party part of the exit and the restart of the
    /// multiplayer services), the stand-in of the tickets when matchmaking does not run, then the entry, the flows and
    /// the chat logic, and the shared cleanup last, so it takes the work that the flows handed over in the same frame.
    /// The services update before the flows tick, so a result that came in time reaches a flow before its deadline
    /// does. The deadlines read one clock (<see cref="GameClock"/>), so the rate of the frames changes no budget.
    /// </para>
    /// <para>
    /// <b>The end.</b> The suspend, the sign-out and the quit retire the flows through <see cref="Sessions"/>. The
    /// Party part of the exit joins the online exit of a sign-out and the quit drain. At the end of the game,
    /// <see cref="EndOfGame"/> closes the privilege windows, the queue of the reports, the downloads of the gamer
    /// pictures and the system keyboard. The start-up owns XBOX services: it starts them, also without the PlayFab
    /// adapter, because the achievements report through them, and it cleans them up after the PlayFab adapter's
    /// shutdown.
    /// </para>
    /// <para>
    /// <b>Invitations and the activity.</b> With the multiplayer side, the constructor also registers for the requests
    /// to join, before the first screen, so an invitation that started the game reaches it, and makes the adapter of
    /// the player's activity. <see cref="Start"/> makes the join of an invitation, which shares the entry, the chat and
    /// the flows and retires with them, the player's activity (<see cref="Activity"/>), the list of friends to join
    /// (<see cref="Friends"/>), and the invitations to a session, which its lobby reads through the screens' parts.
    /// Once the play flow exists, the start-up makes the router of invitations (<see cref="MakeInviteRouter"/>).
    /// At the end of the game, the requests stop, and the activity's adapter drops the answers that are left.
    /// </para>
    /// <para>Use it on the main thread only.</para>
    /// </remarks>
    internal sealed class OnlinePlay
    {
        // The title's matchmaking queues, as the service settings of NetRumble's docs name them:
        // one configuration, which the game reads only here. Quick Match uses the default queue of 2 to 4 players;
        // only a development run can choose the queue of 4 players.
        // They name settings of the title, so never write them to a log.
        private const string MatchmakingQueue = "unitynr_q";
        private const string FourPlayersMatchmakingQueue = "unitynr_q4";

        private readonly GameClock _clock = new GameClock();
        private readonly IConnectivity _connectivity;
        private readonly XboxServicesHost _xboxServices;
        private readonly XboxPrivileges _privileges;
        private readonly IPlayerPrivileges _privilegeChecks;
        private readonly XboxProfileCards _profileCards;
        private readonly XboxPlayerReports _reports;
        private readonly XboxGamerPictures _pictures;
        private readonly XboxSystemKeyboard _xboxKeyboard;
        private readonly PlayFabMultiplayer? _multiplayer;
        private readonly NoMatchTickets? _standInTickets;
        private readonly MultiplayerServices? _services;
        private readonly MultiplayerCleanup? _cleanup;
        private readonly XboxInvitations? _invitations;
        private readonly XboxActivity? _activity;
        private readonly VoiceDeviceOutcomeTracker _voiceDeviceOutcomes = new VoiceDeviceOutcomeTracker();
        private OnlineEntry? _entry;
        private MatchChat? _chat;
        private HostAndJoin? _hostAndJoin;
        private QuickMatch? _quickMatch;
        private InviteJoin? _inviteJoin;
        private OnlineFlows? _flows;
        private PlayerActivity? _playerActivity;
        private PlayerSystemKeyboard? _keyboard;
        private OpeningKind _role;
        private HostedSessionStep? _announcedStep;
        private IMatchNetwork? _rosterNetwork;

        /// <param name="runtime">The host of the Gaming Runtime, after its start.</param>
        /// <param name="xboxUsers">The XBOX user of the game.</param>
        /// <param name="xboxServices">The game's XBOX services, which the start-up starts and cleans up.</param>
        /// <param name="playFab">The host of the PlayFab adapter, after its start, with the PlayFab sign-in.</param>
        /// <param name="connectivity">The device's connection, the one gate of every online entry.</param>
        /// <param name="development">The development tools,
        /// which a development run uses to change the privilege checks, the queue of Quick Match and the multiplayer
        /// start, or null.</param>
        public OnlinePlay(
            GamingRuntimeHost runtime,
            XboxUsers xboxUsers,
            XboxServicesHost xboxServices,
            PlayFabRuntimeHost playFab,
            IConnectivity connectivity,
            IDevelopmentStartup? development)
        {
            _connectivity = connectivity ?? throw new ArgumentNullException(nameof(connectivity));
            _xboxServices = xboxServices ?? throw new ArgumentNullException(nameof(xboxServices));
            _privileges = new XboxPrivileges(runtime, xboxUsers);

            // The entry and the chat check the privileges through the adapter,
            // and a development run can change those checks.
            _privilegeChecks = development?.Privileges(_privileges) ?? _privileges;

            // A profile card needs only the XBOX user, so it opens without the multiplayer side too.
            // A report needs XBOX services, which the start-up starts. Each end of either gets its line.
            _profileCards = new XboxProfileCards(runtime, xboxUsers, _clock);
            _profileCards.Ended += PlayerActionOutcomes.ProfileCardEnded;
            _profileCards.Ended += OnProfileCardEnded;
            _reports = new XboxPlayerReports(
                runtime,
                _xboxServices,
                _clock,
                TimeSpan.FromSeconds(OnlineTimeBudgets.ReportSeconds));
            _reports.Ended += PlayerActionOutcomes.ReportEnded;

            // The gamer pictures of the players need only the XBOX user and XBOX services,
            // so they read without the multiplayer side too, with MonoGame's time limit for each picture.
            // Each read gets its line, with no ID, no picture and no address.
            _pictures = new XboxGamerPictures(
                runtime,
                _xboxServices,
                xboxUsers,
                _clock,
                TimeSpan.FromSeconds(OnlineTimeBudgets.GamerPictureSeconds));
            _pictures.ReadEnded += PictureOutcomes.ReadEnded;
            _pictures.AddressesEnded += PictureOutcomes.AddressesEnded;
            _pictures.Forgot += PictureOutcomes.Forgot;

            // The system keyboard needs only the Gaming Runtime, no XBOX user.
            // Each window that it tried to open gets its line.
            _xboxKeyboard = new XboxSystemKeyboard(runtime, _clock);
            _xboxKeyboard.Ended += SystemKeyboardOutcomes.WindowEnded;

            // A development run can change the start of the multiplayer services,
            // and it can choose the queue of 4 players for Quick Match.
            var settings = MultiplayerSettings(
                development?.QuickMatchQueue(MatchmakingQueue, FourPlayersMatchmakingQueue) ?? MatchmakingQueue);
            var start = development is null
                ? PlayFabMultiplayer.Start(playFab, _xboxServices, settings, _clock, out _multiplayer)
                : development.StartMultiplayer(playFab, _xboxServices, settings, _clock, out _multiplayer);
            OnlineOutcomes.MultiplayerStarted(start);

            if (_multiplayer is { } multiplayer)
            {
                QuickMatchOutcomes.MatchmakingStarted(multiplayer.MatchmakingStart);
                IMatchTickets tickets = multiplayer.Tickets ?? (_standInTickets = new NoMatchTickets());
                _services = new MultiplayerServices(multiplayer.Lobbies, multiplayer.Networks, tickets);

                // The shared cleanup restarts only the multiplayer services through the PlayFab adapter,
                // with the limit of a pass and the rule for a late one of the game's tuning.
                // Each restart that the PlayFab adapter takes, and each end, gets its line.
                var cleanup = new MultiplayerCleanup(_services, multiplayer.Restart, _clock, TuningLibrary.Matchmaking);
                cleanup.ReadinessChanged +=
                    () => OnlineOutcomes.CleanupReadinessChanged(cleanup.Readiness, cleanup.RestartReason);
                multiplayer.RestartBegan += OnlineOutcomes.RestartBegan;
                multiplayer.RestartEnded += OnlineOutcomes.RestartEnded;
                _cleanup = cleanup;
                multiplayer.Profiles.BatchEnded += OnlineOutcomes.ProfileBatchEnded;
                multiplayer.ExitBegan += OnlineOutcomes.PartyExitBegan;
                multiplayer.ExitEnded += OnlineOutcomes.PartyExitEnded;
                multiplayer.ExitCut += OnlineOutcomes.PartyExitCut;
                multiplayer.TicketEnded += QuickMatchOutcomes.TicketEnded;
                multiplayer.LobbyCallFailed += OnlineOutcomes.LobbyCallFailed;

                // The requests to join register before the first screen, so one that started the game reaches it too.
                var invitations = new XboxInvitations(runtime, _clock);
                invitations.AddressRefused += InviteOutcomes.AddressRefused;
                invitations.PendingAcceptEnded += InviteOutcomes.PendingAcceptEnded;
                InviteOutcomes.RegistrationsStarted(invitations.Start());
                _invitations = invitations;
                _activity = new XboxActivity(runtime, _xboxServices, xboxUsers);
                ((IInviteWindow)_activity).Closed += OnInviteWindowClosed;
            }

            Sessions = new OnlineSessions(_cleanup);
            var exit = new OnlineExitSteps(Sessions);

            if (_multiplayer is not null)
            {
                exit.Add(_multiplayer.Exit);
            }

            Exit = exit;

            // The captions of the voice chat, over the PlayFab adapter's chat; without the multiplayer side,
            // a stand-in that has none, so the options say that captions are not available.
            Captions = _multiplayer?.Captions ?? new NoCaptions();
        }

        public event Action<SystemWindow, PlatformResult>? SystemWindowClosed;

        /// <summary>The player's online sessions, which the suspend, the sign-out and the quit retire.</summary>
        public OnlineSessions Sessions { get; }

        /// <summary>
        /// The online exit of a player who signs out: the flows retire, then the Party part ends what the player holds.
        /// </summary>
        public IOnlineExit Exit { get; }

        /// <summary>
        /// The captions of the player's voice chat: the PlayFab adapter's, or a stand-in without the multiplayer side.
        /// The settings give it the player's caption mode, and the options read whether captions are available.
        /// </summary>
        public ICaptionSource Captions { get; }

        public IMatchChat? Chat => _multiplayer?.Chat;

        /// <summary>The Party part of the online exit, for the quit drain, or null without online play.</summary>
        public IOnlineExit? PartyExit => _multiplayer?.Exit;

        /// <summary>
        /// Host Match and Join Match of the signed-in player,
        /// or null before <see cref="Start"/> and without online play.
        /// </summary>
        public HostAndJoin? HostAndJoin => _hostAndJoin;

        /// <summary>
        /// What the screens of online play need: the flows of Host Match, Join Match and Quick Match,
        /// the chat, the shared cleanup and the confirmed names. Null before <see cref="Start"/>
        /// and without online play; the screens then say that online play is unavailable.
        /// </summary>
        public OnlinePlayParts? ScreenParts { get; private set; }

        /// <summary>
        /// Quick Match of the signed-in player, or null before <see cref="Start"/> and without online play. The join
        /// of an invitation gives it a group or a later round through this object, with the same entry and chat.
        /// </summary>
        public QuickMatch? QuickMatch => _quickMatch;

        /// <summary>
        /// True when the PlayFab adapter's matchmaking runs, so the match tickets have the title's queue.
        /// Quick Match's setup reads it once, at start-up.
        /// </summary>
        public bool HasMatchmaking => _multiplayer?.Tickets is not null;

        /// <summary>
        /// The player's activity and recent players, which join the suspend,
        /// the resume and the quit drain, or null before <see cref="Start"/> and without online play.
        /// </summary>
        public PlayerActivity? Activity => _playerActivity;

        /// <summary>
        /// The game's list of friends to join, for the screens of invitations, or null before
        /// <see cref="Start"/> and without online play; Join Friend then says that online play is unavailable.
        /// </summary>
        public FriendJoins? Friends { get; private set; }

        /// <summary>
        /// The game's one monotonic clock of the online flows and of the services under them,
        /// for the other services of the start-up, such as the leaderboard, so a wait means the same moment everywhere.
        /// </summary>
        public IMonotonicClock Clock => _clock;

        /// <summary>
        /// The platform's profile cards of other players: the one entry point of View Profile, for each list
        /// of players that offers it. It needs no multiplayer side, so it exists in every session of the game.
        /// </summary>
        public IProfileCards ProfileCards => _profileCards;

        /// <summary>
        /// The gamer pictures of the players, for the rows that name a player, as MonoGame NetRumble shows them.
        /// They need no multiplayer side, so they exist in every session of the game.
        /// </summary>
        public IPlayerPictures Pictures => _pictures;

        /// <summary>The multiplayer side of the PlayFab adapter, or null without online play.</summary>
        internal PlayFabMultiplayer? Multiplayer => _multiplayer;

        /// <summary>The shared cleanup of online play, or null without online play.</summary>
        internal MultiplayerCleanup? Cleanup => _cleanup;

        /// <summary>
        /// The second step of the start: makes the entry, the chat and the flows of Host Match,
        /// Join Match and Quick Match, which join the player's online sessions, the join of an invitation,
        /// which joins them too, the player's activity, and the system keyboard of the signed-in player. Call it once,
        /// right after the start-up has started XBOX services, because the PlayFab adapter's privacy checks need them.
        /// </summary>
        /// <param name="signIn">
        /// The sign-in services, with the online account and its PlayFab sign-in, which the entry asks for when the
        /// player signed in without it, and the signed-in player, whose system keyboard the entries of a text open.
        /// </param>
        /// <param name="setup">What Host Match and Join Match need from the start-up.</param>
        /// <param name="quickMatchSetup">What Quick Match needs from the start-up.</param>
        /// <param name="menu">The Menu actions, which tell the
        /// system keyboard when a player of a gamepad types.</param>
        public void Start(
            SignInServices signIn,
            OnlineSessionSetup setup,
            QuickMatchSetup quickMatchSetup,
            GameInputActions.MenuActions menu)
        {
            if (signIn is null)
            {
                throw new ArgumentNullException(nameof(signIn));
            }

            if (quickMatchSetup is null)
            {
                throw new ArgumentNullException(nameof(quickMatchSetup));
            }

            if (menu is null)
            {
                throw new ArgumentNullException(nameof(menu));
            }

            // Every gamer picture goes at a change of the player and at a sign-out, a sign-in again or a change
            // of the privileges of the account, as in MonoGame (XR-052), also without the multiplayer side.
            signIn.Online.UserChanged += _pictures.PlayerChanged;
            signIn.Online.AccountChanged += _pictures.AccountChanged;

            if (_multiplayer is null || _services is null || _cleanup is null || _activity is null)
            {
                return;
            }

            var privileges = new PrivilegeStep(
                _privilegeChecks,
                _clock,
                TimeSpan.FromSeconds(OnlineTimeBudgets.PrivilegeWindowSeconds));
            var entry = new OnlineEntry(_connectivity, signIn.OnlineSignIn, privileges, _cleanup);
            var chat = new MatchChat(_multiplayer.Chat, _multiplayer.Captions, _privilegeChecks, _clock);
            var context = new OnlineContext(_services, _clock, _connectivity, setup);
            var hostAndJoin = new HostAndJoin(entry, chat, context);
            hostAndJoin.EntryEnded += result => OnlineOutcomes.EntryEnded(hostAndJoin.Kind, result);
            hostAndJoin.OpeningEnded += OnOpeningEnded;
            hostAndJoin.SessionEnded += OnSessionEnded;
            hostAndJoin.MatchCommitted += OnMatchCommitted;
            hostAndJoin.Changed += OnFlowChanged;
            chat.SendEnded += OnlineOutcomes.ChatSendEnded;
            chat.SendRefused += OnlineOutcomes.ChatSendRefused;
            chat.EntryRefused += OnlineOutcomes.ChatEntryRefused;
            chat.MissingVoiceMark += OnlineOutcomes.MissingVoiceMark;
            Sessions.AddFlow(() => hostAndJoin.HoldsMatchNetwork, hostAndJoin.Retire);

            // Quick Match uses the same entry and chat,
            // with the services of the multiplayer side and the shared cleanup.
            var quickMatch =
                new QuickMatch(entry, chat, new QuickMatchContext(_services, _cleanup, _clock, quickMatchSetup));
            quickMatch.StartEnded += QuickMatchOutcomes.StartEnded;
            quickMatch.Began += QuickMatchOutcomes.GroupBegan;
            quickMatch.AttemptEnded += QuickMatchOutcomes.AttemptEnded;
            quickMatch.MatchCommitted += QuickMatchOutcomes.MatchCommitted;
            quickMatch.Ended += QuickMatchOutcomes.GroupEnded;
            Sessions.AddFlow(() => quickMatch.HasLiveFlow, quickMatch.Retire);

            // The join of an invitation uses the same entry, chat and flows, and retires with them.
            // A suspend leaves a match only once the join holds its match network.
            var inviteJoin =
                new InviteJoin(entry, chat, new InvitationReceivers(hostAndJoin, quickMatch, quickMatchSetup), context);
            Sessions.AddFlow(() => inviteJoin.HoldsMatchNetwork, inviteJoin.Retire);

            // The player's activity offers the lobby of the session that runs,
            // and the recent players follow each session.
            var flows = new OnlineFlows(hostAndJoin, quickMatch);
            var playerActivity = new PlayerActivity(_activity, _multiplayer, flows, _clock);
            signIn.Online.UserChanged += playerActivity.AccountChanged;
            signIn.Online.AccountChanged += OnAccountChanged;

            // The list of friends to join reads the friends' activities at most once in its wait,
            // keeps the last answer of the signed-in player for a reopen within that wait, and a lobby invites friends
            // while the activity offers its session. Each read, each kept answer and each window gets its lines.
            var friends = new FriendJoins(_activity, _clock);
            friends.ReadBegun += InviteOutcomes.FriendsReadBegun;
            friends.ReadEnded += InviteOutcomes.FriendsReadEnded;
            friends.AnswerKept += InviteOutcomes.FriendsAnswerKept;
            signIn.Online.UserChanged += friends.AccountChanged;
            var sessionInvitations = new SessionInvitations(_activity, playerActivity);

            // The entries of a join code and of a chat message open the system keyboard
            // of the signed-in player for a player of a gamepad: the window of the GDK.
            var keyboard = new PlayerSystemKeyboard(_xboxKeyboard);
            _entry = entry;
            _chat = chat;
            _hostAndJoin = hostAndJoin;
            ScreenParts = new OnlinePlayParts(
                hostAndJoin,
                quickMatch,
                chat,
                _cleanup,
                _multiplayer.Names,
                sessionInvitations,
                _reports,
                _profileCards,
                new SystemKeyboard(keyboard, menu));
            Friends = friends;
            _quickMatch = quickMatch;
            _inviteJoin = inviteJoin;
            _flows = flows;
            _playerActivity = playerActivity;
            _keyboard = keyboard;
        }

        /// <summary>
        /// Makes the router of invitations, which keeps each request to join until the player and the screens
        /// are ready, and ends Practice through the play flow. Call it once, after <see cref="Start"/> and
        /// once the play flow exists. Null without online play in this session, when no request to join comes.
        /// </summary>
        /// <param name="practice">The play flow, which runs Practice.</param>
        /// <param name="signIn">The sign-in services,
        /// which tell who is signed in and whether the saves are ready.</param>
        public InviteRouter? MakeInviteRouter(PlayFlowRunner practice, SignInServices signIn)
        {
            if (practice is null)
            {
                throw new ArgumentNullException(nameof(practice));
            }

            if (_multiplayer is null
                || _cleanup is null
                || _invitations is null
                || _activity is null
                || _inviteJoin is null
                || _flows is null)
            {
                return null;
            }

            var play = new CurrentPlay(practice, _flows, _multiplayer.ConnectionStrings);
            return new InviteRouter(
                new InviteSources(_invitations, _activity, _inviteJoin, _cleanup, play, _clock, _connectivity),
                signIn);
        }

        /// <summary>
        /// Tells the online side that the main menu shows. The first time, the PlayFab adapter loads the PlayFab
        /// Multiplayer library's file on its own thread, so the first lobby of Host Match, Join Match or Quick Match
        /// does not freeze a frame in that load. Later calls do nothing, and without online play it does nothing.
        /// </summary>
        public void MainMenuShown() => _multiplayer?.PrepareLobbies();

        /// <summary>
        /// Moves the work of the frame forward, in its one order. Call it once a frame, after the PlayFab adapter's
        /// pump and before the sign-in services, so the online account sees the end of the online exit in the same
        /// frame.
        /// </summary>
        public void Update()
        {
            _privileges.Update();

            // The profile cards, the reports and the gamer pictures answer
            // before the screens read them, also without the multiplayer side.
            _profileCards.Update();
            _reports.Update();
            _pictures.Update();

            // So do the windows of the system keyboard, which only the screens of online play open.
            _keyboard?.Update();
            _voiceDeviceOutcomes.Update(_multiplayer?.Chat);

            if (_multiplayer is null || _cleanup is null)
            {
                return;
            }

            _multiplayer.Update();
            _standInTickets?.Update();

            // The requests to join and the answers of the activity's calls reach their owners before the flows tick.
            _invitations?.Update();
            _activity?.Update();
            _entry?.Tick();
            _hostAndJoin?.Tick();
            _quickMatch?.Tick();
            _inviteJoin?.Tick();
            _chat?.Tick();
            _playerActivity?.Tick();
            _cleanup.Tick();
        }

        /// <summary>
        /// The end of the game: the privilege windows that wait never open, and their answers are dropped.
        /// The reports that wait never start, each report that runs is cancelled, and the queue of the reports ends.
        /// The downloads of the gamer pictures stop, and the answers of their GDK calls are dropped.
        /// The windows of the system keyboard that wait never open, and their answers are dropped. One line counts the
        /// activity's writes, the requests to join stop, and the activity's adapter drops the answers that are left.
        /// </summary>
        public void EndOfGame()
        {
            _privileges.Dispose();
            _reports.Dispose();
            _pictures.Dispose();
            _keyboard?.Dispose();
            _playerActivity?.WriteCounts();
            _invitations?.Stop();
            _activity?.Dispose();
        }

        // The players of the largest match, a Quick Match or a hosted Deathmatch; the 8-s grace of an
        // established session; the 20-s wait of a guest's join for the host's descriptor in the lobby;
        // the chat's limits; the 15-s limit of the leaves at the online exit; NetRumble's lobby keys,
        // with the lobby and member properties of Quick Match, which the PlayFab adapter reads only by their keys;
        // the matchmaking queue of Quick Match with the 5-s limit of a stopped ticket's clean-up,
        // Quick Match's grace of a cancel; and the captions' bound of six phrases that wait for their text check,
        // the six rows that the captions show, with the time limit of a check of a typed text.
        private static PlayFabMultiplayerSettings MultiplayerSettings(string matchmakingQueue)
            => new PlayFabMultiplayerSettings(
                Math.Max(TuningLibrary.Deathmatch.PlayerCount, TuningLibrary.Matchmaking.Capacity),
                TimeSpan.FromSeconds(OnlineTimeBudgets.ConnectivityGraceSeconds),
                TimeSpan.FromSeconds(OnlineTimeBudgets.DescriptorWaitSeconds),
                MatchChat.MaxTextLength,
                TimeSpan.FromSeconds(OnlineTimeBudgets.ChatSendSeconds),
                TimeSpan.FromSeconds(OnlineTimeBudgets.MatchCleanupSeconds),
                new LobbyKeys(
                    LobbySearch.SearchKeys(),
                    LobbyControls.LobbyPropertyKeys(),
                    LobbyControls.MemberPropertyKeys(),
                    LobbySearch.JoinCodeKey),
                new PlayFabMatchmakingSettings(matchmakingQueue, TuningLibrary.Matchmaking.CancelGrace),
                new PlayFabCaptionSettings(
                    CaptionLog.MaxLines,
                    TimeSpan.FromSeconds(OnlineTimeBudgets.ChatSendSeconds)));

        private void OnOpeningEnded(OpeningResult result)
        {
            OnlineOutcomes.OpeningEnded(result);

            if (!result.Succeeded || _hostAndJoin?.Network is not { } network)
            {
                return;
            }

            _role = result.Kind;
            _rosterNetwork = network;
            network.RosterChanged += OnRosterChanged;
            OnRosterChanged();
        }

        private void OnSessionEnded(HostedSessionResult result)
        {
            if (_rosterNetwork is { } network)
            {
                network.RosterChanged -= OnRosterChanged;
                _rosterNetwork = null;
            }

            _announcedStep = null;
            OnlineOutcomes.SessionEnded(_role, result);
        }

        private void OnMatchCommitted(MatchStart start) => OnlineOutcomes.MatchCommitted(_role, start);

        private void OnProfileCardEnded(XboxCallEnd end)
            => SystemWindowClosed?.Invoke(SystemWindow.ProfileCard, end.Result);

        private void OnInviteWindowClosed(RequestId request, PlatformResult result)
            => SystemWindowClosed?.Invoke(SystemWindow.InviteWindow, result);

        // One line for each step that the session reaches, never one in each frame.
        private void OnFlowChanged()
        {
            if (_hostAndJoin?.SessionStep is not { } step || step == _announcedStep)
            {
                return;
            }

            _announcedStep = step;
            OnlineOutcomes.SessionStepChanged(_role, step);
        }

        private void OnRosterChanged()
        {
            if (_rosterNetwork is { } network)
            {
                OnlineOutcomes.RosterChanged(_role, network.Players.Count);
            }
        }

        // The chat checks the communications privilege again when the account's privileges or credentials change.
        private void OnAccountChanged(AccountChange change)
        {
            if (change == AccountChange.PrivilegesChanged || change == AccountChange.SignedInAgain)
            {
                _chat?.CheckAccountAgain();
            }
        }
    }
}
