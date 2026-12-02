// The progress of a Host Match or Join Match attempt: permission checks, Cancel, then the lobby or the end's words.
// Ported from Godot NetRumble main_menu_screen.gd,
// loading_screen.gd and net_manager.gd.
#nullable enable

using System;
using NetRumble.Core.Net;
using NetRumble.Core.Online;
using NetRumble.Platform.Identity;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Loading;
using NetRumble.Text;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The progress screen of one attempt of Host Match or Join Match,
    /// from the player's choice to the lobby or to the words of the attempt's end.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The order.</b> The screen starts the attempt (<see cref="HostAndJoin"/>) in its first frame.
    /// It says "Checking online permissions" while the online entry runs, and "Creating match" or "Joining" with
    /// the code while the opening runs, as Godot's main menu does. While earlier online work still has to end,
    /// the entry refuses the attempt at once, with Godot's words, as Godot's Host Match and join do.
    /// When the opening has opened its session, the lobby takes the place of this screen, and of the entry of the code.
    /// </para>
    /// <para>
    /// <b>Cancel.</b> While the attempt runs, Cancel and Back ask it to stop, once: the button turns off,
    /// and the caption says that the attempt is canceling, as Godot's loading screen does. A cancel during
    /// the online entry counts when the entry ends. The attempt owns every deadline, so the screen has none.
    /// </para>
    /// <para>
    /// <b>The end.</b> After an opening that did not open its session, the screen stays, and says "Cleaning up the
    /// match", while the work that the opening handed to the shared cleanup still has to end, as Godot's loading screen
    /// stays until its teardown ends. So no new attempt starts before then. A refused entry handed no work over,
    /// so its words come at once. Then the screen closes, and the words of the end show over the screen under it:
    /// over the main menu, a failed Host Match offers Practice instead, as in Godot; over the entry of the code,
    /// a failed join says why, and the code stays, so the player can change it or try again.
    /// When the shared cleanup is stuck, or needs a restart of the game, its words show instead,
    /// because they say why online play stays closed. A cancel shows no words of the attempt. A newer join,
    /// a suspend, a sign-out and a quit close the screen at once with no words, because they show their own screens.
    /// </para>
    /// <para>
    /// The start-up advances the attempt through OnlineScreens before screen input, also while a popup covers it.
    /// </para>
    /// </remarks>
    internal sealed class OnlineAttemptScreen : Screen
    {
        private readonly OnlineScreens _screens;
        private readonly OnlinePlayParts _parts;
        private readonly OpeningKind _kind;
        private readonly string _code;
        private readonly PlatformUser _player;
        private readonly JoinCodeScreen? _entry;
        private LoadingLook? _look;
        private Stage _stage;
        private bool _cancelOffered;
        private bool _canceling;
        private bool _cleanupShown;
        private FailureMessage? _endWords;
        private TextId _endTitle;

        private OnlineAttemptScreen(
            OnlineScreens screens,
            OnlinePlayParts parts,
            OpeningKind kind,
            string code,
            PlatformUser player,
            JoinCodeScreen? entry)
        {
            _screens = screens ?? throw new ArgumentNullException(nameof(screens));
            _parts = parts ?? throw new ArgumentNullException(nameof(parts));
            _kind = kind;
            _code = code ?? throw new ArgumentNullException(nameof(code));
            _player = player ?? throw new ArgumentNullException(nameof(player));
            _entry = entry;
        }

        /// <summary>Where the screen is in its attempt.</summary>
        private enum Stage : byte
        {
            /// <summary>The screen waits for its first frame, which starts the attempt.</summary>
            NotStarted = 0,

            /// <summary>The attempt runs its entry or its opening.</summary>
            Running = 1,

            /// <summary>
            /// The attempt ended without its session, and handed nothing over: the screen shows its words next.
            /// </summary>
            Ended = 2,

            /// <summary>
            /// The opening ended without its session: the screen waits until the shared cleanup has ended its work.
            /// </summary>
            CleaningUp = 3,

            /// <summary>The lobby took the screen's place, or the screen closed.</summary>
            Over = 4,
        }

        protected override Selectable? FirstFocus => _look?.CancelFocus;

        /// <summary>True while the join of a code opens and Cancel acts: "Joining" shows.</summary>
        internal bool ShowsJoining
            => _stage == Stage.Running
                && _kind == OpeningKind.Join
                && _cancelOffered
                && !_canceling
                && _parts.Flows.Phase == HostAndJoinPhase.Opening;

        /// <summary>The progress of a new attempt of Host Match.</summary>
        public static OnlineAttemptScreen ForHost(OnlineScreens screens, OnlinePlayParts parts, PlatformUser player)
            => new OnlineAttemptScreen(screens, parts, OpeningKind.Host, string.Empty, player, entry: null);

        /// <summary>
        /// The progress of a new join of <paramref name="code"/>, over <paramref name="entry"/>, the entry of the code.
        /// </summary>
        public static OnlineAttemptScreen ForJoin(
            OnlineScreens screens,
            OnlinePlayParts parts,
            PlatformUser player,
            string code,
            JoinCodeScreen entry)
            => new OnlineAttemptScreen(
                screens,
                parts,
                OpeningKind.Join,
                code,
                player,
                entry ?? throw new ArgumentNullException(nameof(entry)));

        protected override void Build(RectTransform root)
        {
            _look = LoadingLook.Build(root, this, Text, Text.Words(TextId.CheckingOnlinePermissions), Cancel);
            _look.HideCancel();
            _parts.Flows.EntryEnded += OnEntryEnded;
            _parts.Flows.OpeningEnded += OnOpeningEnded;
            _parts.Flows.Changed += OnFlowsChanged;
        }

        protected override void OnBack()
        {
            // Back stops only an attempt that runs. After it,
            // the screen waits for the shared cleanup, which ends by itself.
            if (_stage == Stage.Running)
            {
                Cancel();
            }
        }

        protected override void OnFrame(float deltaSeconds) => _look?.Turn(deltaSeconds);

        internal void Advance()
        {
            switch (_stage)
            {
                case Stage.NotStarted:
                    Begin();
                    break;
                case Stage.Ended:
                    Finish();
                    break;
                case Stage.CleaningUp when _parts.Cleanup.Readiness == CleanupReadiness.Pending:
                    ShowCleanup();
                    break;
                case Stage.CleaningUp:
                    Finish();
                    break;
            }
        }

        protected override void OnClosed()
        {
            _stage = Stage.Over;
            _parts.Flows.EntryEnded -= OnEntryEnded;
            _parts.Flows.OpeningEnded -= OnOpeningEnded;
            _parts.Flows.Changed -= OnFlowsChanged;
        }

        private void Begin()
        {
            _stage = Stage.Running;
            var started = _kind == OpeningKind.Host ? _parts.Flows.TryHost() : _parts.Flows.TryJoin(_code);

            if (!started)
            {
                _screens.ReportNotStarted(_kind, OnlineAttemptRefusal.AttemptRuns);
                EndAttempt(Stage.Ended, FailureMessages.ForOnlineSessionBusy(), TextId.CannotJoin);
                return;
            }

            // A join of a text that is not a join code has ended already, inside the call.
            if (_stage == Stage.Running)
            {
                ShowPhase();
            }
        }

        private void ShowPhase()
        {
            if (_look is null || _canceling)
            {
                return;
            }

            switch (_parts.Flows.Phase)
            {
                case HostAndJoinPhase.Entering:
                    _look.ShowCaption(Text.Words(TextId.CheckingOnlinePermissions));
                    break;
                case HostAndJoinPhase.Opening:
                    _look.ShowCaption(_kind == OpeningKind.Host
                        ? Text.Words(TextId.CreatingMatch)
                        : Text.Words(TextId.JoiningCode, TextArgument.Text("code", _code)));
                    break;
                default:
                    return;
            }

            if (!_cancelOffered)
            {
                _cancelOffered = true;
                _look.ShowCancel();
                FocusFirst();
            }
        }

        private void ShowCleanup()
        {
            if (_cleanupShown || _look is null)
            {
                return;
            }

            _cleanupShown = true;
            _look.ShowCaption(Text.Words(TextId.CleaningUpMatch));
        }

        private void Cancel()
        {
            if (_stage != Stage.Running || _canceling)
            {
                return;
            }

            _canceling = true;
            _look?.TurnCancelOff();
            _look?.ShowCaption(Text.Words(TextId.Canceling));
            _parts.Flows.Cancel();
        }

        private void OnFlowsChanged()
        {
            if (_stage == Stage.Running)
            {
                ShowPhase();
            }
        }

        // An entry that passed goes on to the opening, whose end comes next.
        // Only a refused entry ends the attempt here, and it handed nothing to the shared cleanup.
        private void OnEntryEnded(OnlineEntryResult result)
        {
            if (_stage != Stage.Running || result.Passed)
            {
                return;
            }

            if (result.End == OnlineEntryEnd.Retired)
            {
                CloseAtOnce();
                return;
            }

            EndAttempt(
                Stage.Ended,
                FailureMessages.TryFor(result, out var message) ? message : null,
                TextId.CannotJoin);
        }

        private void OnOpeningEnded(OpeningResult result)
        {
            if (_stage != Stage.Running)
            {
                return;
            }

            if (result.Succeeded)
            {
                ShowLobby();
                return;
            }

            if (result.End is OpeningEnd.Replaced or OpeningEnd.Retired)
            {
                CloseAtOnce();
                return;
            }

            EndAttempt(
                Stage.CleaningUp,
                FailureMessages.TryFor(result, out var message) ? message : null,
                TextId.JoinFailed);
        }

        // The lobby takes the place of this screen, and of the entry
        // of the code under it, at once: the session runs from now on.
        private void ShowLobby()
        {
            _stage = Stage.Over;
            var first = _entry is { } entry && Stack.Contains(entry) ? entry : (Screen)this;

            try
            {
                _screens.ShowLobby(_parts, _kind, _player, first);
            }
            catch
            {
                // No lobby shows, and the player left the session,
                // so this screen goes too, and the menu is on top again.
                Stack.CloseFrom(this);
                throw;
            }
        }

        // The attempt is over. The title names the end for a join: the entry refused the player, or the join failed.
        private void EndAttempt(Stage next, FailureMessage? words, TextId joinTitle)
        {
            _stage = next;
            _endWords = _canceling ? null : words;
            _endTitle = joinTitle;
            _look?.HideCancel();
        }

        // A newer join, a suspend, a sign-out or a quit ended the attempt. Each shows its own screens.
        private void CloseAtOnce()
        {
            _stage = Stage.Over;
            Stack.CloseFrom(this);
        }

        private void Finish()
        {
            _stage = Stage.Over;
            var shown = _parts.StuckCleanupWords() ?? _endWords;
            Stack.CloseFrom(this);

            if (shown is not { } message)
            {
                return;
            }

            if (_kind == OpeningKind.Host)
            {
                Stack.Push(_screens.OfferPractice(message, _player));
                return;
            }

            var entry = _entry!;
            Stack.Push(new FailureNotice(_endTitle, message, choice =>
            {
                if (choice == FailureChoice.Retry)
                {
                    entry.Submit();
                }
            }));
        }
    }
}
