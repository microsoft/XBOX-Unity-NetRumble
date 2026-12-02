// The sign-in screen, the game's first screen: it signs the player in, names each step, and opens the main menu.
// Ported from Godot NetRumble acquire_user_screen.gd and acquire_user_screen.tscn,
// and from MonoGame NetRumble AcquireUserScreen.cs.
#nullable enable

using System;
using System.Threading.Tasks;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Screens.Focus;
using NetRumble.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.UI;

namespace NetRumble.Screens.Menus
{
    /// <summary>
    /// The sign-in screen, the first screen of the game. It signs the player in before any menu
    /// takes input, names each step of the sign-in, and then hands over to the main menu.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Without a quick start, every build waits for any key, as Godot NetRumble does: the
    /// system's account picker then opens only when the player asks for it.
    /// </para>
    /// <para>
    /// While the sign-in runs, a ring turns, and the detail line names the step of the
    /// sign-in. The screen sets no deadline of its own: the online account gives each step of
    /// its sign-in a deadline. When one step runs for 25 seconds, the screen offers a way
    /// out, and the sign-in goes on: Retry is turned off, and Back stops the sign-in. Back stops
    /// the sign-in at any time, and the screen waits for the player again.
    /// </para>
    /// <para>
    /// A failed sign-in shows its message from the string table, with Retry when trying again
    /// can help, Back, and Quit where the platform offers it.
    /// A canceled sign-in shows no message. A sign-in that worked shows the player's name briefly,
    /// and then the main menu replaces this screen.
    /// </para>
    /// <para>
    /// A quick start makes the player's choices: the screen starts its sign-in at once, and
    /// after the sign-in the main menu starts its play mode or shows the rows of Join Match.
    /// When that first sign-in fails or stops, the screen shows the same message and choices as
    /// for a player, and the quick start ends there.
    /// </para>
    /// <para>
    /// The player's name, and the sandbox in the message for a wrong sandbox, go through
    /// <see cref="ScreenText.PlayerName"/> and <see cref="ScreenText.IdentityValue"/>, so a run that
    /// masks identities shows neither. The screen writes no step and no result to the log: the
    /// start-up writes the outcome lines of the sign-in. A failed sign-in writes one warning with
    /// its status only, never the raw detail of the result.
    /// </para>
    /// <para>
    /// When the XBOX account of the signed-in player signs out of the system, the game opens
    /// this screen again with a notice that says so. The notice stays until the player starts
    /// a sign-in.
    /// </para>
    /// <para>
    /// After a resume, the game opens this screen with a quick start of the platform's sign-in,
    /// which loads the player's saves again. When the suspend ended a match, the main menu then
    /// says so. A failed sign-in keeps that notice for Retry, and Back drops it.
    /// </para>
    /// <para>
    /// While an invitation waits for the player, for example after a launch of the game from the
    /// invitation, the wait for any key asks the player to sign in and join the friend's match. The
    /// invitation can arrive after the screen shows, so the screen follows it in each frame of that
    /// wait. Back declines the invitation: the player chose not to sign in for it. The screen also
    /// tells the start-up when it shows, because no screen of the game takes input until the main
    /// menu opens.
    /// </para>
    /// </remarks>
    internal sealed class AcquireUserScreen : Screen
    {
        /// <summary>How long one step of the sign-in runs before the screen offers a way out.</summary>
        private const float StallSeconds = 25f;

        /// <summary>How long the player's name shows before the main menu takes over.</summary>
        private const float ReadySeconds = 0.9f;

        /// <summary>The speed of the ring, in radians a second: one turn in about 31 seconds.</summary>
        private const float SpinnerSpeed = 0.2f;

        private const float FullTurn = 2f * Mathf.PI;

        private readonly GameScreens _screens;
        private readonly SignInRoutes _routes;
        private readonly GameExit _exit;
        private QuickStart? _quickStart;

        // Why the player is back on this screen, such as a sign-out of the system, until the player starts a sign-in.
        private TextId? _notice;

        // The notice that the main menu shows after the sign-in, such as the end of a match at a suspend.
        // It holds for the platform's sign-in until the player goes back.
        private MenuNotice? _menuNotice;
        private State _state;
        private SignInRoute? _route;
        private Task<PlatformResult>? _signIn;
        private PlatformUser? _player;
        private bool _stalled;
        private float _stepSeconds;
        private float _readySeconds;
        private float _spinnerAngle;
        private int _waitingSinceFrame;
        private bool _waitReported;
        private int _keyPressedOnFrame = -1;

        // True while the wait for any key shows the prompt of an invitation instead of the plain prompt.
        private bool _showsInvitationPrompt;
        private IDisposable? _keyListener;
        private RectTransform? _spinner;
        private TextMeshProUGUI? _status;
        private TextMeshProUGUI? _detail;
        private RectTransform? _choiceArea;
        private MenuList? _choices;
        private MenuRow? _retryRow;
        private MenuRow? _backRow;
        private MenuRow? _quitRow;

        /// <param name="screens">The screens that this screen opens.</param>
        /// <param name="routes">The ways to sign in.</param>
        /// <param name="exit">Quit, where the platform offers it.</param>
        /// <param name="quickStart">The choices that the screens make for the player at once, or null.</param>
        /// <param name="notice">Why the player is back on this screen,
        /// which it shows until the player starts a sign-in, or null.</param>
        public AcquireUserScreen(
            GameScreens screens,
            SignInRoutes routes,
            GameExit exit,
            QuickStart? quickStart,
            TextId? notice)
        {
            _screens = screens ?? throw new ArgumentNullException(nameof(screens));
            _routes = routes ?? throw new ArgumentNullException(nameof(routes));
            _exit = exit ?? throw new ArgumentNullException(nameof(exit));
            _quickStart = quickStart;
            _notice = notice;
            _menuNotice = quickStart?.MenuNotice;
        }

        public override bool CanOpenOptions => false;

        private enum State
        {
            /// <summary>The screen waits for the player: for any key.</summary>
            WaitingForPlayer,

            /// <summary>A sign-in runs.</summary>
            SigningIn,

            /// <summary>The sign-in failed, and the player chooses what happens next.</summary>
            NeedsChoice,

            /// <summary>The sign-in worked, and the screen shows the player's name.</summary>
            Ready,
        }

        /// <summary>The rows that the screen can show. Each state shows some of them.</summary>
        [Flags]
        private enum Choices
        {
            None = 0,
            Retry = 2,
            Back = 8,
            Quit = 16,
        }

        protected override Selectable? FirstFocus => _choices?.FirstFocus;

        /// <summary>
        /// The quick start of the sign-in, or null. The main menu starts its play mode after the sign-in.
        /// </summary>
        internal QuickStart? QuickStart
        {
            get => _quickStart;
            set => _quickStart = value;
        }

        /// <summary>True while the screen offers Retry after a failed sign-in.</summary>
        internal bool OffersRetry => _state == State.NeedsChoice && _retryRow is { TakesPart: true };

        /// <summary>Quit, where the platform offers it.</summary>
        private Choices QuitChoice => _exit.IsOffered ? Choices.Quit : Choices.None;

        protected override void Build(RectTransform root)
        {
            MenuBackdrop.BuildStarry(root);
            _spinner = BuildSpinner(root);
            _status = BuildStatus(root);
            _detail = BuildDetail(root);
            BuildChoices(root);

            _keyListener = InputSystem.onAnyButtonPress.Call(OnAnyButtonPress);

            if (_quickStart is null)
            {
                EnterWaitingForPlayer();
            }
            else
            {
                BeginSignIn(_quickStart.SignIn);
            }

            _screens.ReportSignInShown();
        }

        protected override void OnBack()
        {
            // While the screen waits for the player, it is the start of the game, so Back has nowhere to go.
            if (_state != State.WaitingForPlayer)
            {
                GoBack();
            }
        }

        protected override void OnFrame(float deltaSeconds)
        {
            switch (_state)
            {
                case State.WaitingForPlayer:
                    ReportWaitOnce();
                    FollowInvitation();

                    // A press in the frame that started the wait, such as the press of Back, does not count.
                    if (_keyPressedOnFrame == Time.frameCount && _keyPressedOnFrame > _waitingSinceFrame)
                    {
                        // The select sound plays with the press (MonoGame
                        // NetRumble UI/Screens/AcquireUserScreen.cs:177-179).
                        RunCommand(() => BeginSignIn(_routes.Platform));
                    }

                    break;

                case State.SigningIn:
                    TurnSpinner(deltaSeconds);

                    if (_signIn is { IsCompleted: true } signIn)
                    {
                        FinishSignIn(signIn.Result);
                    }
                    else
                    {
                        WatchForStall(deltaSeconds);
                    }

                    break;

                case State.Ready:
                    _readySeconds += deltaSeconds;

                    if (_readySeconds >= ReadySeconds)
                    {
                        HandOff();
                    }

                    break;
            }
        }

        protected override void OnClosed()
        {
            _keyListener?.Dispose();
            _keyListener = null;
            _route?.StopFollowingSteps(OnStepChanged);
            _signIn = null;
        }

#pragma warning disable CS8524 // A value outside the enumeration is not a step. A missing step still shows as CS8509.
        /// <summary>The text of a step, or null when no step runs.</summary>
        private static TextId? TextOf(SignInStage stage) => stage switch
        {
            SignInStage.None => null,
            SignInStage.Starting => TextId.SignInStarting,
            SignInStage.FinishingPreviousSession => TextId.SignInFinishingPreviousSession,
            SignInStage.StartingGdk => TextId.SignInStartingGdk,
            SignInStage.FindingXboxAccount => TextId.SignInFindingXboxAccount,
            SignInStage.SigningInToXbox => TextId.SignInSigningInToXbox,
            SignInStage.WaitingForXboxSignIn => TextId.SignInWaitingForXboxSignIn,
            SignInStage.StartingPlayFab => TextId.SignInStartingPlayFab,
            SignInStage.SigningInToPlayFab => TextId.SignInSigningInToPlayFab,
            SignInStage.PublishingGamertag => TextId.SignInPublishingGamertag,
            SignInStage.SyncingSaves => TextId.SignInSyncingSaves,
        };
#pragma warning restore CS8524

        /// <summary>
        /// The message of a failed sign-in. The message for a wrong sandbox names the sandbox of the
        /// title, which the way to sign in gives. Without it, that failure shows the failed-service message.
        /// </summary>
        private FailureMessage MessageFor(PlatformStatus status, string? sandbox)
        {
            if (status == PlatformStatus.WrongSandbox && sandbox is not null)
            {
                return FailureMessages.ForWrongSandbox(Text.IdentityValue(sandbox));
            }

            var shown = status == PlatformStatus.WrongSandbox ? PlatformStatus.Failed : status;
            return FailureMessages.TryFor(shown, out var message)
                ? message
                : throw new ArgumentException(
                    "A sign-in that worked or that was canceled has no message.",
                    nameof(status));
        }

        /// <summary>
        /// True for a key that only changes another key, such as Shift: it does not start the sign-in.
        /// </summary>
        private static bool IsModifier(Key key) => key switch
        {
            Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
                or Key.LeftMeta or Key.RightMeta or Key.CapsLock or Key.NumLock or Key.ScrollLock => true,
            _ => false,
        };

        private static void ShowChoice(MenuRow? row, Choices choice, Choices shown, Choices turnedOff)
        {
            if (row is null)
            {
                return;
            }

            if ((shown & choice) != 0)
            {
                row.Show();
            }
            else
            {
                row.Hide();
            }

            if ((turnedOff & choice) != 0)
            {
                row.Disable();
            }
            else
            {
                row.Enable();
            }
        }

        private static RectTransform BuildSpinner(RectTransform root)
        {
            var spinner = ScreenShapes.Child(root, "Spinner");
            ScreenShapes.PlaceInDesignFrame(spinner, 912f, 512f, 1008f, 608f);

            UiArt.Image(spinner, "Ring", UiArt.LoadingRing, ScreenColours.Spinner);

            spinner.gameObject.SetActive(false);
            return spinner;
        }

        private TextMeshProUGUI BuildStatus(RectTransform root)
        {
            var status = Text.Label(root, "Status", string.Empty, TextStyles.SignInStatus);

            // It shows the player's name, which is not the game's text.
            status.richText = false;
            ScreenShapes.PlaceInDesignFrame(status.rectTransform, 360f, 626f, 1560f, 670f);
            return status;
        }

        private TextMeshProUGUI BuildDetail(RectTransform root)
        {
            var detail = Text.Label(root, "Detail", string.Empty, TextStyles.SignInDetail);
            detail.color = ScreenColours.Accent;
            detail.alignment = TextAlignmentOptions.Top;
            detail.richText = false;

            // Down to the rows, not Godot's 770, because the text is larger than Godot's.
            ScreenShapes.PlaceInDesignFrame(detail.rectTransform, 360f, 686f, 1560f, 786f);
            return detail;
        }

        private void BuildChoices(RectTransform root)
        {
            var area = ScreenShapes.Child(root, "Choices");
            ScreenShapes.PlaceInDesignFrame(area, 768f, 786f, 1152f, 1032f);

            // No gap between two rows, as in MonoGame NetRumble UI/Screens/AcquireUserScreen.cs:196-197.
            var choices = MenuList.VerticalBare(area, this, 0f);
            _retryRow = choices.AddButton(TextId.Retry, Retry);
            _backRow = choices.AddButton(TextId.Back, GoBack);

            if (_exit.IsOffered)
            {
                _quitRow = choices.AddButton(TextId.Quit, () => Stack.Push(QuitQuestion.Ask(Text, _exit)));
            }

            _choiceArea = area;
            _choices = choices;
        }

        private void OnAnyButtonPress(InputControl control)
        {
            if (control is KeyControl key && IsModifier(key.keyCode))
            {
                return;
            }

            _keyPressedOnFrame = Time.frameCount;
        }

        private void EnterWaitingForPlayer()
        {
            _state = State.WaitingForPlayer;
            _quickStart = null;
            _signIn = null;
            _player = null;
            _stalled = false;
            _waitingSinceFrame = Time.frameCount;
            _waitReported = false;
            ShowSpinner(false);

            // After a sign-out of the system, the detail line says why the player is back here.
            var notice = NoticeWords();

            _showsInvitationPrompt = _screens.InvitationWaits;
            ShowTexts(Text.Words(AnyKeyPrompt()), notice);
            ShowChoices(Choices.None);
        }

        /// <summary>
        /// Tells the start-up once for each wait, in the first frame in which the screen takes input, that it waits.
        /// </summary>
        private void ReportWaitOnce()
        {
            if (_waitReported)
            {
                return;
            }

            _waitReported = true;
            _screens.ReportSignInWaiting();
        }

        /// <summary>The words of why the player is back on this screen, or empty.</summary>
        private string NoticeWords() => _notice is { } reason ? Text.Words(reason) : string.Empty;

        /// <summary>
        /// The prompt of the wait for any key: the plain one, or the one that names the invitation that waits.
        /// </summary>
        private TextId AnyKeyPrompt() => _showsInvitationPrompt ? TextId.InviteSignInPrompt : TextId.PressAnyKey;

        /// <summary>
        /// Changes the prompt of the wait for any key when an invitation starts or stops waiting,
        /// for example when one arrives after the screen showed.
        /// </summary>
        private void FollowInvitation()
        {
            var waits = _screens.InvitationWaits;

            if (waits != _showsInvitationPrompt)
            {
                _showsInvitationPrompt = waits;
                ShowTexts(Text.Words(AnyKeyPrompt()), NoticeWords());
            }
        }

        /// <summary>The press of Retry: starts the sign-in that failed again.</summary>
        internal void Retry() => BeginSignIn(_route ?? _routes.Platform);

        private void BeginSignIn(SignInRoute route)
        {
            // The player has acted on the notice, so it does not come back.
            _notice = null;

            if (_state == State.SigningIn)
            {
                return;
            }

            _route?.StopFollowingSteps(OnStepChanged);
            _route = route;
            route.FollowSteps(OnStepChanged);

            _state = State.SigningIn;
            _stalled = false;
            _stepSeconds = 0f;
            _signIn = route.SignIn();
            ShowSpinner(true);
            ShowTexts(Text.Words(TextId.SigningIn), StepWords(route.Stage));
            ShowChoices(Choices.None);
        }

        private void FinishSignIn(PlatformResult result)
        {
            _signIn = null;
            var player = _route?.Player;

            if (result.Succeeded && player != null)
            {
                EnterReady(player);
                return;
            }

            // A sign-in that the player or the system canceled shows no message.
            if (result.Succeeded || result.WasCanceled)
            {
                EnterWaitingForPlayer();
                return;
            }

            // The status only: the raw detail of a result can name a title, a sandbox or a path.
            Debug.LogWarning($"NetRumble sign-in: the sign-in failed with the status {result.Status}.");
            EnterNeedsChoice(MessageFor(result.Status, _route?.Sandbox));
        }

        private void WatchForStall(float deltaSeconds)
        {
            if (_stalled)
            {
                return;
            }

            _stepSeconds += deltaSeconds;

            if (_stepSeconds >= StallSeconds)
            {
                EnterStalled();
            }
        }

        /// <summary>One step runs for long: the screen offers a way out, and the sign-in goes on.</summary>
        private void EnterStalled()
        {
            _stalled = true;

            // The ring turns only while the sign-in has not stalled (AcquireUserScreen.cs:259).
            ShowSpinner(false);
            var step = _route is null ? null : TextOf(_route.Stage);
            var stepWords = Text.Words(step ?? TextId.SignInStepUnnamed);

            ShowTexts(
                Text.Words(TextId.StillSigningIn),
                Text.Words(TextId.SignInStepSlow, TextArgument.Text("step", stepWords)));
            ShowChoices(Choices.Retry | Choices.Back | QuitChoice, turnedOff: Choices.Retry);
        }

        private void EnterNeedsChoice(FailureMessage message)
        {
            _state = State.NeedsChoice;
            _quickStart = null;
            _stalled = false;
            ShowSpinner(false);
            ShowTexts(Text.Words(TextId.AccountNotReady), Text.Words(message));

            var retry = message.OffersRetry ? Choices.Retry : Choices.None;
            ShowChoices(retry | Choices.Back | QuitChoice);
        }

        private void EnterReady(PlatformUser player)
        {
            _state = State.Ready;
            _player = player;
            _stalled = false;
            _readySeconds = 0f;
            ShowSpinner(false);
            ShowTexts(
                Text.Words(TextId.SignedInAs, TextArgument.Text("player", Text.PlayerName(player))),
                string.Empty);
            ShowChoices(Choices.None);
        }

        private void HandOff()
        {
            var player = _player;

            // The player can have signed out since. Then the screen waits for the player again.
            if (player is null || !ReferenceEquals(_route?.Player, player))
            {
                EnterWaitingForPlayer();
                return;
            }

            var playMode = _quickStart?.PlayMode;
            var menuNotice = _menuNotice;
            _menuNotice = null;
            Stack.ReplaceAll(_screens.MainMenu(player, _quickStart?.OpensJoinMatchRows ?? false, menuNotice));

            // A quick start chooses its play mode on the main menu, as the player chooses its row.
            playMode?.Start(player);
        }

        /// <summary>
        /// Stops the sign-in, or signs the player out again,
        /// and waits for the player. An invitation that waits goes with it.
        /// </summary>
        private void GoBack()
        {
            _menuNotice = null;
            _screens.DeclineInvitation();
            _route?.Cancel();
            EnterWaitingForPlayer();
        }

        private void OnStepChanged(SignInStage stage)
        {
            if (stage == SignInStage.None)
            {
                return;
            }

            if (_state != State.SigningIn)
            {
                return;
            }

            ShowDetail(StepWords(stage));

            // Progress, so the wait for a stall starts again.
            _stepSeconds = 0f;
        }

        private string StepWords(SignInStage stage) => TextOf(stage) is { } text ? Text.Words(text) : string.Empty;

        private void ShowTexts(string status, string detail)
        {
            if (_status != null)
            {
                _status.text = status;
            }

            ShowDetail(detail);
        }

        private void ShowDetail(string detail)
        {
            if (_detail != null)
            {
                _detail.text = detail;
            }
        }

        private void ShowSpinner(bool shown)
        {
            if (_spinner != null)
            {
                _spinner.gameObject.SetActive(shown);
            }
        }

        private void TurnSpinner(float deltaSeconds)
        {
            if (_spinner == null)
            {
                return;
            }

            // Kept within one turn, so a long wait loses no precision.
            _spinnerAngle = Mathf.Repeat(_spinnerAngle + (SpinnerSpeed * deltaSeconds), FullTurn);

            // Godot's y axis points down, so its positive angles turn clockwise. Unity's y axis points up.
            _spinner.localRotation = Quaternion.Euler(0f, 0f, -_spinnerAngle * Mathf.Rad2Deg);
        }

        /// <summary>
        /// Shows the rows of <paramref name="shown"/>, with the rows of
        /// <paramref name="turnedOff"/> turned off, and gives the focus to the first row.
        /// </summary>
        private void ShowChoices(Choices shown, Choices turnedOff = Choices.None)
        {
            ShowChoice(_retryRow, Choices.Retry, shown, turnedOff);
            ShowChoice(_backRow, Choices.Back, shown, turnedOff);
            ShowChoice(_quitRow, Choices.Quit, shown, turnedOff);

            if (_choiceArea != null)
            {
                _choiceArea.gameObject.SetActive(shown != Choices.None);
            }

            if (shown != Choices.None)
            {
                FocusFirst();
            }
        }
    }
}
