// The progress of an invitation over the main menu: its steps with Cancel, the cleanup after a failed join, its end.
// Ported from Godot NetRumble invite_router.gd and loading_screen.gd.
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
    /// The progress screen of one invitation, from the moment that the game acts
    /// on it to the lobby of the invited session, or to the words of its end.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The steps.</b> The screen says what the invitation does now, as Godot's loading screens of an invitation do:
    /// "Finding your friend's match" while the game looks up the match of a player,
    /// "Cleaning up the match" while the current play ends and the shared cleanup still works (or the
    /// words of a cleanup that waits for a restart of the multiplayer services), "Checking online
    /// permissions" during the online entry, and "Joining match" from the join of the lobby to the lobby.
    /// </para>
    /// <para>
    /// <b>Cancel.</b> Cancel and Back stop the invitation, once: the button turns off, and the caption says that
    /// the invitation is canceling. After the join handed the player to Host Match, they cancel its opening, as on
    /// the progress of a typed code. After it handed the player to Quick Match, the lobby shows in the next frame,
    /// so nothing is left to cancel. The invitation and the flows own every deadline, so the screen has none.
    /// </para>
    /// <para>
    /// <b>The end.</b> After a join that ended without a lobby, the screen stays, and says "Cleaning up the match"
    /// while the work that the join handed to the shared cleanup still has to end, as the progress of Host Match does,
    /// so no new attempt starts before then. Then the screen closes, and the words of the end show over the main menu;
    /// when the shared cleanup is stuck, or needs a restart of the game, its words show instead,
    /// because they say why online play stays closed. A request that ended before its join and a join that
    /// the online entry refused show their words at once. A cancel shows no words. A suspend, a sign-out,
    /// a change of account and a quit close the screen at once with no words, because they show their own screens.
    /// </para>
    /// <para>
    /// InvitationScreens advances the end and the lobby before screen input, also while a popup covers this screen.
    /// The lobby of Host Match takes its place when the opening ends, as on the progress of Host Match.
    /// </para>
    /// </remarks>
    internal sealed class InvitationAttemptScreen : Screen
    {
        private readonly InvitationScreens _screens;
        private readonly OnlinePlayParts _parts;
        private readonly InvitationProgress _progress;
        private readonly PlatformUser _player;
        private LoadingLook? _look;
        private Stage _stage;
        private InvitationStep _shownStep;
        private bool _shownStuck;
        private bool _canceling;
        private bool _cleanupShown;
        private FailureMessage? _endWords;
        private TextId _endTitle;

        /// <param name="screens">The screens of invitations,
        /// which show the lobby of the flow that took the player.</param>
        /// <param name="parts">The parts of online play:
        /// the flows that can take the player, and the shared cleanup.</param>
        /// <param name="progress">The invitation that is under way: its step and its Cancel.</param>
        /// <param name="player">The player who joins, whose lobby and matches the play flow shows.</param>
        public InvitationAttemptScreen(
            InvitationScreens screens,
            OnlinePlayParts parts,
            InvitationProgress progress,
            PlatformUser player)
        {
            _screens = screens ?? throw new ArgumentNullException(nameof(screens));
            _parts = parts ?? throw new ArgumentNullException(nameof(parts));
            _progress = progress ?? throw new ArgumentNullException(nameof(progress));
            _player = player ?? throw new ArgumentNullException(nameof(player));
        }

        /// <summary>Where the screen is in the invitation.</summary>
        private enum Stage : byte
        {
            /// <summary>
            /// The invitation looks up its match, waits for the end
            /// of the current play and the cleanup, or runs its join.
            /// </summary>
            Running = 0,

            /// <summary>
            /// The join handed the player to Host Match, whose opening goes on: its end shows the lobby or the words.
            /// </summary>
            HostOpening = 1,

            /// <summary>The join handed the player to Quick Match: its lobby shows in the next frame.</summary>
            QuickMatchTook = 2,

            /// <summary>
            /// The invitation ended, and handed no work to the shared cleanup: the screen shows its words next.
            /// </summary>
            Ended = 3,

            /// <summary>
            /// The join, or the opening after it, ended without a lobby:
            /// the screen waits until the shared cleanup has ended its work.
            /// </summary>
            CleaningUp = 4,

            /// <summary>The lobby took the screen's place, or the screen closed.</summary>
            Over = 5,
        }

        protected override Selectable? FirstFocus => _look?.CancelFocus;

        /// <summary>
        /// Ends the screen with the end of the kept request that it shows:
        /// with the end's words, at once with no words for a sign-out, a change of account,
        /// a quit or the lobby that the player is in already. A request that a newer one replaced changes nothing.
        /// False when the screen follows a flow that took the player, so the request was another.
        /// </summary>
        internal bool TryEnd(in InvitationOutcome outcome)
        {
            if (_stage != Stage.Running)
            {
                return false;
            }

            switch (outcome.End)
            {
                case InvitationEnd.Replaced:
                    return true;
                case InvitationEnd.Dropped:
                case InvitationEnd.AlreadyInLobby:
                    CloseAtOnce();
                    return true;
                default:
                    var hasWords = InvitationScreens.TryEndWords(outcome, out var title, out var words);
                    End(Stage.Ended, hasWords ? words : null, title);
                    return true;
            }
        }

        /// <summary>
        /// The join of the invitation ended: after a hand-over the screen follows the flow that took the player.
        /// </summary>
        internal void JoinEnded(in InviteJoinResult result)
        {
            if (_stage != Stage.Running)
            {
                return;
            }

            switch (result.End)
            {
                case InviteJoinEnd.HandedOver:
                    Follow(result.Receiver);
                    return;
                case InviteJoinEnd.Retired:
                    CloseAtOnce();
                    return;
                case InviteJoinEnd.EntryRefused:
                    // The entry refused the player before any seat, so no work went to the shared cleanup.
                    End(Stage.Ended, WordsOf(result), InvitationScreens.JoinTitle(result));
                    return;
                default:
                    End(Stage.CleaningUp, WordsOf(result), InvitationScreens.JoinTitle(result));
                    return;
            }
        }

        protected override void Build(RectTransform root)
        {
            _shownStep = _progress.Step;
            _look = LoadingLook.Build(root, this, Text, Text.Words(CaptionOf(_shownStep)), Cancel);
            _parts.Flows.OpeningEnded += OnOpeningEnded;
            _parts.QuickMatch.Ended += OnQuickMatchEnded;
        }

        /// <summary>Back stops the invitation, as Cancel does, while something can stop.</summary>
        protected override void OnBack() => Cancel();

        protected override void OnFrame(float deltaSeconds) => _look?.Turn(deltaSeconds);

        internal void Advance()
        {
            switch (_stage)
            {
                case Stage.Running:
                    ShowStep();
                    break;
                case Stage.QuickMatchTook:
                    ShowLobby(_screens.ShowQuickMatchLobby);
                    break;
                case Stage.Ended:
                    Finish();
                    break;
                case Stage.CleaningUp when _parts.Cleanup.Readiness == CleanupReadiness.Pending:
                    ShowCleanup();
                    break;
                case Stage.CleaningUp:
                    FinishAfterCleanup();
                    break;
            }
        }

        protected override void OnClosed()
        {
            _stage = Stage.Over;
            _parts.Flows.OpeningEnded -= OnOpeningEnded;
            _parts.QuickMatch.Ended -= OnQuickMatchEnded;
        }

        private static TextId CaptionOf(InvitationStep step) => step switch
        {
            InvitationStep.FindingMatch => TextId.FindingFriendsMatch,
            InvitationStep.CleaningUp => TextId.CleaningUpMatch,
            InvitationStep.CheckingPermissions => TextId.CheckingOnlinePermissions,
            _ => TextId.JoiningMatch,
        };

        private static FailureMessage? WordsOf(in InviteJoinResult result)
            => FailureMessages.TryFor(result, out var words) ? words : null;

        // The words of the step that the invitation is in now; a stuck cleanup changes them too.
        private void ShowStep()
        {
            var step = _progress.Step;

            if (step == InvitationStep.None)
            {
                // The invitation went with no end that the screen heard, such as a join that could not start.
                CloseAtOnce();
                return;
            }

            var stuck =
                step == InvitationStep.CleaningUp && _parts.Cleanup.Readiness == CleanupReadiness.RecoveryLimitMissing;

            if (_canceling
                || _look is null
                || step == InvitationStep.Waiting
                || (step == _shownStep && stuck == _shownStuck))
            {
                return;
            }

            _shownStep = step;
            _shownStuck = stuck;
            _look.ShowCaption(
                stuck && _parts.StuckCleanupWords() is { } words ? Text.Words(words) : Text.Words(CaptionOf(step)));
        }

        private void Follow(InviteJoinReceiver receiver)
        {
            if (receiver == InviteJoinReceiver.HostAndJoin)
            {
                _stage = Stage.HostOpening;

                // A cancel during the join stops the opening that goes on from it.
                if (_canceling)
                {
                    _parts.Flows.Cancel();
                }

                return;
            }

            _stage = Stage.QuickMatchTook;
            _look?.HideCancel();
        }

        private void Cancel()
        {
            if (_canceling || _stage is not (Stage.Running or Stage.HostOpening))
            {
                return;
            }

            _canceling = true;
            _look?.TurnCancelOff();
            _look?.ShowCaption(Text.Words(TextId.Canceling));

            if (_stage == Stage.HostOpening)
            {
                _parts.Flows.Cancel();
                return;
            }

            _progress.Cancel();
        }

        private void OnOpeningEnded(OpeningResult result)
        {
            if (_stage != Stage.HostOpening)
            {
                return;
            }

            if (result.Succeeded)
            {
                ShowLobby(_screens.ShowHostedLobby);
                return;
            }

            if (result.End is OpeningEnd.Replaced or OpeningEnd.Retired)
            {
                CloseAtOnce();
                return;
            }

            End(
                Stage.CleaningUp,
                FailureMessages.TryForInvitation(result, out var words) ? words : null,
                TextId.JoinFailed);
        }

        // The Quick Match that took the player ended before its lobby showed.
        private void OnQuickMatchEnded(QuickMatchEndRecord record)
        {
            if (_stage != Stage.QuickMatchTook)
            {
                return;
            }

            if (record.Result.End is QuickMatchEnd.Replaced or QuickMatchEnd.Retired)
            {
                CloseAtOnce();
                return;
            }

            End(
                Stage.CleaningUp,
                FailureMessages.TryFor(record.Result, out var words) ? words : null,
                TextId.JoinFailed);
        }

        // The lobby takes the place of this screen at once: the session runs from now on.
        private void ShowLobby(Action<OnlinePlayParts, PlatformUser, Screen> show)
        {
            _stage = Stage.Over;

            try
            {
                show(_parts, _player, this);
            }
            catch
            {
                // No lobby shows, and the player left the session,
                // so this screen goes too, and the menu is on top again.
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

        // The invitation is over. A cancel shows no words.
        private void End(Stage next, FailureMessage? words, TextId title)
        {
            _stage = next;
            _endWords = _canceling ? null : words;
            _endTitle = title;
            _look?.HideCancel();
        }

        // A suspend, a sign-out, a change of account or a quit ended the invitation. Each shows its own screens.
        private void CloseAtOnce()
        {
            _stage = Stage.Over;
            Stack.CloseFrom(this);
        }

        // A stuck cleanup says why online play stays closed, so its words take the place of the join's own.
        private void FinishAfterCleanup()
        {
            if (_parts.StuckCleanupWords() is { } stuck)
            {
                _endWords = stuck;
                _endTitle = TextId.CannotJoin;
            }

            Finish();
        }

        private void Finish()
        {
            _stage = Stage.Over;
            var shown = _endWords;
            Stack.CloseFrom(this);

            if (shown is { } message)
            {
                Stack.Push(new FailureNotice(_endTitle, message, _ => { }));
            }
        }
    }
}
