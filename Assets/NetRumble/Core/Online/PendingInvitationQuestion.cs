// The answer to a pending invitation: at once when no play runs, else after a question that closes when it lapses.
// Ported from Godot NetRumble invite_router.gd and MonoGame
// NetRumble InviteRouter.cs.
#nullable enable

using System;
using NetRumble.Platform.Social;

namespace NetRumble.Core.Online
{
    /// <summary>The player's answer to the question about a pending invitation.</summary>
    /// <remarks>Zero is not an answer, so an unset value never reads as one.</remarks>
    public enum PendingAnswer : byte
    {
        /// <summary>OK: leave the current play and join the friend's match. The game accepts the invitation.</summary>
        Join = 1,

        /// <summary>Cancel or Back: stay. The game declines the invitation, and nothing else happens.</summary>
        Stay = 2,
    }

    /// <summary>
    /// Why the question about a pending invitation closed with no answer. The invitation is declined.
    /// </summary>
    /// <remarks>Zero is not a reason, so an unset value never reads as one.</remarks>
    public enum PendingQuestionClose : byte
    {
        /// <summary>The play ended while the question was open: no play runs any more.</summary>
        PlayEnded = 1,

        /// <summary>
        /// A change of the screens, such as a match that started or ended, took the question's
        /// dialog away with no answer, as a change of the screens of Godot and MonoGame does.
        /// </summary>
        ScreenChanged = 2,

        /// <summary>A newer pending invitation took the question's place.</summary>
        NewerInvitation = 3,

        /// <summary>
        /// A request to join that the player chose took its place:
        /// an accepted invitation, a join that the platform started, or a friend of the list.
        /// </summary>
        NewerRequest = 4,

        /// <summary>The player signed out.</summary>
        SignOut = 5,

        /// <summary>Another account took the player's place.</summary>
        AccountChange = 6,

        /// <summary>The game was suspended.</summary>
        Suspend = 7,

        /// <summary>The game quits.</summary>
        Quit = 8,
    }

    /// <summary>
    /// The answer to a pending invitation, an invitation that the player has not accepted
    /// in the platform's window, as Godot NetRumble and MonoGame NetRumble give it.
    /// When no play runs, the game accepts it at once. While a play runs, Practice or an online flow,
    /// the game asks the player first whether to leave the current match and join the friend's match.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>The question.</b> One question is open at a time. OK accepts the invitation, and the platform then gives
    /// it again as an accepted invitation, which the router of invitations takes as every other one: it ends the
    /// current play with no second question. Cancel or Back declines it, and the player stays. A newer pending
    /// invitation takes the place of the open one, which is declined, and the question stays open for the newer one.
    /// </para>
    /// <para>
    /// <b>The question closes itself.</b> When the play ends, when a change of the screens,
    /// such as a match that starts or ends, takes the question's dialog away, or when the invitation stops being
    /// valid while the question is open, the question closes with no answer and the invitation is declined.
    /// Godot and MonoGame do the same: a change of their screens takes the question's dialog away with no answer,
    /// so no join follows. The question has no time limit, because the player answers it.
    /// </para>
    /// <para>
    /// The class holds no address and calls no service: the invitation's own <see cref="PendingInvitation.Accept"/>
    /// reaches the platform. Each event tells the start-up one step for its line. Use it on the main thread only.
    /// </para>
    /// </remarks>
    public sealed class PendingInvitationQuestion
    {
        private readonly Func<bool> _playRuns;
        private PendingInvitation? _asked;

        /// <param name="playRuns">True while a play runs: Practice,
        /// or an online flow, from its entry to its end. Allocates nothing.</param>
        /// <exception cref="ArgumentNullException"><paramref name="playRuns"/> is null.</exception>
        public PendingInvitationQuestion(Func<bool> playRuns)
        {
            _playRuns = playRuns ?? throw new ArgumentNullException(nameof(playRuns));
        }

        /// <summary>
        /// The question opened for a pending invitation. Also raised when a newer invitation takes the open question.
        /// </summary>
        public event Action? Asked;

        /// <summary>The player answered the open question.</summary>
        public event Action<PendingAnswer>? Answered;

        /// <summary>The open question closed with no answer, and its invitation is declined.</summary>
        public event Action<PendingQuestionClose>? Closed;

        /// <summary>
        /// True while the question is open and the play still runs, so its dialog can show. A play that ended since
        /// the last <see cref="Tick"/> hides the dialog before the tick closes the question. Allocates nothing.
        /// </summary>
        public bool IsAsking => _asked is not null && _playRuns();

        /// <summary>
        /// A pending invitation arrived. When no play runs, the game accepts it at once.
        /// While a play runs, the question opens for it, in the place of an open one.
        /// </summary>
        /// <param name="invitation">The invitation, which nothing has answered yet.</param>
        /// <exception cref="ArgumentNullException"><paramref name="invitation"/> is null.</exception>
        public void Take(PendingInvitation invitation)
        {
            if (invitation is null)
            {
                throw new ArgumentNullException(nameof(invitation));
            }

            if (!_playRuns())
            {
                // A question that the end of the play left open closes before the newer invitation goes on.
                Close(PendingQuestionClose.PlayEnded);
                invitation.Accept();
                return;
            }

            Close(PendingQuestionClose.NewerInvitation);
            _asked = invitation;
            Asked?.Invoke();
        }

        /// <summary>
        /// The player chose OK: the game accepts the invitation of the open question. Does nothing while none is open.
        /// </summary>
        public void Join()
        {
            if (_asked is not { } asked)
            {
                return;
            }

            _asked = null;
            Answered?.Invoke(PendingAnswer.Join);
            asked.Accept();
        }

        /// <summary>
        /// The player chose Cancel or Back: the game declines the invitation
        /// of the open question. Does nothing while none is open.
        /// </summary>
        public void Stay()
        {
            if (_asked is not { } asked)
            {
                return;
            }

            _asked = null;
            asked.Decline();
            Answered?.Invoke(PendingAnswer.Stay);
        }

        /// <summary>
        /// Closes the open question when the play has ended. Call it once a frame. Allocates nothing.
        /// </summary>
        public void Tick()
        {
            if (_asked is not null && !_playRuns())
            {
                Close(PendingQuestionClose.PlayEnded);
            }
        }

        /// <summary>
        /// Closes the open question with no answer, and declines its invitation. Does nothing while none is open.
        /// </summary>
        public void Close(PendingQuestionClose reason)
        {
            if (_asked is not { } asked)
            {
                return;
            }

            _asked = null;
            asked.Decline();
            Closed?.Invoke(reason);
        }
    }
}
