// The question about a pending invitation, as the screens see it: whether it asks now, and the player's OK or Cancel.
// Ported from Godot NetRumble invite_router.gd and MonoGame
// NetRumble InviteRouter.cs.
#nullable enable

using System;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The question about a pending invitation, as the screens see it:
    /// whether it asks now, and the player's answer. The start-up owns the question.
    /// The screens only read whether it asks, show its dialog while it does, and pass on the answer.
    /// </summary>
    /// <remarks>Use it on the main thread only.</remarks>
    public sealed class InvitationQuestion
    {
        private readonly Func<bool> _isAsking;
        private readonly Action _join;
        private readonly Action _stay;
        private readonly Action _screenChanged;

        /// <param name="isAsking">True while the question is open and the play still runs. Allocates nothing.</param>
        /// <param name="join">The player's OK: leave the current play and join the friend's match.</param>
        /// <param name="stay">The player's Cancel or Back: stay, and decline the invitation.</param>
        /// <param name="screenChanged">
        /// A change of the screens took the question's dialog away with no answer:
        /// the question closes, and the invitation is declined.
        /// </param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public InvitationQuestion(Func<bool> isAsking, Action join, Action stay, Action screenChanged)
        {
            _isAsking = isAsking ?? throw new ArgumentNullException(nameof(isAsking));
            _join = join ?? throw new ArgumentNullException(nameof(join));
            _stay = stay ?? throw new ArgumentNullException(nameof(stay));
            _screenChanged = screenChanged ?? throw new ArgumentNullException(nameof(screenChanged));
        }

        /// <summary>No question ever opens: the game has no invitations in this session.</summary>
        public static InvitationQuestion None { get; } =
            new InvitationQuestion(() => false, () => { }, () => { }, () => { });

        /// <summary>True while the question is open and the play still runs: its dialog shows.</summary>
        internal bool IsAsking => _isAsking();

        /// <summary>The player chose OK. Does nothing while no question is open.</summary>
        internal void Join() => _join();

        /// <summary>The player chose Cancel, or Back. Does nothing while no question is open.</summary>
        internal void Stay() => _stay();

        /// <summary>
        /// The question's dialog left the screens with no answer. Does nothing while no question is open.
        /// </summary>
        internal void ScreenChanged() => _screenChanged();
    }
}
