// The seam between the start-up and its development tools, which only development builds and the Editor compile.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab;
using NetRumble.Adapters.Xbox;
using NetRumble.Core.Diagnostics;
using NetRumble.Core.Matchmaking;
using NetRumble.Core.Online;
using NetRumble.Core.Tuning;
using NetRumble.Game.Audio;
using NetRumble.Game.Profile;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Leaderboards;
using NetRumble.Platform.Networking;
using NetRumble.Screens;
using NetRumble.Screens.Flow;
using NetRumble.Screens.Online;
using UnityEngine;
using PlayMode = NetRumble.Screens.Menus.PlayMode;

namespace NetRumble.Startup
{
    /// <summary>
    /// The start-up's development tools: the arguments that only development builds read, their checks and lines, and
    /// the parts of the start-up that a development run can change. <see cref="GameBootstrap"/> calls each member at
    /// one fixed point of its start-up, its frame and its end, so the order of the log lines stays the same.
    /// </summary>
    internal interface IDevelopmentStartup
    {
        /// <summary>The trace of the Party messages of each online session.</summary>
        IMatchDiagnostics SessionTrace { get; }

        /// <summary>The trace of the checks of a hosted session's lobby.</summary>
        IHostedSessionDiagnostics LobbyTrace { get; }

        /// <summary>The trace of the move of each Quick Match into its match.</summary>
        IQuickMatchDiagnostics MoveTrace { get; }

        /// <summary>Called right after the Gaming Runtime's start.</summary>
        void RuntimeStarted(GamingRuntimeHost runtime);

        /// <summary>
        /// Makes the PlayFab adapter's host of a development run, or gives null for the usual host.
        /// </summary>
        PlayFabRuntimeHost? CreatePlayFab(GamingRuntimeHost runtime, XboxUsers xboxUsers);

        /// <summary>
        /// Gives the gate of the connection that the game reads: the PlayFab adapter's, or a simulated outage over it.
        /// </summary>
        IConnectivity Connectivity(KitConnectivity kit, TimeSpan now);

        /// <summary>
        /// Called right after the start-up read its arguments. It logs what the development build does not use.
        /// </summary>
        void ArgumentsRead(StartupArguments arguments);

        /// <summary>
        /// Called right after the fonts of the screens exist. It checks that they can draw every text.
        /// </summary>
        void FontsMade(GameFonts fonts);

        /// <summary>
        /// Gives the privileges that online play checks, which a development run can change.
        /// </summary>
        IPlayerPrivileges Privileges(IPlayerPrivileges privileges);

        /// <summary>Gives the matchmaking queue of Quick Match that the command line chooses.</summary>
        string QuickMatchQueue(string defaultQueue, string fourPlayersQueue);

        /// <summary>Starts the multiplayer side, which a development run can change.</summary>
        PlayFabMultiplayerStart StartMultiplayer(
            PlayFabRuntimeHost playFab,
            XboxServicesHost xboxServices,
            PlayFabMultiplayerSettings settings,
            IMonotonicClock clock,
            out PlayFabMultiplayer? multiplayer);

        /// <summary>
        /// Makes the online account, which a development run can change.
        /// </summary>
        OnlineAccount CreateOnlineAccount(
            TitleCheck titleCheck,
            XboxUsers xboxUsers,
            PlayFabRuntimeHost playFab,
            XboxGameSaves saves,
            IOnlineExit onlineExit,
            IConnectivity connectivity);

        /// <summary>
        /// Gives the rules of every match, with a shorter time limit when the command line asks for one.
        /// </summary>
        GameModeConfig MatchRules(GameModeConfig rules);

        /// <summary>Gives the rules of Host Match, which a development run can change.</summary>
        GameModeConfig HostMatchMode(GameModeConfig matchRules);

        /// <summary>Called right after online play started.</summary>
        void OnlineStarted(OnlinePlay online, SignInServices signIn);

        /// <summary>
        /// Gives the mask of the players' names and pictures that the command line asks for, or null for none.
        /// </summary>
        IIdentityMask? CreateIdentityMask(Func<PlatformUser?> signedInPlayer);

        /// <summary>
        /// Makes the outputs of each match, with the audio lines, the breadcrumbs and the line of the lights.
        /// </summary>
        MatchOutputs CreateMatchOutputs(
            AudioMix mix,
            MatchHistoryStore history,
            AchievementStore achievements,
            IScorePoster scores);

        /// <summary>
        /// Called once the play flow and the screens of Host Match and Quick Match exist.
        /// </summary>
        void PlayScreensMade(
            PlayFlowRunner play,
            OnlineScreens onlineScreens,
            QuickMatchScreens quickMatchScreens,
            PlayGate gate,
            AchievementTracker achievements,
            XboxAchievementReporter achievementReports,
            Func<JoinCode> newJoinCode);

        /// <summary>Called once the router of invitations exists, or null without online play.</summary>
        void InvitationsMade(InviteRouter? invitations);

        /// <summary>Called first when the main menu shows.</summary>
        void MainMenuShowing();

        /// <summary>Called right after the line of the main menu.</summary>
        void MainMenuShown(PlatformUser player);

        /// <summary>Called right after online play started to load the PlayFab Multiplayer library's file.</summary>
        void LibraryLoadAsked();

        /// <summary>Called last when the main menu shows.</summary>
        void MainMenuReady(PlatformUser player);

        /// <summary>Called when the main menu shows, after the router of invitations.</summary>
        void InvitationsMainMenuShown();

        /// <summary>
        /// Called on PC right after its source of the process events exists. It gives that source the F9 test key.
        /// </summary>
        void PcLifecycleMade(PcLifecycle lifecycle);

        /// <summary>Called before the resume's route to the screens joins the resume.</summary>
        void ResumeJoining(GameLifecycle lifecycle);

        /// <summary>Called on PC once Windows' notices of sleep and wake are registered.</summary>
        void SleepNoticesRegistered(SleepNoticeQueue sleepNotices);

        /// <summary>
        /// Shows the first screen that the command line chooses, or gives false when the player chooses.
        /// </summary>
        bool ShowFirstScreen(
            GameObject host,
            ScreenStack stack,
            GameScreens screens,
            PlayGate gate,
            PlayFlowRunner play,
            PlayMode practiceMode);

        /// <summary>Called first in each frame.</summary>
        void FrameBegun();

        /// <summary>Called before the GDK callbacks run.</summary>
        void GdkStepping();

        /// <summary>Called before the PlayFab adapter's pump.</summary>
        void KitStepping();

        /// <summary>Called after the update of the connection.</summary>
        void ConnectionUpdated(TimeSpan now);

        /// <summary>Called after the update of the achievement reports.</summary>
        void AchievementsUpdated();

        /// <summary>Called after the update of online play, before the sign-in services.</summary>
        void OnlineUpdated(TimeSpan now);

        /// <summary>Called after the play flow's update.</summary>
        void PlayUpdated();

        /// <summary>Called last in each frame, and in a frame that the suspend skips.</summary>
        void FrameEnded();

        /// <summary>Called at the end of the game, with the stop of the process events.</summary>
        void EndOfGame();

        /// <summary>Called after the play flow ended at the end of the game.</summary>
        void PlayEnded();

        /// <summary>Called right before the online services stop.</summary>
        void OnlineServicesStopping();
    }

    /// <summary>
    /// Makes the start-up's development tools. The <c>NetRumble.Development.Startup</c> assembly registers them. Only
    /// development builds and the Editor compile that assembly.
    /// </summary>
    internal static class DevelopmentStartups
    {
        private static Func<IDevelopmentStartup>? s_create;

        /// <summary>
        /// Registers how to make the tools. <c>NetRumble.Development.Startup</c> calls it before the first scene loads.
        /// A later call replaces an earlier one.
        /// </summary>
        public static void Register(Func<IDevelopmentStartup> create)
            => s_create = create ?? throw new ArgumentNullException(nameof(create));

        /// <summary>Makes the tools, or gives null when no assembly registered them: in a release build.</summary>
        public static IDevelopmentStartup? Create() => s_create?.Invoke();
    }
}
