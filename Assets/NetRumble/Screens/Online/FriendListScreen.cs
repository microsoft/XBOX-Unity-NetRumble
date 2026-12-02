// The Join Friend list: friends whose match the player can join now, with its players, Refresh, profiles and Cancel.
// Ported from Godot NetRumble nr_friend_list.gd and nr_friend_list.tscn,
// and from MonoGame NetRumble FriendList.cs.
#nullable enable

using System;
using NetRumble.Core.Online;
using NetRumble.Platform.Social;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Focus;
using NetRumble.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The list of friends to join: a popup over the main menu with each friend whose match the
    /// player can join now, then Refresh, View a Friend's Profile, and Cancel. Back closes it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// As in Godot, the list reads the friends' activities when it opens and at each Refresh,
    /// and says that it looks for friends while the read runs. Within the wait of the list's reads,
    /// an open and a Refresh show the answer of the last read again with no read (<see cref="FriendJoins"/>),
    /// so Refresh shows turned off until the wait from the start of that read has passed, and it turns on then.
    /// With no friend to join, also after a failed read, it says that none of the friends has a joinable match,
    /// and offers Cancel, with View a Friend's Profile when the read named a friend; Refresh shows with the friends.
    /// The list asks nothing about the player's privileges: the join of a choice passes the one online entry check.
    /// </para>
    /// <para>
    /// Each row shows the friend's name and the players of the match, or the name alone when the activity
    /// gives no most players. The name comes only from <see cref="ScreenText.PlayerName(in FriendActivity)"/>,
    /// so a run that masks identities shows no name, and the row shows its words with rich text off.
    /// Each row also shows the friend's gamer picture, as MonoGame's list of friends to join does,
    /// except in a run that masks identities (<see cref="PlayerPictures"/>). The friends come sorted by name.
    /// More rows than the list shows at once scroll, and the focus keeps its row in view.
    /// </para>
    /// <para>
    /// A row of a friend joins, so, as in MonoGame NetRumble, View a Friend's Profile opens every
    /// friend of the last read, and each person whom this list shows, whose profile cards the
    /// player can open (<see cref="FriendProfilesScreen"/>, XR-047). It shows while the platform
    /// can show a profile card and the read named a friend, also when no friend can be joined.
    /// </para>
    /// <para>
    /// A choice closes the list, and its request to join goes to the start-up,
    /// which keeps it as it keeps an invitation. The list forgets the friends when it closes.
    /// </para>
    /// </remarks>
    internal sealed class FriendListScreen : Screen
    {
        // The rows that show at once, about as high as the list in Godot's panel:
        // three friends with Refresh and Cancel.
        private const int VisibleRows = 5;

        private readonly InvitationScreens _screens;
        private readonly FriendJoins _friends;
        private readonly IProfileCards _cards;
        private TextMeshProUGUI? _status;
        private RectTransform? _content;
        private MenuList? _rows;

        // Refresh while it is turned off, until the list may read again; then null.
        private MenuRow? _waitingRefresh;

        /// <param name="screens">The screens of invitations, which pass the player's choice on.</param>
        /// <param name="friends">The game's list of friends to join.</param>
        /// <param name="cards">The platform's profile cards, for View a Friend's Profile.</param>
        public FriendListScreen(InvitationScreens screens, FriendJoins friends, IProfileCards cards)
        {
            _screens = screens ?? throw new ArgumentNullException(nameof(screens));
            _friends = friends ?? throw new ArgumentNullException(nameof(friends));
            _cards = cards ?? throw new ArgumentNullException(nameof(cards));
        }

        public override bool IsPopup => true;

        protected override Selectable? FirstFocus => _rows?.FirstFocus;

        protected override void Build(RectTransform root)
        {
            var body = DialogPanel.BuildEmpty(root, Text, Text.Words(TextId.JoinFriend));

            // The state of the list, as high as a row also while it is empty, so the panel keeps its size.
            _status = Text.Label(body, "Status", string.Empty, TextStyles.Body);
            _status.gameObject.AddComponent<LayoutElement>().minHeight = MenuList.RowHeight;

            var list = ScreenShapes.Child(body, "Friends");
            var size = list.gameObject.AddComponent<LayoutElement>();
            size.minHeight = (VisibleRows * MenuList.RowPitch) - (MenuList.RowPitch - MenuList.RowHeight);
            size.preferredHeight = size.minHeight;
            _content = ScrollList.Create(list, "Friend Rows").Content;

            _friends.Changed += ShowFriends;
            _friends.Refresh();
        }

        protected override void OnClosed()
        {
            _friends.Changed -= ShowFriends;
            _friends.Close();
        }

        // Turns Refresh on once the list may read again.
        protected override void OnFrame(float deltaSeconds)
        {
            if (_waitingRefresh is { } refresh && _friends.CanReadAgain)
            {
                _waitingRefresh = null;
                refresh.Enable();
            }
        }

        // The rows again after each change of the list: the friends and Refresh once a read found some,
        // View a Friend's Profile once a read named a friend, then Cancel.
        private void ShowFriends()
        {
            var rows = NewRows();
            var friends = _friends.Friends;
            _waitingRefresh = null;

            if (friends.Count == 0)
            {
                _status!.text = Text.Words(
                    _friends.State == FriendJoinsState.Reading ? TextId.FriendListLoading : TextId.FriendListEmpty);
            }
            else
            {
                _status!.text = string.Empty;

                for (var index = 0; index < friends.Count; index++)
                {
                    var chosen = index;
                    var row = rows.AddPlayerButton(RowWords(friends[index]), () => Choose(chosen));
                    Pictures.ShowOn(row, friends[index]);
                }

                var refresh = rows.AddButton(TextId.Refresh, _friends.Refresh);
                if (!_friends.CanReadAgain)
                {
                    refresh.Disable();
                    _waitingRefresh = refresh;
                }
            }

            // MonoGame offers the friends' cards from the friends and
            // from an empty list alike, and only when there is a card.
            if (_cards.IsAvailable && _friends.Profiles.Count > 0)
            {
                rows.AddButton(TextId.ViewFriendProfile, OpenProfiles);
            }

            rows.AddButton(TextId.Cancel, Close);
            _rows = rows;

            // Nothing happens while another screen covers this one, so the focus stays on that screen.
            FocusFirst();
        }

        // Godot's row: the name and the players of the match,
        // or the name alone when the activity gives no most players.
        private string RowWords(in FriendActivity friend)
        {
            var name = Text.PlayerName(friend);

            return friend.MaxPlayers <= 0
                ? name
                : Text.Words(
                    TextId.FriendListRow,
                    TextArgument.Text("player", name),
                    TextArgument.Number("current", friend.CurrentPlayers),
                    TextArgument.Number("max", friend.MaxPlayers));
        }

        // The list closes behind the choice, and the request goes
        // to the start-up, as Godot's list hands it to its menu.
        private void Choose(int index)
        {
            if (!_friends.TryChoose(index, out var request))
            {
                return;
            }

            Close();
            _screens.Choose(request);
        }

        // The list stays under the friends' profile cards, as MonoGame's list stays under its list of profiles.
        private void OpenProfiles() => Stack.Push(new FriendProfilesScreen(_friends, _cards));

        /// <summary>A new list for the rows, in place of the rows that showed until now.</summary>
        private MenuList NewRows()
            => MenuList.VerticalInPlace(
                _content ?? throw new InvalidOperationException("The screen has not been built."),
                this);
    }
}
