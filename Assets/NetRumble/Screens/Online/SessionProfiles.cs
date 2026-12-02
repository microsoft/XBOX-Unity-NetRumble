// The profile card and the reports of the other players of the online session that runs, for the player's actions.
// Ported from Godot NetRumble net_manager.gd.
#nullable enable

using System;
using System.Diagnostics.CodeAnalysis;
using NetRumble.Core;
using NetRumble.Core.Online;
using NetRumble.Platform;
using NetRumble.Platform.Identity;
using NetRumble.Platform.Social;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The profile card and the reports of the other players of the online session that runs: View Profile and Report
    /// Player of the player's actions.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Both act only on a player whose Xbox ID XBOX services confirmed. The session knows each player's key
    /// from the player's authenticated Party endpoint (<see cref="IOnlineRoster.TryGetPlayerKey"/>), and
    /// <see cref="IPlayerNames"/> gives the confirmed ID of a key. A player with no confirmed ID gets neither action,
    /// as in Godot, so a report or a card never names the wrong player. The local player and the bots get neither.
    /// </para>
    /// <para>
    /// The ID never reaches a screen or a log. Call every member on the game's main thread.
    /// </para>
    /// </remarks>
    internal sealed class SessionProfiles
    {
        private readonly IOnlineRoster _roster;
        private readonly IPlayerNames _names;
        private readonly IProfileCards _cards;
        private readonly IPlayerReports _reports;

        /// <param name="roster">The online session that runs, which gives each player's key:
        /// Host Match and Join Match, or Quick Match.</param>
        /// <param name="names">The confirmed Xbox IDs of the other players.</param>
        /// <param name="cards">The platform's profile cards.</param>
        /// <param name="reports">The platform's reports.</param>
        public SessionProfiles(IOnlineRoster roster, IPlayerNames names, IProfileCards cards, IPlayerReports reports)
        {
            _roster = roster ?? throw new ArgumentNullException(nameof(roster));
            _names = names ?? throw new ArgumentNullException(nameof(names));
            _cards = cards ?? throw new ArgumentNullException(nameof(cards));
            _reports = reports ?? throw new ArgumentNullException(nameof(reports));
        }

        /// <summary>
        /// A report that <see cref="Report"/> started ended. Raised once for each such report, in a later update.
        /// </summary>
        public event Action<RequestId, PlatformResult>? ReportEnded
        {
            add => _reports.Sent += value;
            remove => _reports.Sent -= value;
        }

        /// <summary>
        /// True while the reports can go to the platform. When they cannot, Report Player opens the profile card of the
        /// player, which has the platform's own report.
        /// </summary>
        public bool ReportsGoToPlatform => _reports.IsAvailable;

        /// <summary>
        /// True when the player's actions offer Report Player and View Profile for <paramref name="player"/>: another
        /// person of the session whose Xbox ID XBOX services confirmed, while the platform can show a profile card.
        /// </summary>
        public bool CanAct(PlayerState player) => _cards.IsAvailable && TryGetXboxUserId(player, out _);

        /// <summary>
        /// Opens the platform's profile card of <paramref name="player"/>.
        /// Does nothing for a player with no confirmed Xbox ID.
        /// </summary>
        public void ShowProfile(PlayerState player)
        {
            if (TryGetXboxUserId(player, out var xboxUserId))
            {
                _cards.Show(xboxUserId);
            }
        }

        /// <summary>
        /// Starts a report of <paramref name="player"/> with <paramref name="reason"/>.
        /// Its end comes through <see cref="ReportEnded"/>.
        /// <see cref="RequestId.None"/>, and no report, for a player with no confirmed Xbox ID.
        /// </summary>
        public RequestId Report(PlayerState player, ReportReason reason)
            => TryGetXboxUserId(player, out var xboxUserId) ? _reports.Send(xboxUserId, reason) : RequestId.None;

        // Only another person of the session has a key: the local player and the bots have none.
        private bool TryGetXboxUserId(PlayerState player, [MaybeNullWhen(false)] out string xboxUserId)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            if (!player.IsLocalPlayer
                && !player.IsBot
                && _roster.TryGetPlayerKey(player.PeerId, out var key)
                && _names.TryGetXboxUserId(key, out var confirmed))
            {
                xboxUserId = confirmed;
                return true;
            }

            xboxUserId = null;
            return false;
        }
    }
}
