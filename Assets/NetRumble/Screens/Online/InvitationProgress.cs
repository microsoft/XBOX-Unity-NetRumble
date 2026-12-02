// The invitation under way, as its progress screen sees it: the step it shows, the player who joins, and Cancel.
#nullable enable

using System;
using NetRumble.Platform.Identity;

namespace NetRumble.Screens.Online
{
    /// <summary>The step of an invitation that its progress screen shows.</summary>
    public enum InvitationStep : byte
    {
        /// <summary>No invitation is under way: no request to join waits, and no join of an invitation runs.</summary>
        None = 0,

        /// <summary>
        /// The invitation waits for the player, for a screen, for another join, or for its next step. A progress screen
        /// that shows keeps its words, and no progress screen opens for this step.
        /// </summary>
        Waiting = 1,

        /// <summary>The game looks up the match of the player that the invitation names.</summary>
        FindingMatch = 2,

        /// <summary>The current play ends, or the shared cleanup still works on earlier online work.</summary>
        CleaningUp = 3,

        /// <summary>The online entry of the join checks the connection and the privileges.</summary>
        CheckingPermissions = 4,

        /// <summary>The join of the invited lobby, of its network, and the host's admission.</summary>
        Joining = 5,
    }

    /// <summary>
    /// The invitation that is under way, as its progress screen sees it: the step to show,
    /// the player who joins, and the player's Cancel. The start-up owns the invitation.
    /// The screens only read the step and the player, and pass on the Cancel.
    /// </summary>
    /// <remarks>Use it on the main thread only.</remarks>
    public sealed class InvitationProgress
    {
        private readonly Func<InvitationStep> _step;
        private readonly Action _cancel;
        private readonly Func<PlatformUser?> _player;

        /// <param name="step">The step of the invitation that is under way now. Allocates nothing.</param>
        /// <param name="cancel">Ends the invitation that is under way, as the player's Cancel, with no message.</param>
        /// <param name="player">
        /// The player who joins: the signed-in player of the online account, or null while none is. Allocates nothing.
        /// </param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public InvitationProgress(Func<InvitationStep> step, Action cancel, Func<PlatformUser?> player)
        {
            _step = step ?? throw new ArgumentNullException(nameof(step));
            _cancel = cancel ?? throw new ArgumentNullException(nameof(cancel));
            _player = player ?? throw new ArgumentNullException(nameof(player));
        }

        /// <summary>No invitation is ever under way: the game has no invitations in this session.</summary>
        public static InvitationProgress None { get; } =
            new InvitationProgress(() => InvitationStep.None, () => { }, () => null);

        /// <summary>The step of the invitation that is under way now.</summary>
        internal InvitationStep Step => _step();

        /// <summary>
        /// The player who joins, whose lobby and matches the play flow shows, or null while no player is signed in.
        /// </summary>
        internal PlatformUser? Player => _player();

        /// <summary>The player canceled the invitation that is under way. Does nothing while none is.</summary>
        internal void Cancel() => _cancel();
    }
}
