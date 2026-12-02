// The invitation screens: the Join Friend list, an invitation's progress, its lobby or end, and the pending question.
// Ported from Godot NetRumble invite_router.gd, nr_friend_list.gd
// and main_menu_screen.gd.
#nullable enable

using System;
using NetRumble.Core.Online;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Social;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Flow;
using NetRumble.Text;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The screens of invitations: the list of friends to join, which the main menu's Join Friend row opens, the
    /// progress of an invitation, which covers the main menu until the lobby of the invited session takes its place,
    /// or until the words of the invitation's end show, and the question about a pending invitation while a play runs.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The list.</b> The friend that the player chooses becomes a request to join (<see cref="FriendChosen"/>),
    /// and the start-up keeps it as it keeps an invitation. View a Friend's Profile of the list opens
    /// the friends' profile cards through the platform's profile cards of the parts of online play.
    /// Without online play, Join Friend says that online play is unavailable.
    /// </para>
    /// <para>
    /// <b>The progress.</b> Once the start-up acts on an invitation, the progress screen shows over the main menu,
    /// with the invitation's steps and Cancel (<see cref="Update"/>). It never shows over the play screens,
    /// because the end of the current play closes them and every screen over them. It shows in the frame that
    /// closed them, so the main menu takes no input between them. After the join handed the player over,
    /// the screen follows Host Match or Quick Match until the session's lobby takes its place.
    /// </para>
    /// <para>
    /// <b>The words.</b> An end with words shows one dialog, with Godot's titles:
    /// "Cannot Join" when the game cannot try, and "Join Failed" when the try failed or the friend's match is gone.
    /// The dialog shows over the main menu once the progress screen has closed, or over the current
    /// screen when no progress screen shows, such as the sign-in screen after an invitation expired.
    /// </para>
    /// <para>
    /// <b>The question.</b> While the question about a pending invitation asks, its dialog shows over the current
    /// screens (<see cref="Update"/>): "Leave the current match and join your friend's match?", with OK and Cancel.
    /// When the question closes itself, or the play ends, the dialog leaves the stack with no answer.
    /// When a change of the screens takes the dialog away with no answer, the question closes,
    /// as a change of the screens of Godot and MonoGame drops the question.
    /// </para>
    /// <para>
    /// The screens write no outcome line: the start-up writes the lines of the invitation,
    /// of the list and of the window. Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class InvitationScreens
    {
        private readonly ScreenStack _stack;
        private readonly PlayFlowRunner _play;
        private readonly OnlinePlayParts? _parts;
        private readonly FriendJoins? _friends;
        private readonly InvitationProgress _progress;
        private readonly InvitationQuestion _question;
        private InvitationAttemptScreen? _shown;
        private InvitationQuestionDialog? _asking;

        /// <param name="stack">The screens. The list and the progress go on top of the main menu.</param>
        /// <param name="play">The play flow's runner, which shows the lobby of the invited session.</param>
        /// <param name="parts">The parts of online play,
        /// or null when this session of the game has no online play.</param>
        /// <param name="friends">The list of friends to join, or null without online play.</param>
        /// <param name="invitation">The invitation that is under way,
        /// and the question about a pending invitation, from the start-up.</param>
        /// <exception cref="ArgumentNullException"><paramref name="stack"/>,
        /// <paramref name="play"/> or <paramref name="invitation"/> is null.</exception>
        public InvitationScreens(
            ScreenStack stack,
            PlayFlowRunner play,
            OnlinePlayParts? parts,
            FriendJoins? friends,
            (InvitationProgress Progress, InvitationQuestion Question) invitation)
        {
            _stack = stack ?? throw new ArgumentNullException(nameof(stack));
            _play = play ?? throw new ArgumentNullException(nameof(play));
            _progress = invitation.Progress ?? throw new ArgumentNullException(nameof(invitation));
            _question = invitation.Question ?? throw new ArgumentNullException(nameof(invitation));
            _parts = parts;
            _friends = friends;
        }

        /// <summary>
        /// The player chose a friend in the list: the request to join that friend's match. Raised on the main thread.
        /// </summary>
        public event Action<JoinRequest>? FriendChosen;

        private bool IsShowing => _shown != null && _stack.Contains(_shown);

        /// <summary>
        /// The player chose Join Friend: shows the list of friends to join over the main menu,
        /// or says that this session of the game has no online play. Call it after the play gate.
        /// </summary>
        public void JoinFriend(PlatformUser player)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            // The start-up makes the list of friends with the parts of online play, so a session has both or neither.
            if (_friends is null || _parts is null)
            {
                _stack.Push(new FailureNotice(TextId.JoinFriend, FailureMessages.ForOnlinePlayUnavailable(), _ => { }));
                return;
            }

            _stack.Push(new FriendListScreen(this, _friends, _parts.ProfileCards));
        }

        /// <summary>
        /// Shows the dialog of the question about a pending invitation while the question asks,
        /// and takes it off when the question stops asking. Shows the progress of the invitation that is under way,
        /// once the start-up acts on it and no play screen shows, unless it shows already.
        /// Call it once a frame, after the play flow's update. Allocates nothing, except the screens.
        /// </summary>
        public void Update()
        {
            ShowQuestion();

            if (IsShowing)
            {
                _shown!.Advance();
            }

            if (_parts is not { } parts || _play.IsRunning || !OpensProgress(_progress.Step) || IsShowing
                || _progress.Player is not { } player)
            {
                return;
            }

            Show(parts, player);
        }

        /// <summary>
        /// A kept request to join ended without a join: the progress screen ends with its words,
        /// or one dialog shows them. A request that a newer one replaced shows nothing, because the newer one goes on.
        /// </summary>
        public void RequestEnded(InvitationOutcome outcome)
        {
            if (IsShowing && _shown!.TryEnd(outcome))
            {
                return;
            }

            if (TryEndWords(outcome, out var title, out var words))
            {
                _stack.Push(new FailureNotice(title, words, _ => { }));
            }
        }

        /// <summary>
        /// The join of an invitation ended: after a hand-over, the progress screen follows the flow that
        /// took the player to its lobby; else it ends with the words of the join, or one dialog shows them.
        /// </summary>
        public void JoinEnded(InviteJoinResult result)
        {
            if (!IsShowing && result.HandedOver && _parts is { } parts && _progress.Player is { } player)
            {
                Show(parts, player);
            }

            if (IsShowing)
            {
                _shown!.JoinEnded(result);
                return;
            }

            if (FailureMessages.TryFor(result, out var words))
            {
                _stack.Push(new FailureNotice(JoinTitle(result), words, _ => { }));
            }
        }

        /// <summary>The words of a request's end, with Godot's title, or false for an end with no words.</summary>
        internal static bool TryEndWords(in InvitationOutcome outcome, out TextId title, out FailureMessage words)
        {
            title = outcome.End == InvitationEnd.NoMatch ? TextId.JoinFailed : TextId.CannotJoin;
            return FailureMessages.TryFor(outcome, out words);
        }

        /// <summary>
        /// Godot's title for the end of a join:
        /// "Cannot Join" when the online entry refused the player, else "Join Failed".
        /// </summary>
        internal static TextId JoinTitle(in InviteJoinResult result)
            => result.End == InviteJoinEnd.EntryRefused ? TextId.CannotJoin : TextId.JoinFailed;

        /// <summary>The list closed with the player's choice: the request to join goes to the start-up.</summary>
        internal void Choose(JoinRequest request) => FriendChosen?.Invoke(request);

        /// <summary>
        /// Shows the lobby of the hosted session that took the player,
        /// in place of the progress screen <paramref name="first"/>.
        /// </summary>
        internal void ShowHostedLobby(OnlinePlayParts parts, PlatformUser player, Screen first)
            => _play.StartOnline(parts, player, TextId.JoinMatch, first);

        /// <summary>
        /// Shows the lobby of the Quick Match that took the player,
        /// in place of the progress screen <paramref name="first"/>.
        /// </summary>
        internal void ShowQuickMatchLobby(OnlinePlayParts parts, PlatformUser player, Screen first)
            => _play.StartQuickMatch(parts, player, first);

        // The steps in which the invitation acts: a look-up, the end of the current play and the cleanup, or the join.
        private static bool OpensProgress(InvitationStep step)
            => step is InvitationStep.FindingMatch
                or InvitationStep.CleaningUp
                or InvitationStep.CheckingPermissions
                or InvitationStep.Joining;

        // The dialog shows while the question asks: it is open and the play still runs,
        // so a question that the end of the play is about to close never shows over the main menu.
        // A question that stops asking takes its dialog off with no answer. A dialog that a change
        // of the screens took away with no answer closes the question, as in Godot and MonoGame.
        private void ShowQuestion()
        {
            if (!_question.IsAsking)
            {
                if (_asking is { } closed && _stack.Contains(closed))
                {
                    _stack.CloseFrom(closed);
                }

                _asking = null;
                return;
            }

            if (_asking is { } dialog)
            {
                if (!_stack.Contains(dialog))
                {
                    _asking = null;
                    _question.ScreenChanged();
                }

                return;
            }

            // An answer forgets the dialog before the question gets it,
            // so only a dialog that left with no answer stays here.
            var shown = new InvitationQuestionDialog(_question, () => _asking = null);
            _asking = shown;
            _stack.Push(shown);
        }

        private void Show(OnlinePlayParts parts, PlatformUser player)
        {
            var screen = new InvitationAttemptScreen(this, parts, _progress, player);
            _shown = screen;
            _stack.Push(screen);
        }
    }
}
