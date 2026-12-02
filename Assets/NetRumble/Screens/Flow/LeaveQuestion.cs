// The question before the player leaves a match: "Leave the current match?", with OK and Cancel.
// Ported from Godot NetRumble lobby_screen.gd and game_menu_screen.gd.
#nullable enable

using System;
using NetRumble.Screens.Dialogs;
using NetRumble.Text;

namespace NetRumble.Screens.Flow
{
    /// <summary>The question that a play screen asks before the player leaves the play flow.</summary>
    internal static class LeaveQuestion
    {
        /// <summary>A dialog that asks the player whether to leave, and asks the flow to leave on OK.</summary>
        public static DialogBox Ask(ScreenText text, PlayFlow flow)
        {
            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (flow is null)
            {
                throw new ArgumentNullException(nameof(flow));
            }

            var words = new DialogWords(
                text.Words(TextId.LeaveMatch),
                text.Words(TextId.LeaveMatchQuestion),
                text.Words(TextId.Ok),
                text.Words(TextId.Cancel));

            return new DialogBox(words, answer =>
            {
                if (answer == DialogAnswer.Accept)
                {
                    flow.Leave();
                }
            });
        }
    }
}
