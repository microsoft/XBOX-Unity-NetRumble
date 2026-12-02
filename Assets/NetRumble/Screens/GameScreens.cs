// The screens that open each other, in one typed list that the start-up makes once.
#nullable enable

using System;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Screens.Menus;
using NetRumble.Screens.Records;
using NetRumble.Text;

namespace NetRumble.Screens
{
    /// <summary>
    /// The screens of the game that open each other, in one typed list. The start-up makes the
    /// list once, with everything that the screens need, and a screen opens the next screen
    /// only through it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each screen has one method here, so a screen that another screen opens cannot be
    /// missing: without it, the code does not compile. What the screens need comes in once,
    /// when the start-up makes the list, and the list checks every part then. So a missing part
    /// stops the start-up at once, and not later, when a player opens a screen. Dialogs and the
    /// loading screen take what they show from the screen that opens them, so they are not in
    /// the list.
    /// </para>
    /// <para>
    /// The list also tells the start-up when the main menu has shown, when it has shown the rows
    /// of Join Match, and when a sign-in screen waits for the player, so that the start-up writes
    /// its outcome lines. It tells when a sign-in screen has shown, and when the main menu has
    /// shown, so that a kept invitation waits until a screen takes input. The screens write none.
    /// </para>
    /// <para>
    /// It gives the sign-in screen and the main menu the invitation that waits for the player
    /// (<see cref="InvitationPrompt"/>): the sign-in screen asks the player to sign in and join the
    /// friend's match, and the main menu keeps it in front of the notice of a match that a suspend
    /// ended.
    /// </para>
    /// </remarks>
    public sealed class GameScreens
    {
        private readonly SignInRoutes _signIn;
        private readonly GameExit _exit;
        private readonly MainMenuParts _mainMenu;
        private readonly PlayerRecords _records;
        private readonly InvitationPrompt _invitation;
        private bool _registrationWarningShown;

        /// <param name="signIn">The ways to sign in, for the sign-in screen.</param>
        /// <param name="exit">Quit, where the platform offers it.</param>
        /// <param name="mainMenu">What every main menu shows besides the player:
        /// the play modes, the build line and the device's connection.</param>
        /// <param name="records">What the main menu's rows of the player's records open:
        /// the match history and the leaderboards.</param>
        /// <param name="invitation">The invitation that waits for the player,
        /// or <see cref="InvitationPrompt.None"/> in a session without invitations.</param>
        public GameScreens(
            SignInRoutes signIn,
            GameExit exit,
            MainMenuParts mainMenu,
            PlayerRecords records,
            InvitationPrompt invitation)
        {
            _signIn = signIn ?? throw new ArgumentNullException(nameof(signIn));
            _exit = exit ?? throw new ArgumentNullException(nameof(exit));
            _mainMenu = mainMenu ?? throw new ArgumentNullException(nameof(mainMenu));
            _records = records ?? throw new ArgumentNullException(nameof(records));
            _invitation = invitation ?? throw new ArgumentNullException(nameof(invitation));
        }

        /// <summary>
        /// The main menu has shown, with the name of this player and the number of the name's
        /// characters that the menu draws. Raised on the main thread, while the stack shows the menu.
        /// </summary>
        public event Action<PlatformUser, int>? MainMenuShown;

        /// <summary>The main menu has shown the rows of Join Match. Raised on the main thread.</summary>
        public event Action? JoinMatchRowsShown;

        /// <summary>
        /// A sign-in screen has shown, so no screen of the game takes
        /// input until the next main menu. Raised on the main thread.
        /// </summary>
        public event Action? SignInShown;

        /// <summary>
        /// A sign-in screen waits for the player: for any key, or for a choice of its rows.
        /// Raised on the main thread once for each wait, in the first frame in which the screen takes input.
        /// </summary>
        public event Action? SignInWaiting;

        /// <summary>True while an invitation waits for the player.</summary>
        internal bool InvitationWaits => _invitation.Waits;

        internal bool NeedsRegistrationWarning
            => !_registrationWarningShown && _mainMenu.PackageIdentity.State == PackageIdentityState.Missing;

        internal void MarkRegistrationWarningShown() => _registrationWarningShown = true;

        /// <summary>A new sign-in screen: the first screen of the game.</summary>
        public Screen AcquireUser() => new AcquireUserScreen(this, _signIn, _exit, quickStart: null, notice: null);

        /// <summary>
        /// A new sign-in screen after the XBOX account of the signed-in player signed out of the system.
        /// It says so until the player starts a sign-in again.
        /// </summary>
        public Screen AcquireUserAfterSignOut()
            => new AcquireUserScreen(this, _signIn, _exit, quickStart: null, notice: TextId.SignedOutOfXbox);

        /// <summary>
        /// A new sign-in screen that makes the choices of <paramref name="quickStart"/> for the player.
        /// </summary>
        /// <exception cref="ArgumentException">The quick start uses a
        /// sign-in route that this build does not allow.</exception>
        public Screen AcquireUser(QuickStart quickStart)
        {
            if (quickStart is null)
            {
                throw new ArgumentNullException(nameof(quickStart));
            }

            if (!_signIn.AllowsQuickStart(quickStart.SignIn))
            {
                throw new ArgumentException(
                    "This build does not allow the sign-in route of this quick start.",
                    nameof(quickStart));
            }

            return new AcquireUserScreen(this, _signIn, _exit, quickStart, notice: null);
        }

        /// <summary>
        /// A new sign-in screen after a resume, for the signed-in player of the platform. It starts the
        /// platform's sign-in at once, which loads the player's saves again, and then the main menu opens.
        /// When <paramref name="matchEnded"/> is true, because the suspend ended a match, the main menu says so.
        /// </summary>
        public Screen AcquireUserAfterResume(bool matchEnded)
            => new AcquireUserScreen(
                this,
                _signIn,
                _exit,
                QuickStart.AfterResume(_signIn.Platform, MenuNotice.AfterResume(matchEnded)),
                notice: null);

        /// <summary>
        /// A new main menu after a resume, for a player whose saves need no new load.
        /// When <paramref name="matchEnded"/> is true, because the suspend ended a match, it says so.
        /// </summary>
        public Screen MainMenuAfterResume(PlatformUser player, bool matchEnded)
            => MainMenu(
                player ?? throw new ArgumentNullException(nameof(player)),
                opensJoinMatchRows: false,
                MenuNotice.AfterResume(matchEnded));

        /// <summary>
        /// A new main menu for the signed-in player, with the rows of Join
        /// Match shown when <paramref name="opensJoinMatchRows"/> is true,
        /// and with a notice over it when <paramref name="notice"/> is not null.
        /// </summary>
        internal Screen MainMenu(PlatformUser player, bool opensJoinMatchRows = false, MenuNotice? notice = null)
            => new MainMenuScreen(this, player, _mainMenu, _exit, opensJoinMatchRows, notice);

        /// <summary>A new screen of the match history of <paramref name="player"/>, the signed-in player.</summary>
        internal Screen MatchHistory(PlatformUser player)
            => new MatchHistoryScreen(player ?? throw new ArgumentNullException(nameof(player)), _records.History);

        /// <summary>
        /// A new screen of the leaderboards, which reads the leaderboard when it opens,
        /// shows the last score submission, and offers View Profile on each row whose Xbox ID the services confirmed.
        /// </summary>
        internal Screen Leaderboards()
            => new LeaderboardsScreen(_records.Leaderboards, _records.Submissions, _records.ProfileCards);

        /// <summary>
        /// The main menu reports that it has shown, and how many characters of the player's name it draws.
        /// </summary>
        internal void ReportMainMenuShown(PlatformUser player, int drawnCharacters)
            => MainMenuShown?.Invoke(player, drawnCharacters);

        /// <summary>The main menu reports that it has shown the rows of Join Match.</summary>
        internal void ReportJoinMatchRowsShown() => JoinMatchRowsShown?.Invoke();

        /// <summary>A sign-in screen reports that it has shown.</summary>
        internal void ReportSignInShown() => SignInShown?.Invoke();

        /// <summary>A sign-in screen reports that it waits for the player.</summary>
        internal void ReportSignInWaiting() => SignInWaiting?.Invoke();

        /// <summary>The player declined, on the sign-in screen, the invitation that waits.</summary>
        internal void DeclineInvitation() => _invitation.Decline();
    }
}
