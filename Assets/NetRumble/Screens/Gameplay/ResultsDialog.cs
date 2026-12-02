// The dialog at the end of a match: the results of a match that ended, or the notice of a match that did not start.
// Ported from Godot NetRumble gameplay_screen.gd.
#nullable enable

using System;
using NetRumble.Core;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Flow;
using NetRumble.Text;

namespace NetRumble.Screens.Gameplay
{
    /// <summary>The dialog at the end of a match.</summary>
    internal static class ResultsDialog
    {
        /// <summary>
        /// The results of a match that ended (<see cref="MatchResultsScreen"/>), whose OK goes back to the lobby;
        /// or the notice of a match that did not start, whose OK leaves for the main menu. Back gives OK.
        /// </summary>
        /// <param name="players">The players of the match, for the names in the results.</param>
        public static Screen For(ScreenText text, MatchOutcome outcome, PlayerRoster players, PlayFlow flow)
        {
            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (outcome is null)
            {
                throw new ArgumentNullException(nameof(outcome));
            }

            if (players is null)
            {
                throw new ArgumentNullException(nameof(players));
            }

            if (flow is null)
            {
                throw new ArgumentNullException(nameof(flow));
            }

            if (outcome.Result is not { } result)
            {
                var notice = new DialogWords(
                    text.Words(TextId.MatchCanceled),
                    text.Words(TextId.MatchCanceledMessage),
                    text.Words(TextId.Ok));
                return new DialogBox(notice, _ => flow.Leave());
            }

            return new MatchResultsScreen(result, players, flow);
        }
    }
}
