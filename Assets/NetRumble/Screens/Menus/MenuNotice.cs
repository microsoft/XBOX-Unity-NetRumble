// A notice that the main menu shows over itself when it opens, such as the end of a match at a suspend.
#nullable enable

using NetRumble.Screens.Dialogs;
using NetRumble.Text;

namespace NetRumble.Screens.Menus
{
    /// <summary>
    /// A notice that the main menu shows over itself when it opens: a title and a message from
    /// the string table, with Back.
    /// </summary>
    internal sealed class MenuNotice
    {
        private MenuNotice(TextId title, FailureMessage message)
        {
            Title = title;
            Message = message;
        }

        /// <summary>The title of the notice.</summary>
        public TextId Title { get; }

        /// <summary>The message of the notice, and its next step.</summary>
        public FailureMessage Message { get; }

        /// <summary>The notice after a resume, when the suspend ended a match.</summary>
        public static MenuNotice MatchLeftAtSuspend()
            => new MenuNotice(TextId.MatchEnded, FailureMessages.ForMatchLeftAtSuspend());

        /// <summary>The notice after a resume when <paramref name="matchEnded"/> is true, or null.</summary>
        public static MenuNotice? AfterResume(bool matchEnded) => matchEnded ? MatchLeftAtSuspend() : null;

        /// <summary>Makes the dialog of the notice. Its only choice is Back.</summary>
        public Screen MakeDialog() => new FailureNotice(Title, Message, _ => { });
    }
}
