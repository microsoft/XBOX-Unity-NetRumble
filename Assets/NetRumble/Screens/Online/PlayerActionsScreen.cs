// The player's actions for another player of an online session: Mute or Unmute, Report Player, View Profile, Cancel.
// Ported from Godot NetRumble nr_player_actions.gd and lobby_screen.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core;
using NetRumble.Platform.Social;
using NetRumble.Screens.Dialogs;
using NetRumble.Text;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The player's actions for another player of an online session: the popup of a player's actions
    /// (<see cref="PlayerActionsPopup"/>) with the actions that the session offers for that player. Back closes it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The lobby's roster, the results of a match and the roster of the game menu open it. The actions come from what
    /// the session says is possible for the player, so an action that cannot work is absent, not offered and refused,
    /// as in Godot. Mute Player or Unmute Player shows while the XBOX rules allow voice with the player.
    /// Report Player and View Profile show for a player whose Xbox ID XBOX services confirmed, while the
    /// platform can show a profile card. So the local player and a bot get the note that there is nothing to do.
    /// </para>
    /// <para>
    /// A mute takes effect at once, and the popup closes. View Profile opens the platform's profile card,
    /// and the popup closes under it, as in Godot. Report Player opens the reasons of a report over the popup.
    /// When no report can go to the platform, it opens the profile card instead,
    /// which has the platform's own report. A picked reason replaces the popup and the reasons with
    /// the report while it goes, so the report's end returns to the list that opened the popup.
    /// </para>
    /// <para>
    /// A player who left while the popup is open has no action left, so a press does nothing.
    /// </para>
    /// </remarks>
    internal sealed class PlayerActionsScreen : PlayerActionsPopup
    {
        private readonly SessionChat _chat;
        private readonly SessionProfiles _profiles;
        private readonly PlayerState _player;

        /// <param name="chat">The chat of the session, which mutes and unmutes.</param>
        /// <param name="profiles">The profile cards and the reports of the session's other players.</param>
        /// <param name="player">The player whose actions the popup offers.</param>
        public PlayerActionsScreen(SessionChat chat, SessionProfiles profiles, PlayerState player)
        {
            _chat = chat ?? throw new ArgumentNullException(nameof(chat));
            _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
            _player = player ?? throw new ArgumentNullException(nameof(player));
        }

        protected override string PlayerName => Text.PlayerName(_player);

        protected override IReadOnlyList<PlayerAction> Actions()
        {
            var actions = new List<PlayerAction>(3);

            if (_chat.CanMute(_player))
            {
                actions.Add(
                    new PlayerAction(_chat.IsMuted(_player) ? TextId.UnmutePlayer : TextId.MutePlayer, ToggleMute));
            }

            if (_profiles.CanAct(_player))
            {
                actions.Add(new PlayerAction(TextId.ReportPlayer, OpenReport));
                actions.Add(new PlayerAction(TextId.ViewProfile, ViewProfile));
            }

            return actions;
        }

        private void ToggleMute()
        {
            _chat.ToggleMute(_player);
            Close();
        }

        // The reasons of a report, or the profile card when no report can go to the platform.
        private void OpenReport()
        {
            if (!_profiles.ReportsGoToPlatform)
            {
                ViewProfile();
                return;
            }

            Stack.Push(new ReportReasonsScreen(ReportTitle(), SendReport));
        }

        // The system's card can cover the whole screen, so the popup closes under it and waits for nothing.
        private void ViewProfile()
        {
            _profiles.ShowProfile(_player);
            Close();
        }

        private void SendReport(ReportReason reason)
            => Stack.ReplaceFrom(this, new ReportSendScreen(_profiles, _player, reason, ReportTitle()));

        private string ReportTitle() => Text.Words(TextId.ReportPlayerTitle, TextArgument.Text("player", ShownName()));
    }
}
