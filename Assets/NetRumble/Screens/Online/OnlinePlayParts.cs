// What the online play screens need from the start-up: the match flows, chat, invitations, reports and the keyboard.
#nullable enable

using System;
using NetRumble.Core.Matchmaking;
using NetRumble.Core.Net;
using NetRumble.Core.Online;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Social;
using NetRumble.Text;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// What the screens of online play need from the start-up: the one entry point of Host Match and Join Match,
    /// the one of Quick Match, the chat of the signed-in player, the shared cleanup of online play,
    /// whose work a failed attempt waits for, the confirmed names of the other players,
    /// the invitations to the session that runs, the platform's reports and profile cards of the other players,
    /// and the system keyboard of the entries of a join code and of a chat message.
    /// </summary>
    /// <remarks>
    /// The start-up makes it once, when online play runs in this session of the game, and it checks every part then.
    /// Without online play, the screens get none, and they say that online play is unavailable.
    /// </remarks>
    public sealed class OnlinePlayParts
    {
        /// <param name="flows">The one entry point of Host Match and Join Match.</param>
        /// <param name="quickMatch">The one entry point of Quick Match.</param>
        /// <param name="chat">The chat of the signed-in player.</param>
        /// <param name="cleanup">The shared cleanup of online play.</param>
        /// <param name="names">The gamertags of the other players whom XBOX services confirmed.</param>
        /// <param name="invitations">The invitations to the session that runs,
        /// for the empty slots of its lobby.</param>
        /// <param name="reports">The platform's reports of other players.</param>
        /// <param name="cards">The platform's profile cards of other players.</param>
        /// <param name="keyboard">The system keyboard,
        /// where a player of a gamepad types a join code or a chat message.</param>
        public OnlinePlayParts(
            HostAndJoin flows,
            QuickMatch quickMatch,
            MatchChat chat,
            MultiplayerCleanup cleanup,
            IPlayerNames names,
            ISessionInvitations invitations,
            IPlayerReports reports,
            IProfileCards cards,
            SystemKeyboard keyboard)
        {
            Flows = flows ?? throw new ArgumentNullException(nameof(flows));
            QuickMatch = quickMatch ?? throw new ArgumentNullException(nameof(quickMatch));
            Chat = chat ?? throw new ArgumentNullException(nameof(chat));
            Cleanup = cleanup ?? throw new ArgumentNullException(nameof(cleanup));
            Names = names ?? throw new ArgumentNullException(nameof(names));
            Invitations = invitations ?? throw new ArgumentNullException(nameof(invitations));
            Reports = reports ?? throw new ArgumentNullException(nameof(reports));
            ProfileCards = cards ?? throw new ArgumentNullException(nameof(cards));
            Keyboard = keyboard ?? throw new ArgumentNullException(nameof(keyboard));
            OtherPlayers = new SessionPlayerNames(new IOnlineRoster[] { flows, quickMatch }, names);
        }

        /// <summary>
        /// The names of the other players of the session that runs, for the one function
        /// that makes every player name on screen. Give it to <see cref="ScreenText"/>.
        /// </summary>
        public IOtherPlayerNames OtherPlayers { get; }

        /// <summary>The one entry point of Host Match and Join Match.</summary>
        internal HostAndJoin Flows { get; }

        /// <summary>The one entry point of Quick Match.</summary>
        internal QuickMatch QuickMatch { get; }

        /// <summary>The chat of the signed-in player.</summary>
        internal MatchChat Chat { get; }

        /// <summary>The shared cleanup of online play.</summary>
        internal MultiplayerCleanup Cleanup { get; }

        /// <summary>The gamertags of the other players, which tell when a name arrives.</summary>
        internal IPlayerNames Names { get; }

        /// <summary>The platform's reports of other players.</summary>
        internal IPlayerReports Reports { get; }

        /// <summary>The platform's profile cards of other players.</summary>
        internal IProfileCards ProfileCards { get; }

        /// <summary>
        /// The system keyboard of the entries of a join code and of a chat message, for a player of a gamepad.
        /// </summary>
        internal SystemKeyboard Keyboard { get; }

        /// <summary>
        /// The invitations to the session that runs:
        /// whether the player can invite friends now, and the platform's window.
        /// </summary>
        internal ISessionInvitations Invitations { get; }

        /// <summary>
        /// The words of a shared cleanup that is stuck, or that needs a restart of the game:
        /// they say why online play stays closed, so an attempt that ended shows them
        /// in place of its own words. Null while the cleanup is clear or still runs.
        /// </summary>
        internal FailureMessage? StuckCleanupWords()
        {
            var readiness = Cleanup.Readiness;

            return readiness is CleanupReadiness.RecoveryLimitMissing or CleanupReadiness.RestartRequired
                && FailureMessages.TryFor(readiness, out var words)
                ? words
                : null;
        }
    }
}
