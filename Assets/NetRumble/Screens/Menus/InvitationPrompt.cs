// The invitation that waits for the player, as the sign-in screen and main menu see it: if one waits, and its refusal.
#nullable enable

using System;

namespace NetRumble.Screens.Menus
{
    /// <summary>
    /// The invitation that waits for the player, as the sign-in screen and the main menu see it:
    /// whether the game keeps one, and the player's refusal of it. The start-up owns the invitation.
    /// The screens only read whether one waits and pass on the refusal.
    /// </summary>
    /// <remarks>
    /// <para>
    /// While an invitation waits, the sign-in screen asks the player to sign in and join the friend's match,
    /// and Back on that screen declines the invitation. After a resume, the main menu shows no notice of a match
    /// that the suspend ended while an invitation waits, because the invitation is why the player came back.
    /// </para>
    /// <para>Use it on the main thread only.</para>
    /// </remarks>
    public sealed class InvitationPrompt
    {
        private readonly Func<bool> _waits;
        private readonly Action _decline;

        /// <param name="waits">True while the game keeps an invitation whose join has not started.</param>
        /// <param name="decline">Drops the invitation that waits, as the player's refusal, with no message.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public InvitationPrompt(Func<bool> waits, Action decline)
        {
            _waits = waits ?? throw new ArgumentNullException(nameof(waits));
            _decline = decline ?? throw new ArgumentNullException(nameof(decline));
        }

        /// <summary>No invitation ever waits: the game has no invitations in this session.</summary>
        public static InvitationPrompt None { get; } = new InvitationPrompt(() => false, () => { });

        /// <summary>True while an invitation waits for the player.</summary>
        internal bool Waits => _waits();

        /// <summary>The player declined the invitation that waits. Does nothing while none waits.</summary>
        internal void Decline() => _decline();
    }
}
