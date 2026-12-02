// The friends whose profile card the list of friends to join can open: one row for each from its last read, and Cancel.
// Ported from MonoGame NetRumble ProfileList.cs and FriendList.cs.
#nullable enable

using System;
using NetRumble.Core.Online;
using NetRumble.Platform.Social;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Focus;
using NetRumble.Text;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The friends whose profile card the player can open from the list of friends to join:
    /// a popup over that list with a row for each friend of its last read, and Cancel. Back closes it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A row of the list of friends to join joins the friend's match, so, as MonoGame NetRumble does,
    /// that list opens this list of the friends' profiles (XR-047). It holds the people of the list's last read whose
    /// profile card the player can open: every friend, with an activity in this game or not, and each person whom the
    /// list of friends to join shows, once, sorted by name. A press of a friend opens the actions for that friend
    /// (<see cref="FriendActionsScreen"/>), the popup that every list of players shares, with View Profile. The card
    /// is the platform's window, and this list stays under it, so the next friend's card is near, as in MonoGame.
    /// </para>
    /// <para>
    /// The rows follow the list of friends: a change of its answer, such as a change of the signed-in player,
    /// shows the rows again, and with no friend the list says that there are no profiles to show.
    /// A name comes only from <see cref="ScreenText.PlayerName(in Friend)"/>, so a run that masks identities
    /// shows no name, and the row shows its words with rich text off. The Xbox ID of a friend never shows.
    /// More rows than the list shows at once scroll, and the focus keeps its row in view.
    /// </para>
    /// </remarks>
    internal sealed class FriendProfilesScreen : Screen
    {
        // The rows that show at once: as many as the list of friends to join under this list.
        private const int VisibleRows = 5;

        private readonly FriendJoins _friends;
        private readonly IProfileCards _cards;
        private RectTransform? _content;
        private MenuList? _rows;

        /// <param name="friends">The game's list of friends to join,
        /// which gives the friends of the profile cards.</param>
        /// <param name="cards">The platform's profile cards.</param>
        public FriendProfilesScreen(FriendJoins friends, IProfileCards cards)
        {
            _friends = friends ?? throw new ArgumentNullException(nameof(friends));
            _cards = cards ?? throw new ArgumentNullException(nameof(cards));
        }

        public override bool IsPopup => true;

        protected override Selectable? FirstFocus => _rows?.FirstFocus;

        protected override void Build(RectTransform root)
        {
            var body = DialogPanel.BuildEmpty(root, Text, Text.Words(TextId.FriendProfilesTitle));

            var list = ScreenShapes.Child(body, "Friends");
            var size = list.gameObject.AddComponent<LayoutElement>();
            size.minHeight = (VisibleRows * MenuList.RowPitch) - (MenuList.RowPitch - MenuList.RowHeight);
            size.preferredHeight = size.minHeight;
            _content = ScrollList.Create(list, "Friend Rows").Content;

            _friends.Changed += ShowFriends;
            ShowFriends();
        }

        // The list of friends to join under this list owns the reads
        // and ends them, so this list only stops following it.
        protected override void OnClosed() => _friends.Changed -= ShowFriends;

        // The rows again after each change of the list of friends:
        // each friend, or the note that there is none, then Cancel.
        private void ShowFriends()
        {
            var rows = MenuList.VerticalInPlace(
                _content ?? throw new InvalidOperationException("The screen has not been built."),
                this);
            var friends = _friends.Profiles;

            if (friends.Count == 0)
            {
                rows.AddMessage(Text.Words(TextId.FriendProfilesEmpty), TextStyles.Body);
            }

            for (var index = 0; index < friends.Count; index++)
            {
                var friend = friends[index];
                rows.AddPlayerButton(Text.PlayerName(friend), () => OpenActions(friend));
            }

            rows.AddButton(TextId.Cancel, Close);
            _rows = rows;

            // Nothing happens while another screen covers this one, so the focus stays on that screen.
            FocusFirst();
        }

        private void OpenActions(Friend friend) => Stack.Push(new FriendActionsScreen(_cards, friend));
    }
}
