// An online session that the play flow runs: Host Match and Join Match, or Quick Match, with its chat and end words.
#nullable enable

using System;
using NetRumble.Screens.Flow;
using NetRumble.Text;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// An online session that the play flow runs: the session of Host Match or Join Match, or a Quick Match.
    /// The flow's runner starts it after its opening, and when its screens close, the player leaves a
    /// session that still runs and the runner stops following it (<see cref="IDisposable.Dispose"/>).
    /// </summary>
    internal interface IOnlinePlaySession : IPlaySession, IDisposable
    {
        /// <summary>The chat of the session: voice in the lobby, and typed text in a match.</summary>
        SessionChat Chat { get; }

        /// <summary>
        /// The profile cards and the reports of the other players of the session, for the player's actions.
        /// </summary>
        SessionProfiles Profiles { get; }

        /// <summary>
        /// The invitations to the session: whether the player can invite friends now, and the platform's window.
        /// </summary>
        ISessionInvitations Invitations { get; }

        /// <summary>The system keyboard, where a player of a gamepad types the chat message of a match.</summary>
        SystemKeyboard Keyboard { get; }

        /// <summary>
        /// Gets the words that the main menu shows after the session ended by itself,
        /// such as the host's leave. False while the session runs, and for an end that shows no words:
        /// the player's own leave, a suspend, a sign-out and a quit.
        /// </summary>
        bool TryGetEndWords(out FailureMessage words);
    }
}
