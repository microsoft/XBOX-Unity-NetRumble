// The game's reactions to the system's changes to the online player's account: commit, end play, sign in again.
// Godot NetRumble reacts to these changes in services.gd and main.gd.
#nullable enable

using System;
using NetRumble.Platform.Identity;
using NetRumble.Screens;

namespace NetRumble.Startup
{
    /// <summary>
    /// The game's reactions to the changes that the system makes to the XBOX account of the online player.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The online account reacts first: it keeps or releases the saves,
    /// signs the player out of PlayFab, and checks the communications privilege again.
    /// Then it raises <see cref="IIdentityService.AccountChanged"/>, and this class does what the game does about it.
    /// The account raises each change before it takes the next one, so the commit at the start of a sign-out
    /// finds the player signed in and the saves bound, also when the end of the sign-out has come too:
    /// </para>
    /// <list type="bullet">
    /// <item>The account starts to sign out: the game commits its saves while the account is still signed in.
    /// The game writes each save at once, such as the match history when a match ends,
    /// and the player's settings when they change, so the commit writes the settings
    /// only when a change still waits, for example after a save that failed.</item>
    /// <item>The account has signed out: the game ends the play of that player,
    /// and it shows the sign-in screen again, with a notice that says why.</item>
    /// <item>The account signed in again, or its privileges changed: nothing of the game keeps an answer
    /// that these change. The chat of a later task checks the communications privilege again then.</item>
    /// <item>The account's gamertag changed: the player's name gives the new gamertag already,
    /// and the main menu reads the name in each frame that takes input,
    /// so it shows the new name then. A lobby or a match that runs keeps its names.</item>
    /// </list>
    /// <para>
    /// The online account raises the event from its update, on the main thread,
    /// so the screens can change at once. Each change writes its outcome line,
    /// and then each reaction writes its own, so a log reader can follow a sign-out.
    /// </para>
    /// </remarks>
    internal sealed class AccountReactions : IDisposable
    {
        private readonly IIdentityService _account;
        private readonly ScreenStack _stack;
        private readonly GameScreens _screens;
        private readonly Action _endPlay;
        private readonly SaveCommit _commit;

        /// <param name="account">The online account, whose player's changes this class follows.</param>
        /// <param name="stack">The screens, which the sign-in screen replaces after a sign-out.</param>
        /// <param name="screens">The screens of the game, for the sign-in screen.</param>
        /// <param name="endPlay">Ends the play that runs, such as a Practice match.</param>
        /// <param name="commit">The one commit of the game, which writes its outcome line.</param>
        public AccountReactions(
            IIdentityService account,
            ScreenStack stack,
            GameScreens screens,
            Action endPlay,
            SaveCommit commit)
        {
            _account = account ?? throw new ArgumentNullException(nameof(account));
            _stack = stack ?? throw new ArgumentNullException(nameof(stack));
            _screens = screens ?? throw new ArgumentNullException(nameof(screens));
            _endPlay = endPlay ?? throw new ArgumentNullException(nameof(endPlay));
            _commit = commit ?? throw new ArgumentNullException(nameof(commit));
            _account.AccountChanged += OnAccountChanged;
        }

        /// <summary>Stops following the changes, at the end of the game.</summary>
        public void Dispose() => _account.AccountChanged -= OnAccountChanged;

        private void OnAccountChanged(AccountChange change)
        {
            AccountChangeOutcomes.ChangeTaken(change, _account.CurrentUser);

            switch (change)
            {
                // The saves are still bound to the player, so a change that waits reaches that player's saves.
                case AccountChange.SigningOut:
                    _commit.Commit();
                    break;

                case AccountChange.SignedOut:
                    ReturnToSignIn();
                    break;
            }
        }

        /// <summary>Ends the play of the player who signed out, and shows the sign-in screen with the notice.</summary>
        private void ReturnToSignIn()
        {
            _endPlay();
            _stack.ReplaceAll(_screens.AcquireUserAfterSignOut());
            AccountChangeOutcomes.ReturnedToSignIn();
        }
    }
}
