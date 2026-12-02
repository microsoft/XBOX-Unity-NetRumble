// The actions for a friend in the list of friends to join: the name, View Profile when a profile card can show, Cancel.
// Ported from Godot NetRumble nr_player_actions.gd and from MonoGame
// NetRumble ProfileList.cs.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Platform.Social;
using NetRumble.Screens.Dialogs;
using NetRumble.Text;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The actions for a friend of the list of friends to join: the popup of a player's actions
    /// (<see cref="PlayerActionsPopup"/>) with View Profile while the platform can show a profile card. Back closes it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The friend's Xbox ID came from XBOX services with the player's friends,
    /// never from a claim of a player, so View Profile opens that friend's card through
    /// the one entry point of the profile cards (<see cref="IProfileCards.Show"/>),
    /// as the lists of the lobby, the results, the roster of the game menu and the leaderboards do.
    /// While the platform cannot show a card, the popup says that there is nothing to do for this friend.
    /// </para>
    /// <para>
    /// The system's card can cover the whole screen, so the popup closes under it and waits for nothing,
    /// and the list of the friends' profiles under it stays. The ID never shows, and never goes into a log.
    /// </para>
    /// </remarks>
    internal sealed class FriendActionsScreen : PlayerActionsPopup
    {
        private readonly IProfileCards _cards;
        private readonly Friend _friend;

        /// <param name="cards">The platform's profile cards.</param>
        /// <param name="friend">The friend whose actions the popup offers, from the list of friends to join.</param>
        /// <exception cref="ArgumentException"><paramref name="friend"/>
        /// is the default value, which names no friend.</exception>
        public FriendActionsScreen(IProfileCards cards, Friend friend)
        {
            _cards = cards ?? throw new ArgumentNullException(nameof(cards));
            if (friend.XboxUserId.Length == 0)
            {
                throw new ArgumentException("The actions are for a friend of the list.", nameof(friend));
            }

            _friend = friend;
        }

        protected override string PlayerName => Text.PlayerName(_friend);

        protected override IReadOnlyList<PlayerAction> Actions()
            => _cards.IsAvailable
                ? new[] { new PlayerAction(TextId.ViewProfile, ViewProfile) }
                : Array.Empty<PlayerAction>();

        // The system's card can cover the whole screen, so the popup closes under it and waits for nothing.
        private void ViewProfile()
        {
            _cards.Show(_friend.XboxUserId);
            Close();
        }
    }
}
