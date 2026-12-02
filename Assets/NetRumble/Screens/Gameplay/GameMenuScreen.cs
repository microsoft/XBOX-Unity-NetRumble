// The game menu over a match: Resume, Controls, Options, Leave Match, and the roster online. The match runs under it.
// Ported from Godot NetRumble game_menu_screen.gd,
// game_menu_screen.tscn and menu_panel.tscn.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core;
using NetRumble.Game.Input;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Flow;
using NetRumble.Screens.Focus;
using NetRumble.Screens.Online;
using NetRumble.Screens.Options;
using NetRumble.Text;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Gameplay
{
    /// <summary>
    /// The game menu over a match: Resume, Controls, Options,
    /// and Leave Match with a question, and in an online match the roster.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It is a popup, so the match stays in view, and the match runs on under it. Resume, Back, and the game menu key
    /// that opened it close it. Leave Match asks first, and its OK leaves the match for the main menu.
    /// </para>
    /// <para>
    /// In an online match, the roster follows the rows of the menu, and the panel grows to fit it:
    /// a row for each player, in the order of the roster over the match when the menu opened, best score first.
    /// A row opens the player's actions (<see cref="PlayerActionsScreen"/>), as a slot of the lobby does,
    /// because the roster over the match takes no input. So the player can open the profile card
    /// of each other player during the match. Each row shows the player's gamer picture too,
    /// as MonoGame's list of the players of a match does (<see cref="PlayerPictures"/>).
    /// Practice shows no roster: its other players are bots. Godot's game menu has no roster.
    /// </para>
    /// </remarks>
    internal sealed class GameMenuScreen : Screen
    {
        private const float PanelWidth = 620f;
        private const float PanelHeight = 400f;
        private const float TitleBarHeight = 80f;
        private const int RowsSideInset = 40;
        private const int RowsTopInset = 30;
        private const int RowsBottomInset = 40;

        private readonly PlayFlow _flow;
        private readonly GameInputActions.MatchActions _controls;
        private readonly PlayerOptions _options;
        private readonly List<PlayerState> _players;
        private MenuList? _rows;

        /// <param name="flow">The play flow, which Leave Match leaves.</param>
        /// <param name="controls">The Match actions: the game menu key closes the menu again.</param>
        /// <param name="options">The player's settings and controls, for the rows of Options.</param>
        /// <param name="players">The players of the match, best score first, for the roster of an online match.</param>
        public GameMenuScreen(
            PlayFlow flow,
            GameInputActions.MatchActions controls,
            PlayerOptions options,
            IReadOnlyList<PlayerState> players)
        {
            _flow = flow ?? throw new ArgumentNullException(nameof(flow));
            _controls = controls ?? throw new ArgumentNullException(nameof(controls));
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _players = new List<PlayerState>(players ?? throw new ArgumentNullException(nameof(players)));
        }

        public override bool IsPopup => true;

        protected override Selectable? FirstFocus => _rows?.FirstFocus;

        protected override void Build(RectTransform root)
        {
            var panel = PopupPanel.OpenMenu(root, PanelWidth);

            // The menu panel has a fixed size, so the rows start at the top of a panel of the same height.
            var size = panel.GetComponent<LayoutElement>();
            size.minHeight = PanelHeight;

            var bar = PopupPanel.TitleBar(panel, TitleBarHeight, ScreenColours.TitleBar, ScreenColours.Accent);
            Text.Label(bar, "Title", Text.Words(TextId.GameMenuTitle), TextStyles.ScreenTitle);

            var body = ScreenShapes.Child(panel, "Rows");
            var layout = body.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(RowsSideInset, RowsSideInset, RowsTopInset, RowsBottomInset);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var rows = MenuList.Vertical(body, this);
            rows.AddButton(TextId.Resume, Close);
            rows.AddButton(TextId.OptionsControls, () => Stack.Push(ControlsScreen.Popup(_options)));
            rows.AddButton(TextId.Options, () => Stack.Push(new OptionsScreen(_options)));
            rows.AddButton(TextId.LeaveMatch, () => Stack.Push(LeaveQuestion.Ask(Text, _flow)));
            AddRoster(rows);

            // Last, so it draws over the title bar and the rows.
            PopupPanel.Border(panel);
            _rows = rows;
        }

        protected override void OnFrame(float deltaSeconds)
        {
            if (_controls.GameMenu.WasPressedThisFrame())
            {
                Close();
            }
        }

        // In an online match, a heading and a row for each player, which opens the player's actions, with the player's
        // gamer picture, as MonoGame's list of the players of a match shows it. Practice has no session to act in.
        private void AddRoster(MenuList rows)
        {
            if (_flow.Chat is not { } chat || _flow.Profiles is not { } profiles || _players.Count == 0)
            {
                return;
            }

            rows.AddHeader(Text.Words(TextId.LobbyRosterTitle));

            foreach (var player in _players)
            {
                var row = rows.AddPlayerButton(
                    Text.PlayerName(player),
                    () => Stack.Push(new PlayerActionsScreen(chat, profiles, player)));
                Pictures.ShowOn(row, player);
            }
        }
    }
}
