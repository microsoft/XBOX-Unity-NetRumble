// The actions for the player of a leaderboard row: the player's name, View Profile for a confirmed Xbox ID, and Cancel.
// Ported from Godot NetRumble nr_player_actions.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Platform.Leaderboards;
using NetRumble.Screens.Dialogs;
using NetRumble.Text;

namespace NetRumble.Screens.Records
{
    /// <summary>
    /// The actions for the player of a row of the leaderboards:
    /// the popup of a player's actions (<see cref="PlayerActionsPopup"/>) with
    /// View Profile when the services confirmed the row's Xbox ID. Back closes it.
    /// </summary>
    internal sealed class LeaderboardPlayerScreen : PlayerActionsPopup
    {
        private readonly LeaderboardProfiles _profiles;
        private readonly LeaderboardEntry _entry;
        private readonly int _row;

        /// <param name="profiles">The profile cards of the rows of this visit of the leaderboards.</param>
        /// <param name="entry">The row's entry, for the player's name.</param>
        /// <param name="row">The index of the row in the read's answer.</param>
        public LeaderboardPlayerScreen(LeaderboardProfiles profiles, LeaderboardEntry entry, int row)
        {
            _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
            _entry = entry;
            _row = row;
        }

        protected override string PlayerName => _profiles.PlayerName(Text, _entry, _row);

        protected override TextId NoActionsText => !_profiles.CardsAvailable
            ? TextId.LeaderboardProfilesUnavailable
            : _profiles.State(_row) switch
            {
                LeaderboardProfileState.Pending => TextId.LeaderboardProfileChecking,
                LeaderboardProfileState.NoIdentity => TextId.LeaderboardProfileMissing,
                _ => TextId.LeaderboardProfileUnconfirmed,
            };

        protected override IReadOnlyList<PlayerAction> Actions()
            => _profiles.CanShow(_row)
                ? new[] { new PlayerAction(TextId.ViewProfile, ViewProfile) }
                : Array.Empty<PlayerAction>();

        // The system's card can cover the whole screen, so the popup closes under it and waits for nothing.
        private void ViewProfile()
        {
            _profiles.Show(_row);
            Close();
        }
    }
}
