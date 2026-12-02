// The host's dialog after a lobby lock or unlock failed: why, then Try Again with Stay In Lobby or Leave Match.
// Ported from Godot NetRumble lobby_screen.gd.
#nullable enable

using System;
using NetRumble.Core.Online;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Flow;
using NetRumble.Text;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The host's dialog after a lock or an unlock of its lobby failed. After a lock:
    /// "Could Not Start Match", with Try Again and Stay In Lobby. After an unlock:
    /// "Match Still Closed", with Try Again and Leave Match. Back gives the second choice, as in Godot.
    /// </summary>
    /// <remarks>
    /// The session waits in its failure step for the host's answer, with nothing in flight,
    /// so the dialog has no deadline. The answer reaches only the session that showed the dialog:
    /// a session that ended behind the dialog takes none, and its end closes the lobby and the dialog.
    /// </remarks>
    internal sealed class LobbyChangeDialog : DialogScreen<DialogAnswer>
    {
        private readonly HostedSessionStep _step;
        private readonly FailureMessage _reason;

        private LobbyChangeDialog(HostedSessionStep step, FailureMessage reason, Action<DialogAnswer> answered)
            : base(answered)
        {
            _step = step;
            _reason = reason;
        }

        protected override string Title
            => Text.Words(_step == HostedSessionStep.LockFailed ? TextId.CouldNotStartMatch : TextId.MatchStillClosed);

        protected override string Message
            => Text.Words(
                _step == HostedSessionStep.LockFailed
                    ? TextId.CouldNotStartMatchMessage
                    : TextId.MatchStillClosedMessage,
                TextArgument.Text("reason", Text.Words(_reason)));

        protected override bool ReportsFailure => true;

        protected override DialogAnswer BackAnswer => DialogAnswer.Cancel;

        protected override (string Words, DialogAnswer Answer)[] Buttons
            => new[]
            {
                (Text.Words(TextId.TryAgain), DialogAnswer.Accept),
                (Text.Words(
                    _step == HostedSessionStep.LockFailed
                        ? TextId.StayInLobby
                        : TextId.LeaveMatch), DialogAnswer.Cancel),
            };

        /// <summary>
        /// The dialog of the failure that <paramref name="session"/> waits in now,
        /// or null when it waits in none. Try Again sends the lock or the unlock again;
        /// Stay In Lobby keeps the host in its lobby; Leave Match leaves through <paramref name="flow"/>.
        /// </summary>
        /// <param name="answered">Runs after each answer, once the dialog has left the stack.</param>
        public static LobbyChangeDialog? For(OnlinePlaySession session, PlayFlow flow, Action answered)
        {
            if (session is null)
            {
                throw new ArgumentNullException(nameof(session));
            }

            if (flow is null)
            {
                throw new ArgumentNullException(nameof(flow));
            }

            if (answered is null)
            {
                throw new ArgumentNullException(nameof(answered));
            }

            if (session.FailureDialog is not { } step)
            {
                return null;
            }

            return new LobbyChangeDialog(step, FailureMessages.ForLobbyChange(session.Failure), answer =>
            {
                answered();

                if (answer == DialogAnswer.Accept)
                {
                    session.TryAgain();
                }
                else if (step == HostedSessionStep.LockFailed)
                {
                    session.StayInLobby();
                }
                else
                {
                    flow.Leave();
                }
            });
        }
    }
}
