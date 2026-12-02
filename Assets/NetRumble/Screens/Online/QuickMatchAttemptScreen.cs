// The start of a Quick Match group: permission checks, the cleanup after a failure, then the group's lobby or the end.
// Ported from Godot NetRumble main_menu_screen.gd and loading_screen.gd.
#nullable enable

using System;
using NetRumble.Core.Matchmaking;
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
    /// The progress screen of one start of Quick Match, from the player's
    /// choice to the group's lobby or to the words of the start's end.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The order.</b> The screen starts Quick Match in its first frame. It says "Checking online permissions"
    /// while the shared online entry runs, and "Opening the group" once the entry passed and the group opens,
    /// as Godot's main menu does. When the group has opened, its lobby takes the place of this screen.
    /// </para>
    /// <para>
    /// <b>No Cancel.</b> As in Godot, the start offers no Cancel, and Back does nothing:
    /// the online entry and the opening of the group each have a deadline, so the start always ends.
    /// </para>
    /// <para>
    /// <b>The end.</b> A refused start, or a refused entry, handed no work over, so its words come at once,
    /// with the title "Cannot Start Matchmaking". After a group that ended before its lobby showed, the screen stays
    /// and says "Cleaning up the match" while the work that the group handed to the shared cleanup still has to end,
    /// so no new start begins before then. Then the screen closes, and the words of the end show over the main menu.
    /// When the shared cleanup is stuck, or needs a restart of the game, its words show instead,
    /// because they say why online play stays closed. A newer online session, a suspend,
    /// a sign-out and a quit close the screen at once with no words, because they show their own screens.
    /// </para>
    /// <para>
    /// The start-up advances the attempt through QuickMatchScreens before screen input, also while a popup covers it.
    /// </para>
    /// </remarks>
    internal sealed class QuickMatchAttemptScreen : Screen
    {
        private readonly QuickMatchScreens _screens;
        private readonly OnlinePlayParts _parts;
        private readonly PlatformUser _player;
        private readonly QuickMatch _quickMatch;
        private LoadingLook? _look;
        private Stage _stage;
        private bool _began;
        private bool _cleanupShown;
        private FailureMessage? _endWords;

        /// <param name="screens">The screens of Quick Match, which show the lobby and hear a refused start.</param>
        /// <param name="parts">The parts of online play, whose Quick Match starts.</param>
        /// <param name="player">The signed-in player whom the play gate let through,
        /// whose match history keeps the group's matches.</param>
        public QuickMatchAttemptScreen(QuickMatchScreens screens, OnlinePlayParts parts, PlatformUser player)
        {
            _screens = screens ?? throw new ArgumentNullException(nameof(screens));
            _parts = parts ?? throw new ArgumentNullException(nameof(parts));
            _player = player ?? throw new ArgumentNullException(nameof(player));
            _quickMatch = parts.QuickMatch;
        }

        /// <summary>Where the screen is in its start.</summary>
        private enum Stage : byte
        {
            /// <summary>The screen waits for its first frame, which starts Quick Match.</summary>
            NotStarted = 0,

            /// <summary>The start runs its entry, or its group opens.</summary>
            Running = 1,

            /// <summary>The group opened: its lobby shows in the next frame.</summary>
            Opened = 2,

            /// <summary>
            /// The start ended without a group, and handed nothing over: the screen shows its words next.
            /// </summary>
            Ended = 3,

            /// <summary>
            /// The group ended before its lobby showed: the screen waits until the shared cleanup has ended its work.
            /// </summary>
            CleaningUp = 4,

            /// <summary>The lobby took the screen's place, or the screen closed.</summary>
            Over = 5,
        }

        /// <summary>The screen has no control, as Godot's loading screen of Quick Match has none.</summary>
        protected override Selectable? FirstFocus => null;

        protected override void Build(RectTransform root)
        {
            _look = LoadingLook.Build(root, this, Text, Text.Words(TextId.CheckingOnlinePermissions), cancel: null);
            _quickMatch.StartEnded += OnStartEnded;
            _quickMatch.Changed += OnQuickMatchChanged;
            _quickMatch.Ended += OnEnded;
        }

        /// <summary>The start offers no Cancel, so Back does nothing.</summary>
        protected override void OnBack()
        {
        }

        protected override void OnFrame(float deltaSeconds) => _look?.Turn(deltaSeconds);

        internal void Advance()
        {
            switch (_stage)
            {
                case Stage.NotStarted:
                    Begin();
                    break;
                case Stage.Opened:
                    ShowLobby();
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
            _quickMatch.StartEnded -= OnStartEnded;
            _quickMatch.Changed -= OnQuickMatchChanged;
            _quickMatch.Ended -= OnEnded;
        }

        // The group has opened once it gathers, or moved on, and did not end on the way.
        private static bool HasOpened(GroupFlowPhase phase)
            => phase is not (GroupFlowPhase.Idle
                or GroupFlowPhase.CreatingStaging
                or GroupFlowPhase.Leaving
                or GroupFlowPhase.Quarantined);

        private void Begin()
        {
            _stage = Stage.Running;

            if (!_quickMatch.TryStart(out var refusal))
            {
                _screens.ReportRefused(refusal);
                EndStart(Stage.Ended, FailureMessages.TryFor(refusal, out var words) ? words : null);
            }
        }

        // The one end of the start: a group began, or why none did.
        private void OnStartEnded(QuickMatchStartResult result)
        {
            if (_stage != Stage.Running)
            {
                return;
            }

            switch (result.End)
            {
                case QuickMatchStartEnd.Began:
                    _began = true;
                    _look?.ShowCaption(Text.Words(TextId.OpeningGroup));
                    break;
                case QuickMatchStartEnd.EntryRefused:
                    EndStart(Stage.Ended, FailureMessages.TryFor(result.Entry, out var words) ? words : null);
                    break;
                case QuickMatchStartEnd.Canceled:
                    EndStart(Stage.Ended, null);
                    break;
                default:
                    // A newer online session, a suspend, a sign-out,
                    // a quit or a change of account: each shows its own screens.
                    CloseAtOnce();
                    break;
            }
        }

        private void OnQuickMatchChanged()
        {
            if (_stage == Stage.Running && _began && _quickMatch.View is { } view && HasOpened(view.Phase))
            {
                _stage = Stage.Opened;
            }
        }

        // The group ended before its lobby showed.
        // A group that ended by a newer online session or by a retire shows no words.
        private void OnEnded(QuickMatchEndRecord record)
        {
            if (_stage is not (Stage.Running or Stage.Opened))
            {
                return;
            }

            if (record.Result.End is QuickMatchEnd.Replaced or QuickMatchEnd.Retired)
            {
                CloseAtOnce();
                return;
            }

            EndStart(Stage.CleaningUp, FailureMessages.TryFor(record.Result, out var words) ? words : null);
        }

        // The lobby takes the place of this screen at once: the group runs from now on.
        private void ShowLobby()
        {
            _stage = Stage.Over;

            try
            {
                _screens.ShowLobby(_parts, _player, this);
            }
            catch
            {
                // No lobby shows, and the player left the group, so this screen goes too, and the menu is on top again.
                Stack.CloseFrom(this);
                throw;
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

        private void EndStart(Stage next, FailureMessage? words)
        {
            _stage = next;
            _endWords = words;
        }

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

            if (shown is { } message)
            {
                Stack.Push(new FailureNotice(TextId.CannotStartMatchmaking, message, _ => { }));
            }
        }
    }
}
