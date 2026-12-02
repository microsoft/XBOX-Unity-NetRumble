// The start-up's development tools: the options of a development player, the checks and the development lines.
#nullable enable

using System;
using NetRumble.Adapters.PlayFab;
using NetRumble.Adapters.Xbox;
using NetRumble.Core.Diagnostics;
using NetRumble.Core.Matchmaking;
using NetRumble.Core.Online;
using NetRumble.Core.Tuning;
using NetRumble.Development.Practice;
using NetRumble.Game.Audio;
using NetRumble.Game.Profile;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Leaderboards;
using NetRumble.Platform.Networking;
using NetRumble.Screens;
using NetRumble.Screens.Flow;
using NetRumble.Screens.Menus;
using NetRumble.Screens.Online;
using NetRumble.Startup;
using UnityEngine;
using Debug = UnityEngine.Debug;
using PlayMode = NetRumble.Screens.Menus.PlayMode;

namespace NetRumble.Development.Startup
{
    /// <summary>
    /// The start-up's development tools. The arguments <c>--quick-signin</c> and <c>--practice</c> choose the first
    /// screens, <c>--mask-identity</c> masks the players' names, <c>--match-seconds</c> gives each match a shorter time
    /// limit, and <c>--simulate-offline</c> makes the game act as if the device had no network for a while.
    /// The tools also check the fonts, give F9 on PC, and write the audio lines, the line of the lights and the lines
    /// of the chat.
    /// </summary>
    internal sealed class DevelopmentStartup : IDevelopmentStartup
    {
        private IConnectivity? _connectivity;
        private SimulatedOutage? _simulatedOutage;
        private StartupArguments? _arguments;
        private SignInServices? _signIn;
        private AudioOutcomes? _audioOutcomes;
        private SuspendTestKey? _suspendTestKey;

        public IMatchDiagnostics SessionTrace => NullMatchDiagnostics.Instance;

        public IHostedSessionDiagnostics LobbyTrace => NullHostedSessionDiagnostics.Instance;

        public IQuickMatchDiagnostics MoveTrace => NullQuickMatchDiagnostics.Instance;

        private StartupArguments Arguments
            => _arguments ?? throw new InvalidOperationException("The start-up has not read its arguments yet.");

        public void RuntimeStarted(GamingRuntimeHost runtime)
        {
        }

        public PlayFabRuntimeHost? CreatePlayFab(GamingRuntimeHost runtime, XboxUsers xboxUsers) => null;

        // A development run can make the gate say "no network" for a while after the start, for every part of the game.
        public IConnectivity Connectivity(KitConnectivity kit, TimeSpan now)
        {
            _simulatedOutage = SimulatedOutage.FromCommandLine(kit, now);
            _connectivity = (IConnectivity?)_simulatedOutage ?? kit;
            return _connectivity;
        }

        public void ArgumentsRead(StartupArguments arguments)
        {
            _arguments = arguments;
            WarnUnused(arguments);
        }

        public void FontsMade(GameFonts fonts) => FontCheck.Run(fonts, PlatformOutcomes.FontsChecked);

        public IPlayerPrivileges Privileges(IPlayerPrivileges privileges) => privileges;

        public string QuickMatchQueue(string defaultQueue, string fourPlayersQueue) => defaultQueue;

        public PlayFabMultiplayerStart StartMultiplayer(
            PlayFabRuntimeHost playFab,
            XboxServicesHost xboxServices,
            PlayFabMultiplayerSettings settings,
            IMonotonicClock clock,
            out PlayFabMultiplayer? multiplayer)
            => PlayFabMultiplayer.Start(playFab, xboxServices, settings, clock, out multiplayer);

        public OnlineAccount CreateOnlineAccount(
            TitleCheck titleCheck,
            XboxUsers xboxUsers,
            PlayFabRuntimeHost playFab,
            XboxGameSaves saves,
            IOnlineExit onlineExit,
            IConnectivity connectivity)
            => new OnlineAccount(titleCheck, xboxUsers, playFab, saves, onlineExit, connectivity);

        public GameModeConfig MatchRules(GameModeConfig rules)
            => Arguments.MatchSeconds is { } seconds ? rules.WithTimeLimit(seconds) : rules;

        public GameModeConfig HostMatchMode(GameModeConfig matchRules) => matchRules;

        public void OnlineStarted(OnlinePlay online, SignInServices signIn)
        {
            _signIn = signIn;

            // One line for each row of the chat log and of the captions, and for each phrase of the
            // captions that did not reach the game. Never the text, the sender or a count of characters.
            if (online.ScreenParts?.Chat is { } chat)
            {
                chat.RowShown += local => OutcomeLog.Write(
                    OnlineOutcomes.ChatArea,
                    "log",
                    "row-shown",
                    OutcomeFact.Word("from", local ? "local" : "other"));
                chat.CaptionShown += notice => OutcomeLog.Write(
                    OnlineOutcomes.ChatArea,
                    "captions",
                    "row-shown",
                    OutcomeFact.Word("kind", notice ? "notice" : "phrase"));
            }

            if (online.Multiplayer is { } multiplayer)
            {
                multiplayer.CaptionDropped += reason => OutcomeLog.Write(
                    OnlineOutcomes.ChatArea,
                    "captions",
                    "phrase-dropped",
                    OutcomeFact.Word("reason", OutcomeLog.WordOf(reason.ToString())));
            }
        }

        public IIdentityMask? CreateIdentityMask(Func<PlatformUser?> signedInPlayer)
            => Arguments.MasksIdentity ? new IdentityMask() : null;

        // The audio lines say whether Unity's audio runs, which levels the mix has, and which sounds played.
        // Each match also writes its breadcrumbs, and the line of the lights says how many passing lights it used.
        public MatchOutputs CreateMatchOutputs(
            AudioMix mix,
            MatchHistoryStore history,
            AchievementStore achievements,
            IScorePoster scores)
        {
            var audioOutcomes = new AudioOutcomes(mix);
            _audioOutcomes = audioOutcomes;
            audioOutcomes.WriteStart();
            return new MatchOutputs(
                new MatchAudio(mix, audioOutcomes),
                new PracticeDiagnostics(),
                new RenderOutcomes(),
                new GameplayEffectOutcomes(),
                history,
                achievements,
                scores);
        }

        public void PlayScreensMade(
            PlayFlowRunner play,
            OnlineScreens onlineScreens,
            QuickMatchScreens quickMatchScreens,
            PlayGate gate,
            AchievementTracker achievements,
            XboxAchievementReporter achievementReports,
            Func<JoinCode> newJoinCode)
        {
        }

        public void InvitationsMade(InviteRouter? invitations)
        {
        }

        public void MainMenuShowing()
        {
        }

        public void MainMenuShown(PlatformUser player)
        {
        }

        public void LibraryLoadAsked()
        {
        }

        public void MainMenuReady(PlatformUser player)
        {
        }

        public void InvitationsMainMenuShown()
        {
        }

        public void PcLifecycleMade(PcLifecycle lifecycle)
        {
            _suspendTestKey = new SuspendTestKey();
            lifecycle.UseTestKey(_suspendTestKey.WasPressedThisFrame);
        }

        public void ResumeJoining(GameLifecycle lifecycle)
        {
        }

        public void SleepNoticesRegistered(SleepNoticeQueue sleepNotices)
        {
        }

        public bool ShowFirstScreen(
            GameObject host,
            ScreenStack stack,
            GameScreens screens,
            PlayGate gate,
            PlayFlowRunner play,
            PlayMode practiceMode)
        {
            var arguments = Arguments;
            var signIn = _signIn ?? throw new InvalidOperationException("The sign-in services do not exist yet.");
            ReportMaskIdentity(arguments);

            var quickStart = QuickStartOf(
                arguments,
                signIn.PlatformRoute,
                GamePlayModes.Practice(gate, play.StartPracticeReady));

            if (quickStart is null)
            {
                return false;
            }

            host.AddComponent<QuickStartAfterSplash>().Show(stack, screens.AcquireUser(quickStart));
            return true;
        }

        public void FrameBegun()
        {
        }

        public void GdkStepping()
        {
        }

        public void KitStepping()
        {
        }

        public void ConnectionUpdated(TimeSpan now) => _simulatedOutage?.Update(now);

        public void AchievementsUpdated()
        {
        }

        public void OnlineUpdated(TimeSpan now)
        {
        }

        public void PlayUpdated()
        {
        }

        public void FrameEnded()
        {
        }

        public void EndOfGame() => _suspendTestKey?.Dispose();

        // After the play flow, so the last counts of the sounds reach the audio lines.
        public void PlayEnded() => _audioOutcomes?.Dispose();

        public void OnlineServicesStopping()
        {
        }

        /// <summary>
        /// Writes whether the screens mask identities, before the first screen, because the screens can show a player's
        /// name from then on.
        /// </summary>
        internal static void ReportMaskIdentity(StartupArguments arguments)
            => OutcomeLog.Write(PlatformOutcomes.StartupArea, "mask-identity", arguments.MasksIdentity ? "on" : "off");

        /// <summary>
        /// The player's first choices that the command line makes: the platform's sign-in and then the main menu with
        /// <c>--quick-signin</c>, or the platform's sign-in and Practice with <c>--practice</c>, whose Practice makes
        /// the player ready in its first lobby, so that its first match starts with no key. Null when the player
        /// chooses.
        /// </summary>
        /// <param name="arguments">The start-up's arguments.</param>
        /// <param name="platformRoute">The platform's way to sign in.</param>
        /// <param name="readyPracticeMode">The Practice of <c>--practice</c>,
        /// which makes the player ready in its first lobby.</param>
        internal static QuickStart? QuickStartOf(
            StartupArguments arguments,
            SignInRoute platformRoute,
            PlayMode readyPracticeMode)
        {
            if (arguments.QuickSignIn)
            {
                return QuickStart.ThenMainMenu(platformRoute);
            }

            return arguments.StartsPractice ? new QuickStart(platformRoute, readyPracticeMode) : null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Register() => DevelopmentStartups.Register(() => new DevelopmentStartup());

        /// <summary>
        /// Logs each start-up argument that a development build does not use, without its value, because it comes from
        /// outside the game.
        /// </summary>
        private static void WarnUnused(StartupArguments arguments)
        {
            if (arguments.RefusedMatchSeconds)
            {
                Debug.LogWarning(
                    $"NetRumble start-up: {StartupArguments.MatchSecondsArgument} needs a whole number of seconds from {StartupArguments.ShortestMatchSeconds} to {StartupArguments.LongestMatchSeconds}, so the matches keep their own time limit.");
            }

            if (arguments.QuickSignIn && arguments.StartsPractice)
            {
                Debug.LogWarning(
                    $"NetRumble start-up: {StartupArguments.QuickSignInArgument} and {StartupArguments.PracticeArgument} both choose the first sign-in, so the start-up uses {StartupArguments.QuickSignInArgument}.");
            }
        }
    }
}