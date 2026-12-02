// The start-up of the game: it starts the Gaming Runtime, the PlayFab adapter and each service, then shows the first
// screen.
#nullable enable

using System;
using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using NetRumble.Adapters.PlayFab;
using NetRumble.Adapters.Xbox;
using NetRumble.Core;
using NetRumble.Core.Diagnostics;
using NetRumble.Core.Matchmaking;
using NetRumble.Core.Net;
using NetRumble.Core.Online;
using NetRumble.Core.Tuning;
using NetRumble.Game.Audio;
using NetRumble.Game.Input;
using NetRumble.Game.Profile;
using NetRumble.Game.Rendering;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Networking;
using NetRumble.Screens;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Flow;
using NetRumble.Screens.Menus;
using NetRumble.Screens.Online;
using NetRumble.Screens.Options;
using NetRumble.Screens.Records;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace NetRumble.Startup
{
    /// <summary>
    /// The start-up of the game. It starts the Xbox Gaming Runtime first, then makes the XBOX user
    /// and starts the PlayFab adapter. Then it makes, in this order: the build stamp, the fonts of the
    /// screens, the input actions, the root of the screens, XBOX services, the online play, the
    /// sign-in services, which give the SCID with which XBOX services start, the player's settings,
    /// the screen stack, the play gate, the match history, the achievement counters with their
    /// reports to XBOX services, the leaderboard with the posts of the scores, the cloud copy of the
    /// player's settings, match history and achievement counters, the play flow's
    /// runner, the player's presence, the screens of Host Match and Join Match, the router of
    /// invitations with its screens, and the process lifecycle. The screen stack comes after the
    /// start of online play, because the screens name the other players of an online session through
    /// it. Then it shows the sign-in screen. In development builds and the Editor, the development tools
    /// (<see cref="IDevelopmentStartup"/>) can choose the first screens from the command line instead.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It owns what it makes. Once a frame, before the screens read input, it runs the GDK
    /// callbacks that are ready, updates the XBOX user, pumps the PlayFab adapter, moves the reports of the
    /// achievements forward, runs the steps of a resume, moves online play forward
    /// (<see cref="OnlinePlay"/>), updates the sign-in services, which end their tasks only then,
    /// answers the reads of the leaderboard and moves its posts forward, moves the cloud copy of the
    /// player's saves forward, then the router of
    /// invitations (<see cref="InviteRouter"/>),
    /// then runs the play flow, which changes the play screens only then, then the player's
    /// presence, which follows that play, and then the screens of invitations, which show the
    /// progress of an invitation once the play screens have closed.
    /// When Unity destroys it, at the end of the game or of Play mode, it ends the play flow and
    /// disposes of the screens and their parts first. Then it ends the sign-in services, so that a
    /// sign-in that runs gets its one result. Then the PlayFab adapter stops, and only after it XBOX
    /// services, the XBOX user and the Gaming Runtime, in the order that the PlayFab adapter asks for. The
    /// Gaming Runtime stops only after every GDK call of the game has called back, so a call that a
    /// sign-out or a deadline left behind keeps it open until then. In a Windows player, a runtime that
    /// stays open at the quit, after a stop that kept it or a shutdown of the PlayFab adapter that kept the XBOX
    /// side, ends the process at once after this end (<c>KeptRuntimeExit</c>).
    /// </para>
    /// <para>
    /// The game runs in the background, so the PlayFab adapter's pump and online play go on while the
    /// window does not have the focus. The process lifecycle mutes the audio and pauses an offline
    /// match while the game is constrained, and it runs the ordered steps of a suspend and a
    /// resume. On a console, Unity's events of the XBOX game life cycle give the suspend, the
    /// resume and the constrain (<c>ConsoleLifecycle</c>). On PC, Windows' notice that the PC goes
    /// to Sleep or Hibernate gives a suspend of the kind "sleep": online play ends, and Practice
    /// pauses and goes on after the wake. While the game is suspended, the start-up skips the work
    /// of its services. On PC, the quit drain ends the game's work before the game quits, within
    /// one deadline.
    /// </para>
    /// <para>
    /// When the Gaming Runtime or the PlayFab adapter cannot start, the log says why, and the game goes on
    /// without XBOX or PlayFab services. In the Editor, the runtime also does not start while an
    /// earlier Play Mode session still owns it, until the PlayFab adapter has ended that session's
    /// shutdown and that session's GDK calls have called back, and while a runtime of the PlayFab adapter
    /// still holds the process.
    /// </para>
    /// <para>
    /// The Editor and development players write the breadcrumbs of each
    /// match to the log. Every build offers the online sign-in and Practice, and the play gate starts a play mode
    /// only for a player whose saves are ready. When the XBOX account of the online player signs out of the system,
    /// the account reactions end the play and show the sign-in screen again, with a notice that says why.
    /// </para>
    /// <para>
    /// The player's settings load from the player's saves each time the main menu opens: after each sign-in
    /// and each resume. They apply live, and the options and the lobby save them. The commit at a suspend,
    /// at the start of a sign-out and at the quit writes a change that still waits. A write of the player's saves
    /// that fails opens the one notice "Could Not Save" over the screens, but never once the quit has begun.
    /// </para>
    /// <para>
    /// It writes the outcome lines of the start, the screens and the end (<see cref="PlatformOutcomes"/>):
    /// each start result, the font check, whether the screens mask identities, the main menu with
    /// the player's name, each step of the PlayFab adapter's shutdown and of the XBOX side, and the end.
    /// Every build owns the levels of the sound for the play flow, and writes a line at each change
    /// of Unity's audio output (<c>AudioOutputOutcomes</c>). In development builds and the Editor, the
    /// development tools add their arguments, quick runs, traces and outcome lines at fixed points of
    /// the start-up, the frame and the end.
    /// </para>
    /// <para>
    /// It keeps no static state, so each Play session in the Editor starts from nothing, also
    /// when the Editor does not reload the scripts between sessions. Only the owner of the Gaming
    /// Runtime outlives a session, until that session has stopped the runtime.
    /// </para>
    /// </remarks>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    internal sealed class GameBootstrap : MonoBehaviour
    {
        private PlatformHosts? _hosts;
        private XboxServicesHost? _xboxServices;
        private XboxAchievementReporter? _achievementReports;
        private KitConnectivity? _connectivity;
        private GameFonts? _fonts;
        private GameInputActions? _actions;
        private UiRoot? _ui;
        private ScreenStack? _stack;
        private OptionsAccess? _optionsAccess;
        private OnlineScreens? _onlineScreens;
        private QuickMatchScreens? _quickMatchScreens;
        private MenuAudio? _menuAudio;
        private SignInServices? _signIn;
        private OnlinePlay? _online;
        private InviteRouter? _invitations;
        private InvitationScreens? _invitationScreens;
        private AccountReactions? _accountReactions;
        private IConsoleLifecycle? _console;
        private FocusLifecycle? _focus;
        private PcLifecycle? _pc;
        private WindowsSleepNotices? _sleepNotices;
        private GameLifecycle? _lifecycle;
        private GameAudio? _audio;
        private AudioOutputOutcomes? _audioOutput;
        private ControllerWatch? _controllers;
        private ControllerNotice? _controllerNotice;
        private QuitDrain? _quitDrain;
        private PlayFlowRunner? _play;
        private PlayerPresence? _presence;
        private GameLeaderboards? _leaderboards;
        private GameCloudSaves? _cloudSaves;
        private SettingsEffects? _settingsEffects;
        private SaveFailureNotice? _saveFailures;
        private UnregisteredCopyNotice? _unregisteredCopy;
        private IDevelopmentStartup? _development;

        private void Awake()
        {
            // The development tools exist only in development builds and the Editor.
            var development = DevelopmentStartups.Create();
            _development = development;

            // The pump of the PlayFab adapter and online play go on while the window does not have the focus, so a host
            // that loses the focus does not stop its online match. The project setting is off, so the start-up turns it
            // on.
            Application.runInBackground = true;

            // The Gaming Runtime starts before anything else, because every GDK call needs it.
            // Then come the XBOX user and the host of the PlayFab adapter.
            var hosts = PlatformHosts.Begin(development);
            _hosts = hosts;
            var runtime = hosts.Runtime;
            var xboxUsers = hosts.XboxUsers;
            var playFab = hosts.PlayFab;

            // The quit drain follows the quit requests before the PlayFab adapter does: Unity stops at the first
            // handler that refuses a quit, and the PlayFab adapter shuts down in its own handler, which it adds when it
            // starts.
            var exit = new GameExit();
            var quitDrain = new QuitDrain(exit);
            _quitDrain = quitDrain;
            hosts.StartPlayFab();

            // The device's connection: the PlayFab adapter's one gate, for the menus,
            // the online account and the online entry of every online flow.
            var kitConnectivity = new KitConnectivity(playFab);
            _connectivity = kitConnectivity;
            IConnectivity connectivity = development?.Connectivity(
                kitConnectivity,
                TimeSpan.FromSeconds(Time.realtimeSinceStartupAsDouble))
                ?? kitConnectivity;

            // Each change of the gate that the game reads writes its line,
            // so a run sees when the device lost the connection and when it came back.
            connectivity.Changed += () => LifecycleOutcomes.ConnectivityChanged(connectivity.Status);

            var arguments = StartupArguments.FromCommandLine();

            if (development is not null)
            {
                development.ArgumentsRead(arguments);
            }
            else
            {
                arguments.WarnIgnored();
            }

            var build = BuildStamp.Make();

            GameFonts fonts;

            try
            {
                fonts = GameFonts.Create();
            }
            catch (InvalidOperationException missingResources)
            {
                // No update runs after this, so the drain lets the quit through at once.
                quitDrain.Dispose();
                _quitDrain = null;
                Debug.LogError("NetRumble start-up: the screens cannot start. " + missingResources.Message);
                enabled = false;
                return;
            }

            _fonts = fonts;
            development?.FontsMade(fonts);

            var actions = new GameInputActions();
            _actions = actions;
            var ui = UiRoot.Create(actions.Menu);
            _ui = ui;
            var mix = new AudioMix();
            var menuAudio = new MenuAudio(ui.ScreenParent, mix);
            _menuAudio = menuAudio;

            // XBOX services belong to the start-up:
            // online play and the achievements use them, also without the PlayFab adapter.
            var xboxServices = new XboxServicesHost(runtime, xboxUsers);
            _xboxServices = xboxServices;

            // The online play: the XBOX side, the multiplayer side of the PlayFab adapter, the shared cleanup, and the
            // player's online sessions with their exit. A player who signs out leaves them first, and only then leaves
            // PlayFab.
            var online = new OnlinePlay(runtime, xboxUsers, xboxServices, playFab, connectivity, development);
            _online = online;
            var signIn = new SignInServices(hosts, online.Exit, connectivity, development);
            _signIn = signIn;

            // XBOX services start with the SCID that the title check read, before the online parts:
            // the PlayFab adapter's privacy checks need them before the first add of a player to Party.
            OnlineOutcomes.XboxServicesStarted(xboxServices.Start(signIn.Scid));

            // The player's settings load from the player's saves each time the main menu opens. Practice and
            // the online lobby start from the ship and the colour that they hold, and keep each choice in them.
            var settings = new PlayerSettings();

            // The rules of every match, Practice and online, which a development run can shorten.
            var matchRules = MatchRules(development);

            // Host Match and Join Match with the chat, after XBOX services start with the SCID that the title check
            // read. Development builds take the size of the Host Match lobby from the command line, and trace the
            // Party messages, the checks of a hosted session's lobby, and the move of each Quick Match into its match.
            var hostMatchMode = development?.HostMatchMode(matchRules) ?? matchRules;
            var sessionDiagnostics = development?.SessionTrace ?? NullMatchDiagnostics.Instance;
            var lobbyDiagnostics = development?.LobbyTrace ?? NullHostedSessionDiagnostics.Instance;
            var moveDiagnostics = development?.MoveTrace ?? NullQuickMatchDiagnostics.Instance;

            // Quick Match plays the rules of every match, Deathmatch for a full group, never the size of
            // the Host Match lobby, and it has the title's queue only when the PlayFab adapter's matchmaking runs.
            var quickMatchSetup = new QuickMatchSetup(
                build,
                matchRules,
                TuningLibrary.Matchmaking,
                online.HasMatchmaking,
                () => LocalPlayerRow(signIn, settings),
                NewSessionId,
                sessionDiagnostics,
                moveDiagnostics);
            online.Start(
                signIn,
                new OnlineSessionSetup(
                    build,
                    hostMatchMode,
                    () => LocalPlayerRow(signIn, settings),
                    NewJoinCode,
                    sessionDiagnostics,
                    lobbyDiagnostics),
                quickMatchSetup,
                actions.Menu);
            development?.OnlineStarted(online, signIn);

            // The screens name the other players of an online session through the parts of online play,
            // so they come after its start. The players' gamer pictures follow the same rules as their names:
            // the same confirmed players, and none in a run that masks identities.
            var otherPlayers = online.ScreenParts?.OtherPlayers ?? NoOtherPlayerNames.Instance;
            var identityMask = development?.CreateIdentityMask(() => signIn.SignedInPlayer);
            var text = new ScreenText(fonts.FontAsset, CultureInfo.CurrentCulture, otherPlayers, identityMask);
            var pictures = new PlayerPictures(online.Pictures, otherPlayers, () => signIn.SignedInPlayer, identityMask);
            pictures.ResultsPictureRowEnded += PictureOutcomes.ResultsPictureRowEnded;
            var stack = new ScreenStack(ui.ScreenParent, text, pictures, actions.Menu, menuAudio);
            _stack = stack;

            // Every build writes a line when another screen is on top, and when the focus moves, with fixed names only,
            // so that the keys of a test run can find their way through the menus from the log.
            stack.TopShown += PlatformOutcomes.TopScreenShown;
            stack.FocusMoved += PlatformOutcomes.FocusMoved;

            // Every play mode starts through the play gate, so play starts only for a player whose saves are ready.
            var gate = new PlayGate(signIn, stack);

            // The signed-in player's match history: each match that ends goes to its top,
            // in the player's saves, dated in local time. The main menu shows it.
            var history = new MatchHistoryStore(signIn.ReadySavesOf, () => DateTime.Now);

            // The player's settings save only to the saves of the player
            // that they loaded from, while those saves are ready.
            var settingsStore = new SettingsStore(settings, signIn.HasReadySaves);

            // The player's achievement counters load with the main menu,
            // count what the player does in each match, and go to the saves of that player
            // after each finished match and in each commit, only while those saves are ready.
            var achievements = new AchievementTracker();
            var achievementStore = new AchievementStore(achievements, signIn.HasReadySaves);
            achievements.ProgressChanged += AchievementOutcomes.ProgressChanged;

            // Each percent that rises goes to XBOX services for the player's own XBOX account,
            // also with no connection, and a report that failed goes again at the end of the next match.
            var achievementReports = new XboxAchievementReporter(runtime, xboxServices, xboxUsers, connectivity);
            _achievementReports = achievementReports;
            AchievementOutcomes.Follow(achievementReports);
            achievements.ProgressChanged += (id, percent) => achievementReports.Report((int)id, percent);
            achievements.MatchCompleted += achievementReports.RetryUndelivered;

            var saveCommit = new SaveCommit(settingsStore, achievementStore);
            var options = new PlayerOptions(settingsStore, actions, online.Captions);
            var optionsAccess = new OptionsAccess(stack, options);
            _optionsAccess = optionsAccess;
            ui.ShowOptionsPrompt(stack, text, options, optionsAccess);
            signIn.Online.AccountChanged += CloseOptionsForAccountChange;

            // Every writer of the player's saves reports a write that failed to the one notice of the game.
            var saveFailures = new SaveFailureNotice(stack, () => signIn.SignedInPlayer);
            _saveFailures = saveFailures;
            settingsStore.WriteFailed += saveFailures.Report;
            history.WriteFailed += saveFailures.Report;
            achievementStore.WriteFailed += saveFailures.Report;

            var unregisteredCopy = new UnregisteredCopyNotice(stack, hosts.PackageIdentity);
            _unregisteredCopy = unregisteredCopy;
            online.SystemWindowClosed += unregisteredCopy.Report;
            unregisteredCopy.Shown += PlatformOutcomes.UnregisteredCopyNoticeShown;

            // The leaderboard of the best scores is PlayFab's GlobalScore when the PlayFab adapter runs:
            // the Leaderboards screen reads it, and each finished online match posts the player's score to it.
            // A visit of the screen starts the PlayFab sign-in of a player who has none yet; a post never does.
            // Without the PlayFab adapter, the screen says that this build does not have the feature.
            var leaderboards = GameLeaderboards.Start(playFab, signIn.OnlineSignIn, connectivity, online.Clock);
            _leaderboards = leaderboards;

            // The cloud copy of the player's settings, match history and achievement counters is the
            // player's PlayFab user data, when NetRumble's settings asset turns KitFeatures.PlayerData on.
            // By default it is off, and the XBOX saves alone keep them. The copy starts at the main menu,
            // reads the saves in this order, and never starts a PlayFab sign-in.
            var cloudSaves = GameCloudSaves.Start(
                playFab,
                signIn.OnlineSignIn,
                connectivity,
                () => signIn.SignedInPlayer,
                new ICloudCopiedSave[] { settingsStore, history, achievementStore });
            _cloudSaves = cloudSaves;

            // The play flow runs Practice in every build, and the levels of the sound outlive each match.
            // Development builds also write each match's breadcrumbs, the audio lines and the line of the lights.
            var outputs = development?.CreateMatchOutputs(mix, history, achievementStore, leaderboards.Poster)
                ?? new MatchOutputs(
                    new MatchAudio(mix, NullAudioEvidence.Instance),
                    NullMatchDiagnostics.Instance,
                    NullRenderEvidence.Instance,
                    new GameplayEffectOutcomes(),
                    history,
                    achievementStore,
                    leaderboards.Poster);

            // Every build writes a line each time Unity reports a change of its audio output,
            // such as a headset that the player plugs in or takes out, so a log reader can judge the change.
            _audioOutput = new AudioOutputOutcomes();

            // The settings apply to the mix, the window, the controls and the captions of the voice
            // chat from their first load, and every build writes their values after each change.
            _settingsEffects = new SettingsEffects(settings, mix, actions.Remapping, online.Captions, online.Chat);
            SettingsOutcomes.Follow(settings);
            settingsStore.MusicDefaultMigrated += SettingsOutcomes.MusicDefaultMigrated;

            var play = new PlayFlowRunner(stack, actions, outputs, matchRules, options, () => Environment.TickCount);
            _play = play;
            var practiceMode = GamePlayModes.Practice(gate, play.StartPractice);

            // The player's rich presence follows the play flow and the online flows: through XBOX services,
            // also without the PlayFab adapter, with the SCID that the title check read.
            var presence =
                new PlayerPresence(new XboxPresence(runtime, xboxServices, signIn.Scid), signIn, play, online);
            _presence = presence;

            // Host Match and Lobby Code show the progress of their
            // attempt over the main menu, then the lobby of its session.
            var onlineScreens = new OnlineScreens(stack, play, online.ScreenParts, practiceMode);
            _onlineScreens = onlineScreens;
            onlineScreens.AttemptNotStarted += OnlineOutcomes.AttemptNotStarted;

            // Matchmaking shows the start of the player's group over the main menu, then the group's lobby.
            var quickMatchScreens = new QuickMatchScreens(stack, play, online.ScreenParts);
            _quickMatchScreens = quickMatchScreens;
            quickMatchScreens.NotStarted += QuickMatchOutcomes.NotStartedWithoutOnlinePlay;
            quickMatchScreens.StartRefused += QuickMatchOutcomes.StartRefused;
            development?.PlayScreensMade(
                play,
                onlineScreens,
                quickMatchScreens,
                gate,
                achievements,
                achievementReports,
                NewJoinCode);

            var records =
                new PlayerRecords(history, leaderboards.Reader, leaderboards.Submissions, online.ProfileCards);

            // The router of invitations keeps each request to join until the player and the screens are ready, and ends
            // Practice through the play flow. Without online play, no request comes, and the screens get no invitation.
            var invitations = online.MakeInviteRouter(play, signIn);
            _invitations = invitations;
            development?.InvitationsMade(invitations);

            // The screens of invitations: the list of friends behind Join Friend,
            // the progress of an invitation over the main menu, then its lobby or the
            // words of its end, and the question about a pending invitation over a play.
            var invitationScreens = new InvitationScreens(
                stack,
                play,
                online.ScreenParts,
                online.Friends,
                (invitations?.Progress ?? InvitationProgress.None, invitations?.Question ?? InvitationQuestion.None));
            _invitationScreens = invitationScreens;

            var playModes = GamePlayModes.Make(
                gate,
                practiceMode,
                quickMatchScreens.QuickMatch,
                onlineScreens.HostMatch,
                invitationScreens.JoinFriend,
                onlineScreens.LobbyCode);
            var screens = new GameScreens(
                signIn.Routes,
                exit,
                new MainMenuParts(playModes, build, (connectivity, hosts.PackageIdentity), options),
                records,
                invitations?.Prompt ?? InvitationPrompt.None);
            screens.MainMenuShown += (player, drawnCharacters) =>
            {
                development?.MainMenuShowing();
                PlatformOutcomes.MainMenuShown(
                    fonts,
                    player,
                    drawnCharacters,
                    (text.PlayerName(player), text.NameForGlyphCheck(player)));
                development?.MainMenuShown(player);

                // The first time, the PlayFab adapter loads the PlayFab Multiplayer library's file on its own thread,
                // so the first lobby of a later Host Match, Join Match or Quick Match
                // does not freeze a frame in that load. Later calls do nothing.
                _online?.MainMenuShown();
                development?.LibraryLoadAsked();
                LoadSettings(settingsStore, signIn, player);

                // The reports follow the player of the menu, so the announcements of the load report for that player.
                achievementReports.PlayerReady(player);
                LoadAchievements(achievementStore, signIn, player);

                // After the loads of the settings and of the counters:
                // the cloud copy of this sign-in starts for the player, once.
                cloudSaves.PlayerReady(player);
                development?.MainMenuReady(player);
            };
            screens.JoinMatchRowsShown += PlatformOutcomes.JoinMatchRowsShown;
            screens.SignInWaiting += PlatformOutcomes.SignInWaiting;

            if (invitations is not null)
            {
                screens.SignInShown += invitations.SignInScreenShown;
                screens.MainMenuShown += (_, _) =>
                {
                    invitations.MainMenuShown();
                    development?.InvitationsMainMenuShown();
                };
                invitations.RequestEnded += invitationScreens.RequestEnded;
                invitations.JoinEnded += invitationScreens.JoinEnded;
                invitationScreens.FriendChosen += invitations.Request;
            }

            // When the online player's XBOX account signs out of the system,
            // play ends, and the sign-in screen says why.
            _accountReactions = new AccountReactions(signIn.Online, stack, screens, play.EndPlay, saveCommit);

            // The platform's process events on a console: Unity's events of the XBOX game life cycle,
            // which the source follows from the end of the start-up. On PC: the window's focus,
            // Windows' notices that the PC goes to Sleep or Hibernate and that it wakes,
            // and in development builds the key that suspends the game as a console does.
            IConsoleLifecycle? console = DevicePlatform.IsConsole ? ConsoleLifecycles.Create() : null;
            SleepNoticeQueue? sleepNotices = null;
            GameLifecycle lifecycle;

            if (console is not null)
            {
                _console = console;
                lifecycle = new GameLifecycle(console);
            }
            else
            {
                if (DevicePlatform.IsConsole)
                {
                    Debug.LogError(
                        "NetRumble start-up: this console player has no NetRumble.Console assembly, "
                            + "so the game follows no suspend of the console.");
                }

                var focus = new FocusLifecycle();
                _focus = focus;
                sleepNotices = new SleepNoticeQueue();
                var pc = new PcLifecycle(focus, sleepNotices);
                _pc = pc;
                development?.PcLifecycleMade(pc);
                lifecycle = new GameLifecycle(pc);
            }

            _lifecycle = lifecycle;
            var audio = new GameAudio();
            _audio = audio;
            lifecycle.OnConstrain(audio.SetConstrained);

            // The suspend, in its one order: the saves, the matches, the PlayFab adapter, the sign-in,
            // the audio. At the sleep of a PC, the saves that are ready stay bound.
            lifecycle.OnSuspend(SuspendStep.CommitSaves, CloseOptionsForSuspend);
            lifecycle.OnSuspend(SuspendStep.CommitSaves, saveCommit.CommitForSuspend);
            lifecycle.OnSuspend(SuspendStep.EndMatches, online.Sessions.EndForSuspend);
            lifecycle.OnSuspend(SuspendStep.SuspendPlayFabAdapter, () => SuspendPlayFabAdapter(playFab));
            lifecycle.OnSuspend(
                SuspendStep.EndSignIn,
                kind => kind == SuspendKind.Sleep ? signIn.Sleep() : signIn.Suspend());
            lifecycle.OnSuspend(SuspendStep.StopAudio, audio.Suspend);

            // A look-up of an invitation stops at a suspend, and the kept invitation
            // waits for the resume. The activity's writes wait for the resume too.
            var playerActivity = online.Activity;

            if (invitations is not null)
            {
                lifecycle.OnSuspend(SuspendStep.EndMatches, invitations.Suspend);
            }

            if (playerActivity is not null)
            {
                lifecycle.OnSuspend(SuspendStep.EndMatches, playerActivity.Suspend);
                lifecycle.OnResume(ResumeStep.CheckAccount, _ => playerActivity.Resume());
            }

            // The resume, in the next update: the account, the audio, then the screens.
            lifecycle.OnResume(ResumeStep.CheckAccount, _ => signIn.Resume());
            lifecycle.OnResume(ResumeStep.RestartAudio, _ => audio.Resume());
            development?.ResumeJoining(lifecycle);
            lifecycle.OnResume(ResumeStep.ShowScreens, new ResumeRoute(signIn, stack, screens).Show);

            // Practice is offline, so its match pauses while the game is constrained. A suspend ends the play flow,
            // as every match ends at a suspend. The sleep of a PC ends an online session in the same way,
            // and it only pauses Practice, whose match goes on after the wake, once the route has kept the screens.
            lifecycle.OnConstrain(play.SetConstrained);
            lifecycle.OnSuspend(
                SuspendStep.EndMatches,
                kind => kind == SuspendKind.Sleep ? EndPlayForSleep(play) : EndPlayForSuspend(play));
            lifecycle.OnResume(ResumeStep.ShowScreens, _ => ResumePracticeAfterSleep(play));

            // The quit drain on PC, in its one order and within its one deadline: the audio, the saves, the online
            // work with a kept invitation and the presence, the player's activity, then the Party exit of the player.
            quitDrain.Join(QuitStage.StopAudio, audio.StopForQuit);
            quitDrain.Join(QuitStage.CommitSaves, saveFailures.StopForQuit);
            quitDrain.Join(QuitStage.CommitSaves, saveCommit.Commit);

            if (invitations is not null)
            {
                quitDrain.Join(QuitStage.OnlineWork, invitations.DropForQuit);
            }

            quitDrain.Join(QuitStage.OnlineWork, unregisteredCopy.StopForQuit);

            // The presence retires before the online flows, so the quit writes no presence:
            // the platform drops the presence of a game that ends.
            // The drain waits for a write that still runs, so XBOX services clean up after it.
            quitDrain.Join(QuitStage.OnlineWork, presence.Retire, () => presence.HasWorkLeft);
            quitDrain.Join(QuitStage.OnlineWork, online.Sessions.Retire, () => online.Sessions.HasPlayerWork);

            if (playerActivity is not null)
            {
                quitDrain.Join(QuitStage.Activity, playerActivity.Retire, () => playerActivity.HasWorkLeft);
            }

            if (online.PartyExit is { } partyExit)
            {
                quitDrain.Join(QuitStage.Chat, partyExit.Begin, () => !partyExit.HasEnded);
            }

            // The presence of the player's controller,
            // and the notice over every screen while it is lost. It pauses nothing.
            var controllers = new ControllerWatch(signIn, xboxUsers);
            _controllers = controllers;
            _controllerNotice = new ControllerNotice(controllers, text, ui.NoticeParent);

            // Unity's events of the console's game life cycle, or Windows' notices of sleep and wake,
            // come last, so that an event finds every part of the suspend joined.
            // A console player makes no registration for Windows' notices, and it has no fake sleep.
            if (console is not null)
            {
                console.Listen();
                LifecycleOutcomes.ConsoleEventsListening(console.IsConstrained);
            }
            else if (sleepNotices is not null)
            {
                var windowsNotices = new WindowsSleepNotices(sleepNotices);
                _sleepNotices = windowsNotices;
                LifecycleOutcomes.SleepNoticesRegistered(windowsNotices.State, windowsNotices.Code);
                development?.SleepNoticesRegistered(sleepNotices);
            }

            // A player in batch mode has no frame to capture, so a log reader judges its run from the lines only.
            if (Application.isBatchMode)
            {
                PlatformOutcomes.BatchMode();
            }

            if (development?.ShowFirstScreen(gameObject, stack, screens, gate, play, practiceMode) == true)
            {
                return;
            }

            stack.Push(screens.AcquireUser());
        }

        private void Update()
        {
            _settingsEffects?.StepWindow();
            _development?.FrameBegun();
            var now = TimeSpan.FromSeconds(Time.realtimeSinceStartupAsDouble);

            // The quit drain counts its deadline in every frame,
            // also while the game is suspended, so a quit always ends in time.
            _quitDrain?.Update(now);

            // Windows' notice of the wake and the key that tests the suspend can resume the game,
            // so the PC's source runs while the game is suspended too.
            // A console's events come from Unity between the frames, so its source needs no update.
            _pc?.Update();

            // A console runs no frame while the game is suspended. On PC, frames still run then, so the services wait.
            if (_lifecycle is { IsSuspended: true })
            {
                _development?.FrameEnded();
                return;
            }

            _development?.GdkStepping();

            // The GDK callbacks run first, so the XBOX user,
            // the PlayFab adapter and the sign-in services see their results in the same frame.
            _hosts?.Runtime.DispatchCompletions();
            _hosts?.XboxUsers.Update();
            _development?.KitStepping();
            _hosts?.PlayFab.Pump();
            _connectivity?.Update(now);
            _development?.ConnectionUpdated(now);

            // After the connection's update, so a return of the connection reports again in the same frame.
            _achievementReports?.Update(now);
            _development?.AchievementsUpdated();

            // After a resume, its steps run after the PlayFab adapter's first pump,
            // which ends the online sessions that the suspend dropped.
            _lifecycle?.Update();

            // Online play before the sign-in services, so the online
            // account sees the end of the online exit in the same frame.
            _online?.Update();

            // The development quick runs read the flows after their update,
            // and ask the play flow before its runner takes the requests of the frame.
            _development?.OnlineUpdated(now);

            // The deadlines of the online sign-in count in real time, as the time limits of the PlayFab adapter do.
            _signIn?.Update(now);

            // A read of the leaderboard gets its answer here,
            // before the screens read input, and the posts of the scores move on.
            _leaderboards?.Update();

            // After the sign-in services, so the cloud copy of the saves
            // sees the player and the PlayFab sign-in of this frame.
            _cloudSaves?.Update();

            // After the sign-in services, so a new player starts the presence of the controller in the same frame.
            _controllers?.Update();

            // After the sign-in services, so a kept invitation sees the sign-in and the saves of this frame,
            // and before the play flow, which ends Practice for it in the same frame.
            _invitations?.Update();

            _onlineScreens?.Update();
            _quickMatchScreens?.Update();

            // After the sign-in services, so a play screen that changes now sees their results of this frame.
            _play?.Update();
            _development?.PlayUpdated();

            // After the play flow, so the player's presence follows the play of this frame.
            _presence?.Update();

            // After the play flow, so the progress of an invitation takes the place of the play
            // screens in the frame that closed them, and the main menu takes no input between them.
            _invitationScreens?.Update();

            // After the flow transitions, before the Options shortcut reads input.
            _saveFailures?.Update();
            _unregisteredCopy?.Update();
            _optionsAccess?.Update();
            _development?.FrameEnded();
        }

        private void OnDestroy()
        {
            var end = Stopwatch.StartNew();

            try
            {
                // The end of the game raises no change of the account, and nothing should react to one now.
                _accountReactions?.Dispose();
                _invitations?.Dispose();
                _quitDrain?.Dispose();

                // Unity's events of the console's game life cycle stop reaching the game, so Unity ends a later
                // suspend by itself. Windows sends no more notice of a sleep, and the fake notices stop. The end of
                // the game is no suspend, and the next Play Mode session in the Editor finds the audio as it was.
                _console?.Dispose();
                _sleepNotices?.Dispose();
                _development?.EndOfGame();
                _lifecycle?.Dispose();
                _pc?.Dispose();
                _focus?.Dispose();
                _audio?.Reset();
                _settingsEffects?.Dispose();

                // The privilege windows that wait never open.
                // A window that is open stays the platform's until its callback.
                _online?.EndOfGame();

                // One line counts the presence's writes to XBOX services,
                // and the presence's adapter drops the answers that are left.
                _presence?.EndOfGame();

                // A read or a post of the leaderboard that runs goes on in PlayFab, and its answer is dropped.
                _leaderboards?.Dispose();

                // A request of the cloud copy that runs goes on in PlayFab, and its answer is dropped.
                _cloudSaves?.Dispose();

                // The play flow ends before the screens, so its match lets go of the input actions
                // before they go, and its last counts of the sounds reach the audio lines.
                _play?.Dispose();
                _development?.PlayEnded();
                _audioOutput?.Dispose();

                _controllerNotice?.Dispose();
            }
            finally
            {
                // The sign-ins end before the PlayFab adapter stops, because no update follows and the online account
                // signs the player out of PlayFab. The online services stop also when a step above throws,
                // because this session owns the Gaming Runtime until they have stopped.
                try
                {
                    if (_signIn is { } signIn)
                    {
                        signIn.Online.AccountChanged -= CloseOptionsForAccountChange;
                    }

                    DisposeScreens();
                }
                finally
                {
                    try
                    {
                        _signIn?.Shutdown();
                    }
                    finally
                    {
                        _development?.OnlineServicesStopping();
                        StopOnlineServices();
                        PlatformOutcomes.QuitDone(end.Elapsed);

                        // Last: after a stop that kept the runtime open, a Windows player's process ends here, at once.
                        _hosts?.EndIfRuntimeKept();
                    }
                }
            }
        }

        private void DisposeScreens()
        {
            try
            {
                _stack?.Dispose();
            }
            finally
            {
                _optionsAccess?.Dispose();
                _optionsAccess = null;
                _onlineScreens = null;
                _quickMatchScreens = null;
                _invitationScreens = null;

                try
                {
                    _menuAudio?.Dispose();
                }
                finally
                {
                    try
                    {
                        _ui?.Dispose();
                    }
                    finally
                    {
                        try
                        {
                            _actions?.Dispose();
                        }
                        finally
                        {
                            _fonts?.Dispose();
                        }
                    }
                }
            }
        }

        private void CloseOptionsForAccountChange(AccountChange change)
        {
            if (change == AccountChange.SigningOut)
            {
                _optionsAccess?.Close();
            }
        }

        private SuspendStepResult CloseOptionsForSuspend()
        {
            _optionsAccess?.Close();
            return SuspendStepResult.Done("any open Options popup closed before the saves commit");
        }

        /// <summary>
        /// Stops the PlayFab adapter first, and then XBOX services,
        /// the XBOX user and the Gaming Runtime (<see cref="PlatformHosts"/>).
        /// </summary>
        private void StopOnlineServices()
        {
            // The stop of XBOX services can run after Unity has
            // destroyed this component, so it keeps its own references.
            var achievementReports = _achievementReports;
            var xboxServices = _xboxServices;
            _hosts?.Stop(() => StopXboxServices(achievementReports, xboxServices));
        }

        /// <summary>
        /// Ends XBOX services, before the hosts close the handle of the XBOX user. The achievements manager lets
        /// go of the player first. XBOX services end only now, because the PlayFab adapter's Party owner closes its own
        /// XBOX services contexts in the PlayFab adapter's shutdown; they wait up to 5 s for the answer of their
        /// cleanup.
        /// </summary>
        private static void StopXboxServices(
            XboxAchievementReporter? achievementReports,
            XboxServicesHost? xboxServices)
        {
            achievementReports?.Dispose();

            if (xboxServices is { IsRunning: true })
            {
                var cleanedUp = xboxServices.Cleanup();
                OnlineOutcomes.XboxServicesCleanedUp(cleanedUp, xboxServices.CleanupCode, xboxServices.CleanupDuration);
            }
        }

        /// <summary>
        /// The rules of every match, Practice and online: Deathmatch. In development builds and the Editor,
        /// <c>--match-seconds</c> gives each match a shorter time limit, so that a run with no person at the screen
        /// reaches the end of a match. Online, only the host's match director ends a match at its time limit,
        /// so the host's value decides for every player; each player's lobby and clock show the player's own value.
        /// </summary>
        private static GameModeConfig MatchRules(IDevelopmentStartup? development)
            => development?.MatchRules(TuningLibrary.Deathmatch) ?? TuningLibrary.Deathmatch;

        /// <summary>
        /// The step of a suspend for the play flow: it ends, and with it a match that runs,
        /// as every match ends at a suspend. The flow runs Practice, or the lobby and the
        /// matches of an online session, which the online sessions retired before it.
        /// After the resume, the screens start again from the main menu or the sign-in screen.
        /// </summary>
        private static SuspendStepResult EndPlayForSuspend(PlayFlowRunner play)
        {
            if (!play.IsRunning)
            {
                return SuspendStepResult.Done("no play flow ran");
            }

            var matchRan = play.HasMatch;
            play.EndPlay();
            return matchRan
                ? SuspendStepResult.MatchEnded("the match of the play flow ended")
                : SuspendStepResult.Done("no match ran, and the play flow closed its lobby");
        }

        /// <summary>
        /// The step of the sleep of a PC for the play flow. An online session ends, as at a suspend,
        /// because the network goes away. A Practice match pauses, and it goes on after the wake.
        /// </summary>
        private static SuspendStepResult EndPlayForSleep(PlayFlowRunner play)
        {
            if (!play.IsRunning)
            {
                return SuspendStepResult.Done("no play flow ran");
            }

            if (!play.RunsPractice)
            {
                return EndPlayForSuspend(play);
            }

            play.PauseForSleep();
            LifecycleOutcomes.PracticePaused();
            return SuspendStepResult.Done("Practice pauses until the wake");
        }

        /// <summary>
        /// The step of a resume for the play flow: a Practice match that the sleep of a PC paused goes on.
        /// </summary>
        private static void ResumePracticeAfterSleep(PlayFlowRunner play)
        {
            if (!play.IsPausedForSleep)
            {
                return;
            }

            play.ResumeAfterSleep();
            LifecycleOutcomes.PracticeResumed();
        }

        /// <summary>
        /// Loads the settings of <paramref name="player"/> when the main menu opens for the player:
        /// after each sign-in and each resume, as Godot loads them with the saves.
        /// The log says when the saves could not give them, never what they hold.
        /// </summary>
        private static void LoadSettings(SettingsStore store, SignInServices signIn, PlatformUser player)
        {
            switch (store.Load(player, signIn.ReadySavesOf(player)))
            {
                case SettingsLoad.Unreadable:
                    Debug.LogWarning(
                        "NetRumble settings: the saved settings have another form, so the player has the defaults, "
                            + "and the next save replaces them.");
                    break;

                case SettingsLoad.NotRead:
                    Debug.LogWarning(
                        "NetRumble settings: the player's saves were not ready, or the saved settings could not be "
                            + "read, so the player has the defaults, and no change of them is saved until the next "
                            + "sign-in.");
                    break;
            }
        }

        /// <summary>
        /// Loads the achievement counters of <paramref name="player"/> when the main menu opens for the player:
        /// after each sign-in and each resume, as Godot loads them with the saves.
        /// The log says when the saves could not give them, never what they hold.
        /// </summary>
        private static void LoadAchievements(AchievementStore store, SignInServices signIn, PlatformUser player)
        {
            switch (store.Load(player, signIn.ReadySavesOf(player)))
            {
                case AchievementLoad.Unreadable:
                    Debug.LogWarning(
                        "NetRumble achievements: "
                            + "the saved achievement counters have another form, so they start from 0, "
                            + "and the next save replaces them.");
                    break;

                case AchievementLoad.NotRead:
                    Debug.LogWarning(
                        "NetRumble achievements: "
                            + "the player's saves were not ready, or the saved achievement counters could not be read, "
                            + "so nothing counts until the next sign-in.");
                    break;
            }
        }

        /// <summary>
        /// The step of a suspend for the PlayFab adapter:
        /// it drops its online sessions at once, and it ends them after the resume.
        /// </summary>
        private static SuspendStepResult SuspendPlayFabAdapter(PlayFabRuntimeHost playFab)
        {
            var suspended = playFab.Suspend();
            LifecycleOutcomes.PlayFabAdapterSuspended(suspended);
            return SuspendStepResult.Done(suspended.Succeeded
                ? "The PlayFab adapter dropped its online sessions, and it ends them in its first pump after the resume"
                : "The PlayFab adapter did not take the suspend. Its status is " + suspended.Status);
        }

        /// <summary>
        /// A new row of the signed-in player for a new match network: the player's name and claimed Xbox ID,
        /// as Godot sends them, and the ship's colour and style from the player's settings, as Godot's local player
        /// takes them from the profile. A host gives a newcomer whose colour another player has the first free colour.
        /// </summary>
        private static PlayerState LocalPlayerRow(SignInServices signIn, PlayerSettings settings)
        {
            var player = signIn.SignedInPlayer;
            return new PlayerState
            {
                DisplayName = player?.DisplayName ?? string.Empty,
                XboxUserId = player?.XboxUserId ?? string.Empty,
                ShipColorId = settings.ShipColour,
                ShipStyleId = settings.ShipStyle,
            };
        }

        /// <summary>The code of a new hosted match, from the random numbers of the system's cryptography.</summary>
        private static JoinCode NewJoinCode()
        {
            var bytes = new byte[JoinCode.Length];

            using (var random = RandomNumberGenerator.Create())
            {
                random.GetBytes(bytes);
            }

            return JoinCode.FromRandomBytes(bytes);
        }

        /// <summary>
        /// The session ID of a new private match of a full Quick Match group:
        /// 16 bytes from the random numbers of the system's cryptography, new for each private match.
        /// </summary>
        private static GroupSessionId NewSessionId()
        {
            var bytes = new byte[16];

            using (var random = RandomNumberGenerator.Create())
            {
                random.GetBytes(bytes);
            }

            return new GroupSessionId(BitConverter.ToUInt64(bytes, 0), BitConverter.ToUInt64(bytes, 8));
        }
    }
}
