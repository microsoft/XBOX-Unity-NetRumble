// The question before the game quits: "Exit NetRumble?", with OK and Cancel.
// Ported from Godot NetRumble main_menu_screen.gd and acquire_user_screen.gd.
#nullable enable

using NetRumble.Screens.Dialogs;
using NetRumble.Text;

namespace NetRumble.Screens.Menus
{
    /// <summary>The question that a screen asks before the game quits.</summary>
    internal static class QuitQuestion
    {
        /// <summary>A dialog that asks the player whether to quit, and quits the game on OK.</summary>
        public static DialogBox Ask(ScreenText text, GameExit exit)
        {
            var words = new DialogWords(
                text.Words(TextId.Quit),
                text.Words(TextId.QuitQuestion),
                text.Words(TextId.Ok),
                text.Words(TextId.Cancel));

            return new DialogBox(words, answer =>
            {
                if (answer == DialogAnswer.Accept)
                {
                    exit.Quit();
                }
            });
        }
    }
}
