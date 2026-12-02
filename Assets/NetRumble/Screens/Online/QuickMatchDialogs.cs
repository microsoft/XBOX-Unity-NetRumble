// The dialogs of a Quick Match lobby: the question of Back, and why the last search or private start stopped.
// Ported from Godot NetRumble lobby_screen.gd.
#nullable enable

using System;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Flow;
using NetRumble.Text;

namespace NetRumble.Screens.Online
{
    /// <summary>The dialogs that the lobby of a Quick Match shows.</summary>
    internal static class QuickMatchDialogs
    {
        /// <summary>
        /// The question of Back in the lobby of a Quick Match, as Godot asks it. While the player can cancel:
        /// "Cancel Search", or "Cancel Private Match" while the full group starts its private match,
        /// and OK cancels; the group gathers again. Else "Leave Group", and OK leaves through the flow.
        /// </summary>
        public static DialogBox Back(ScreenText text, QuickMatchSession session, PlayFlow flow)
        {
            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (session is null)
            {
                throw new ArgumentNullException(nameof(session));
            }

            if (flow is null)
            {
                throw new ArgumentNullException(nameof(flow));
            }

            if (session.IsCancellable)
            {
                var privateStart = session.IsStartingPrivateMatch;
                var cancel = new DialogWords(
                    text.Words(privateStart ? TextId.CancelPrivateMatch : TextId.CancelSearch),
                    text.Words(privateStart ? TextId.CancelPrivateMatchQuestion : TextId.CancelSearchQuestion),
                    text.Words(TextId.Ok),
                    text.Words(TextId.Cancel));

                return new DialogBox(cancel, answer =>
                {
                    if (answer == DialogAnswer.Accept)
                    {
                        session.Cancel();
                    }
                });
            }

            var leave = new DialogWords(
                text.Words(TextId.LeaveGroup),
                text.Words(TextId.LeaveGroupQuestion),
                text.Words(TextId.Ok),
                text.Words(TextId.Cancel));

            return new DialogBox(leave, answer =>
            {
                if (answer == DialogAnswer.Accept)
                {
                    flow.Leave();
                }
            });
        }

        /// <summary>
        /// The notice of why the last search or private start stopped, with one OK button:
        /// "Search Ended" or "Private Match Not Started", as Godot shows it.
        /// </summary>
        /// <param name="closed">Runs once the notice has left the stack.</param>
        public static DialogBox StopReason(ScreenText text, TextId title, TextId words, Action closed)
        {
            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (closed is null)
            {
                throw new ArgumentNullException(nameof(closed));
            }

            return new DialogBox(
                new DialogWords(text.Words(title), text.Words(words), text.Words(TextId.Ok)),
                _ => closed());
        }
    }
}
