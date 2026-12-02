// A quick start: the choices the screens make at once, a way to sign in, then a play mode, menu or main menu notice.
#nullable enable

using System;

namespace NetRumble.Screens.Menus
{
    /// <summary>
    /// The choices that the screens make for the player at once: a way to sign in, and then a
    /// play mode, the main menu, the rows of Join Match, or a notice on the main menu. The
    /// development arguments make some: <c>--practice</c> starts the platform's sign-in, then Practice,
    /// and <c>--quick-signin</c> starts the platform's sign-in, then the main menu. A resume makes
    /// one: the platform's sign-in, which loads the saves again, then the main menu, with a
    /// notice when the suspend ended a match.
    /// </summary>
    /// <remarks>
    /// The sign-in screen starts the sign-in at once. When the sign-in works, the main menu
    /// opens, and the play mode starts as when the player chooses its row, or the menu shows
    /// the rows of Join Match. A quick start covers only its first sign-in. When that sign-in
    /// fails or stops, the sign-in screen shows what it shows to a player, with its choices,
    /// and it goes on as the normal sign-in screen.
    /// </remarks>
    public sealed class QuickStart
    {
        /// <param name="signIn">The way to sign in. It must be allowed for quick starts in this build.</param>
        /// <param name="playMode">The play mode that starts after the sign-in.</param>
        /// <exception cref="ArgumentException">This build cannot start the play mode.</exception>
        public QuickStart(SignInRoute signIn, PlayMode playMode)
            : this(
                signIn,
                playMode ?? throw new ArgumentNullException(nameof(playMode)),
                opensJoinMatchRows: false,
                menuNotice: null)
        {
            if (!playMode.IsAvailable)
            {
                throw new ArgumentException(
                    "A quick start needs a play mode that this build can start.",
                    nameof(playMode));
            }
        }

        private QuickStart(SignInRoute signIn, PlayMode? playMode, bool opensJoinMatchRows, MenuNotice? menuNotice)
        {
            SignIn = signIn ?? throw new ArgumentNullException(nameof(signIn));
            PlayMode = playMode;
            OpensJoinMatchRows = opensJoinMatchRows;
            MenuNotice = menuNotice;
        }

        /// <summary>The way to sign in.</summary>
        internal SignInRoute SignIn { get; }

        /// <summary>The play mode that starts after the sign-in, or null.</summary>
        internal PlayMode? PlayMode { get; }

        /// <summary>True when the main menu shows the rows of Join Match after the sign-in.</summary>
        internal bool OpensJoinMatchRows { get; }

        /// <summary>The notice that the main menu shows after the sign-in, or null.</summary>
        internal MenuNotice? MenuNotice { get; }

        /// <summary>A quick start that signs in, and then leaves the player on the main menu.</summary>
        /// <param name="signIn">The way to sign in. It must be allowed for quick starts in this build.</param>
        public static QuickStart ThenMainMenu(SignInRoute signIn)
            => new QuickStart(signIn, null, opensJoinMatchRows: false, menuNotice: null);

        /// <summary>A quick start that signs in, and then shows the rows of Join Match on the main menu.</summary>
        /// <param name="signIn">The way to sign in. It must be allowed for quick starts in this build.</param>
        public static QuickStart ThenJoinMatchRows(SignInRoute signIn)
            => new QuickStart(signIn, null, opensJoinMatchRows: true, menuNotice: null);

        /// <summary>
        /// The sign-in after a resume: the platform's sign-in at once, which loads the player's saves again,
        /// and then the main menu, with <paramref name="menuNotice"/> over it when it is not null.
        /// </summary>
        internal static QuickStart AfterResume(SignInRoute signIn, MenuNotice? menuNotice)
            => new QuickStart(signIn, null, opensJoinMatchRows: false, menuNotice);
    }
}
