// Runs the play flow: it starts the session, shows the screen its state asks for, and ends it when the player leaves.
// Ported from Godot NetRumble main_menu_screen.gd,
// lobby_screen.gd and gameplay_screen.gd.
#nullable enable

using System;
using NetRumble.Core.Tuning;
using NetRumble.Game.Gameplay;
using NetRumble.Game.Input;
using NetRumble.Platform.Identity;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Gameplay;
using NetRumble.Screens.Lobby;
using NetRumble.Screens.Online;
using NetRumble.Screens.Options;
using NetRumble.Text;
using UnityEngine;

namespace NetRumble.Screens.Flow
{
    /// <summary>
    /// Runs the play flow of the game: it starts Practice for the signed-in player, the online session
    /// of Host Match or Join Match once its opening has ended, or a Quick Match once its group opened,
    /// shows the screen that the flow's state asks for, and ends the flow when the player leaves.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The play screens sit over the main menu, as Godot NetRumble pushes its lobby there. The lobby
    /// shows first. When the flow goes to a match, the match screen takes the lobby's place, and after
    /// the results the lobby takes the match screen's place again. Each change also closes the popups
    /// of the screen that goes, such as a question or a menu. When the player leaves, the play screens
    /// close, and the main menu shows again, with the focus back on the row that started the flow. When
    /// other code closes the play screens, for example to show the sign-in screen, the flow ends in the
    /// next update, and the player leaves an online session that still runs.
    /// </para>
    /// <para>
    /// An online session can also end by itself, for example when the host leaves or a Quick Match
    /// group closes. Then the play screens close, and a notice over the main menu says why, as Godot
    /// NetRumble's "Disconnected" dialog does. The player's own leave shows no notice.
    /// </para>
    /// <para>
    /// Each flow loads the game content when it starts. When the content does not load, no flow starts:
    /// a failure notice over the main menu says that the match cannot start, the log names the file,
    /// and the player leaves an online session. The content, the sounds and the match host live under
    /// one object, which goes with the flow. The sounds play at the levels of the start-up's mix, and
    /// report their counts to its evidence.
    /// </para>
    /// <para>
    /// Call <see cref="Update"/> once a frame, before the screens read input. The flow takes the
    /// requests of the last frame and the end of a match there, and this runner changes the screens
    /// there, so a new screen takes no input in the frame that showed it.
    /// </para>
    /// <para>
    /// Each match of the flow that ends with results goes to the top of the signed-in player's match
    /// history, in the player's saves, Practice too (<see cref="MatchRecorder"/>). The player's
    /// achievement counters count what the local player does in each match, and keep each match that
    /// ends with results (<see cref="AchievementFeed"/>). Each online match that ends with results
    /// posts the local player's final score to the game's leaderboard; Practice never posts
    /// (<see cref="ScorePostFeed"/>).
    /// </para>
    /// <para>
    /// The lobby starts from the player's settings, and each choice of the lobby goes back into them.
    /// After each change of the flow, the runner saves the settings that changed, as Godot saves each choice at once.
    /// </para>
    /// <para>
    /// While the game is constrained, a Practice match freezes, because Practice is offline
    /// (<see cref="SetConstrained"/>). When the online player's account signs out, or the game is
    /// suspended, the play ends (<see cref="EndPlay"/>): the match and the flow end, and the play
    /// screens close over the main menu. When a PC sleeps, an online session ends in the same way,
    /// but a Practice match only freezes, and it goes on after the wake (<see cref="PauseForSleep"/>).
    /// </para>
    /// <para>
    /// The start-up gives the rules of every match. In development builds and the Editor, the quick
    /// start of <c>--practice</c> starts Practice with <c>StartPracticeReady</c>, which makes the local
    /// player ready in the first lobby, so the first match starts with no person at the keys.
    /// </para>
    /// </remarks>
    public sealed class PlayFlowRunner : IDisposable
    {
        private const string SessionObjectName = "NetRumble Play";

        private readonly ScreenStack _stack;
        private readonly GameInputActions _actions;
        private readonly MatchOutputs _outputs;
        private readonly GameModeConfig _rules;
        private readonly PlayerOptions _options;
        private readonly Func<int> _seeds;
        private GameObject? _sessionObject;
        private MatchStage? _stage;
        private PlayFlow? _flow;
        private MatchRecorder? _recorder;
        private AchievementFeed? _achievements;
        private ScorePostFeed? _scores;
        private IOnlinePlaySession? _online;
        private PlayFlowScreen? _shown;
        private bool _constrained;
        private bool _pausedForSleep;
        private PlayFlowState _shownState = PlayFlowState.Lobby;
        private bool _matchWasRunning;

        /// <param name="stack">The screens. The play screens go on top of the main menu.</param>
        /// <param name="actions">The game's input actions:
        /// the lobby reads the Menu actions, and a match the Match actions.</param>
        /// <param name="outputs">Where the matches send their output: the sound at the levels of the mix,
        /// its counts, the breadcrumbs, and the counts of the passing lights.</param>
        /// <param name="rules">The rules of every Practice match: Deathmatch,
        /// with a shorter time limit when a development run asks for one.</param>
        /// <param name="options">The player's settings and controls:
        /// the lobby starts from them, and the game menu shows them.</param>
        /// <param name="seeds">Gives a new random seed for the effects
        /// and for each match, so the flow reads no clock.</param>
        public PlayFlowRunner(
            ScreenStack stack,
            GameInputActions actions,
            MatchOutputs outputs,
            GameModeConfig rules,
            PlayerOptions options,
            Func<int> seeds)
        {
            _stack = stack ?? throw new ArgumentNullException(nameof(stack));
            _actions = actions ?? throw new ArgumentNullException(nameof(actions));
            _outputs = outputs ?? throw new ArgumentNullException(nameof(outputs));
            _rules = rules ?? throw new ArgumentNullException(nameof(rules));
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _seeds = seeds ?? throw new ArgumentNullException(nameof(seeds));
        }

        /// <summary>True while a play flow runs: its lobby, a match or its results.</summary>
        public bool IsRunning => _flow != null;

        /// <summary>True while the play flow runs Practice, not an online session.</summary>
        public bool RunsPractice => _flow != null && _online is null;

        /// <summary>
        /// True while the flow has a match: from the start of a match until the flow is back in the lobby.
        /// </summary>
        public bool HasMatch => _flow?.Match != null;

        /// <summary>True while the flow's match runs: from the end of its countdown until the match ends.</summary>
        public bool HasRunningMatch => _flow?.Match?.Director.IsRunning == true;

        /// <summary>
        /// True from <see cref="PauseForSleep"/> until <see cref="ResumeAfterSleep"/>, or until the flow ends.
        /// </summary>
        public bool IsPausedForSleep => _pausedForSleep;

        /// <summary>The play flow that runs now, or null.</summary>
        public PlayFlow? Flow => _flow;

        /// <summary>The screen of the play flow that shows now, or null.</summary>
        internal PlayFlowScreen? Shown => _shown;

        /// <summary>The screens. The play screens go on top of the main menu.</summary>
        internal ScreenStack Stack => _stack;

        /// <summary>
        /// Starts Practice for the signed-in player, and shows its lobby over the main menu, or shows why
        /// it cannot start.
        /// </summary>
        /// <exception cref="InvalidOperationException">A play flow runs already.</exception>
        public void StartPractice(PlatformUser player)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            ThrowIfRunning();
            var practice = new PracticeSession(player.DisplayName, _rules, _options.Settings);

            if (!TryMakeStage("NetRumble Practice: ", out var sessionObject, out var stage))
            {
                // Its only choice is Back, and the stack then gives the focus back to the row that started Practice.
                _stack.Push(new FailureNotice(TextId.Practice, FailureMessages.ForContentNotLoaded(), _ => { }));
                return;
            }

            try
            {
                var host = sessionObject.AddComponent<MatchHost>();
                Show(
                    Begin(new PlayFlow(practice, stage, host, _actions.Match, _outputs, _seeds), stage, player),
                    replaceFrom: null);
            }
            catch
            {
                // No lobby shows, so nothing can reach the flow: it ends, and the Practice row can start it again.
                EndFlow();
                throw;
            }
        }

        /// <summary>
        /// Shows the lobby of the online session whose opening has just ended, in place of the screens of its attempt,
        /// from <paramref name="replaceFrom"/> on, over the main menu. When the game content does not load,
        /// the player leaves the session, and a failure notice over the main menu says that the match cannot start.
        /// </summary>
        /// <param name="parts">The parts of online play, whose session runs now.</param>
        /// <param name="player">The signed-in player, whose match history keeps the session's matches.</param>
        /// <param name="title">The title of a failure notice: Host Match or Join Match.</param>
        /// <param name="replaceFrom">The first screen of the attempt, such as the entry of a join code.</param>
        /// <exception cref="InvalidOperationException">A play flow runs already, or no online session runs.</exception>
        internal void StartOnline(OnlinePlayParts parts, PlatformUser player, TextId title, Screen replaceFrom)
        {
            if (parts is null)
            {
                throw new ArgumentNullException(nameof(parts));
            }

            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            if (replaceFrom is null)
            {
                throw new ArgumentNullException(nameof(replaceFrom));
            }

            ThrowIfRunning();
            RunOnline(new OnlinePlaySession(parts, _options.Settings), player, title, replaceFrom);
        }

        /// <summary>
        /// Shows the lobby of the Quick Match whose group has just opened, in place of the screen of its start,
        /// from <paramref name="replaceFrom"/> on, over the main menu. When the game content does not load,
        /// the player leaves the group, and a failure notice over the main menu says that the match cannot start.
        /// </summary>
        /// <param name="parts">The parts of online play, whose Quick Match runs a group now.</param>
        /// <param name="player">The signed-in player, whose match history keeps the Quick Match's matches.</param>
        /// <param name="replaceFrom">The screen of the start.</param>
        /// <exception cref="InvalidOperationException">A play flow runs already, or no Quick Match runs.</exception>
        internal void StartQuickMatch(OnlinePlayParts parts, PlatformUser player, Screen replaceFrom)
        {
            if (parts is null)
            {
                throw new ArgumentNullException(nameof(parts));
            }

            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            if (replaceFrom is null)
            {
                throw new ArgumentNullException(nameof(replaceFrom));
            }

            ThrowIfRunning();
            RunOnline(new QuickMatchSession(parts, _options.Settings), player, TextId.Matchmaking, replaceFrom);
        }

        /// <summary>
        /// Runs the play flow of an online session from now on for <paramref name="player"/>,
        /// and shows its lobby. The flow's end lets go of the session.
        /// </summary>
        private void RunOnline(IOnlinePlaySession online, PlatformUser player, TextId title, Screen replaceFrom)
        {
            _online = online;

            try
            {
                if (!TryMakeStage("NetRumble online play: ", out var sessionObject, out var stage))
                {
                    // Without the content, the player cannot play the session's matches, so the player leaves it.
                    EndFlow();
                    _stack.ReplaceFrom(
                        replaceFrom,
                        new FailureNotice(title, FailureMessages.ForContentNotLoaded(), _ => { }));
                    return;
                }

                var host = sessionObject.AddComponent<MatchHost>();
                Show(
                    Begin(new PlayFlow(online, stage, host, _actions.Match, _outputs, _seeds), stage, player),
                    replaceFrom);
            }
            catch
            {
                // No lobby shows, so nothing can reach the flow: the player leaves the session, and the flow ends.
                EndFlow();
                throw;
            }
        }

        /// <summary>
        /// Runs the flow once a frame. Call it before the screens read input. When other code has closed the play
        /// screens, the flow ends instead.
        /// </summary>
        public void Update()
        {
            var shown = _shown;

            // The screens have moved on without the flow, for example back to the sign-in screen.
            if (shown != null && !_stack.Contains(shown))
            {
                EndFlow();
                return;
            }

            _flow?.Update();

            var running = _flow?.Match?.Director.IsRunning == true;

            if (running && !_matchWasRunning && _shown is { } current)
            {
                _stack.CloseAbove(current);
            }

            _matchWasRunning = running;
        }

        /// <summary>
        /// Ends the flow and its objects, at the end of the game. The screens go with the screen stack.
        /// </summary>
        public void Dispose() => EndFlow();

        /// <summary>
        /// Freezes the flow's match while the game is constrained, and thaws it after, because Practice is offline.
        /// An online match goes on. A match that starts while the game is constrained starts frozen.
        /// </summary>
        public void SetConstrained(bool constrained)
        {
            _constrained = constrained;
            _flow?.SetExternallyPaused(IsHeld);
        }

        /// <summary>
        /// Freezes the flow's Practice match while the PC sleeps, as the constrain does,
        /// so that the match goes on after the wake where it was. A match that starts before the wake starts frozen.
        /// Call it only for Practice: an online session ends at a sleep (<see cref="EndPlay"/>).
        /// </summary>
        /// <exception cref="InvalidOperationException">The flow runs an online session.</exception>
        public void PauseForSleep()
        {
            if (IsRunning && !RunsPractice)
            {
                throw new InvalidOperationException("An online session ends at a sleep; only Practice pauses.");
            }

            _pausedForSleep = true;
            _flow?.SetExternallyPaused(IsHeld);
        }

        /// <summary>
        /// Lets the Practice match that a sleep froze go on after the wake.
        /// The constrain still holds it while it lasts.
        /// </summary>
        public void ResumeAfterSleep()
        {
            _pausedForSleep = false;
            _flow?.SetExternallyPaused(IsHeld);
        }

        /// <summary>
        /// Ends the play flow that runs, if any, so that Practice can start again:
        /// its match ends, and its screens close over the main menu. The game calls it when the online
        /// player's account signs out, and at a suspend, because every match ends at a suspend.
        /// </summary>
        public void EndPlay()
        {
            var shown = _shown;
            _shown = null;

            // The screens close before the flow ends, so none of them acts on a flow that has ended.
            if (shown != null && _stack.Contains(shown))
            {
                _stack.CloseFrom(shown);
            }

            EndFlow();
        }

        /// <summary>
        /// Asks the play flow that runs, if any, to leave for the main menu, as the player's own leave does:
        /// its match ends in the flow's next update, with no message, and its screens close over the main menu.
        /// The join of an invitation ends Practice this way; it ends an online session through the session's own flow.
        /// </summary>
        public void Leave() => _flow?.Leave();

        /// <summary>True while a Practice match must stay frozen: the game is constrained, or the PC sleeps.</summary>
        private bool IsHeld => _constrained || _pausedForSleep;

        /// <summary>
        /// Turns the object off at once, so it neither runs nor draws until Unity destroys it at the end of the frame.
        /// </summary>
        private static void TurnOffAndDestroy(GameObject sessionObject)
        {
            sessionObject.SetActive(false);
            UnityEngine.Object.Destroy(sessionObject);
        }

        private void ThrowIfRunning()
        {
            if (_flow != null)
            {
                throw new InvalidOperationException("A play flow runs already.");
            }
        }

        /// <summary>
        /// Loads the game content under a new object for the flow. False when the content does not load:
        /// the log names the file after <paramref name="logPrefix"/>, and nothing is left behind.
        /// </summary>
        private bool TryMakeStage(string logPrefix, out GameObject sessionObject, out MatchStage stage)
        {
            sessionObject = new GameObject(SessionObjectName);

            try
            {
                stage = MatchStage.Create(sessionObject.transform, _seeds(), _outputs.Audio);
            }
            catch (InvalidOperationException contentMissing)
            {
                TurnOffAndDestroy(sessionObject);
                Debug.LogError(logPrefix + contentMissing.Message);
                stage = null!;
                return false;
            }
            catch
            {
                TurnOffAndDestroy(sessionObject);
                throw;
            }

            UnityEngine.Object.DontDestroyOnLoad(sessionObject);
            _sessionObject = sessionObject;
            _stage = stage;
            return true;
        }

        /// <summary>
        /// Runs <paramref name="flow"/> from now on for <paramref name="player"/>,
        /// and makes the lobby that shows it first.
        /// </summary>
        private PlayFlowScreen Begin(PlayFlow flow, MatchStage stage, PlatformUser player)
        {
            flow.SetExternallyPaused(IsHeld);
            _flow = flow;
            flow.Changed += OnFlowChanged;

            // After the runner's own handler, so the results show before the history writes its save.
            _recorder = new MatchRecorder(flow, player, _outputs.History);

            // After the history, so the counters of a finished match go to the saves after it, as in Godot.
            _achievements = new AchievementFeed(flow, player, _outputs.Achievements);

            // Only an online flow posts its scores to the leaderboard: Practice never does, as in Godot.
            _scores = _online is not null ? new ScorePostFeed(flow, _outputs.Scores) : null;
            return new LobbyScreen(flow, stage.Content, _actions.Menu);
        }

        private void OnFlowChanged()
        {
            if (_flow is { } flow && flow.State != _shownState
                && flow.State is PlayFlowState.Playing or PlayFlowState.Results
                && _shown is GameplayScreen current)
            {
                _stack.CloseAbove(current);
            }

            ShowFlowState();
            _shownState = _flow?.State ?? PlayFlowState.Lobby;
            _options.Save();
        }

        private void ShowFlowState()
        {
            var flow = _flow;
            var shown = _shown;

            if (flow is null || shown is null)
            {
                return;
            }

            if (flow.State == PlayFlowState.Left)
            {
                // Read before the end of the flow, which lets go of the session.
                var hasWords = flow.TryGetEndWords(out var message);
                _shown = null;
                _stack.CloseFrom(shown);
                EndFlow();

                // An online session that ended by itself says why, over the main menu.
                // Its only choice goes back to the menu.
                if (hasWords)
                {
                    _stack.Push(new FailureNotice(TextId.Disconnected, message, _ => { }));
                }

                return;
            }

            if (flow.State == PlayFlowState.Lobby)
            {
                if (shown is LobbyScreen)
                {
                    shown.ShowFlow();
                }
                else
                {
                    Show(new LobbyScreen(flow, _stage!.Content, _actions.Menu), replaceFrom: null);
                }

                return;
            }

            if (shown is GameplayScreen)
            {
                shown.ShowFlow();
                return;
            }

            // The flow makes its match before it leaves the lobby, and keeps it until it returns there.
            var match =
                flow.Match ?? throw new InvalidOperationException("The play flow left the lobby without a match.");
            var screen = new GameplayScreen(flow, match, _actions.Match, _options);
            Show(screen, replaceFrom: null);

            // After the show, never during the build, so a dialog that it opens goes on top of it.
            screen.ShowFlow();
        }

        /// <summary>
        /// Shows a play screen: in place of the play screen that shows; else in place of the screens from
        /// <paramref name="replaceFrom"/> on; else on top.
        /// </summary>
        private void Show(PlayFlowScreen screen, Screen? replaceFrom)
        {
            var shown = _shown;
            _shown = screen;

            if (shown != null)
            {
                _stack.ReplaceFrom(shown, screen);
            }
            else if (replaceFrom != null)
            {
                _stack.ReplaceFrom(replaceFrom, screen);
            }
            else
            {
                _stack.Push(screen);
            }
        }

        private void EndFlow()
        {
            var flow = _flow;
            _flow = null;
            _shown = null;

            // A flow that ends forgets the sleep, so the next flow starts as the constrain says.
            _pausedForSleep = false;
            _shownState = PlayFlowState.Lobby;
            _matchWasRunning = false;
            _recorder?.Dispose();
            _recorder = null;
            _achievements?.Dispose();
            _achievements = null;
            _scores?.Dispose();
            _scores = null;

            if (flow != null)
            {
                flow.Changed -= OnFlowChanged;
                flow.Dispose();
            }

            // An online session never outlives its screens: the player leaves a session that still runs.
            if (_online is { } online)
            {
                _online = null;
                online.Leave();
                online.Dispose();
            }

            _stage?.Dispose();
            _stage = null;

            // Unity may have destroyed it already, for example when the game quits.
            if (_sessionObject != null)
            {
                UnityEngine.Object.Destroy(_sessionObject);
            }

            _sessionObject = null;
        }
    }
}
