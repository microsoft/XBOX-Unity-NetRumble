// The popup of actions for one player, for every player list: the name, the actions that can work now, and Cancel.
// Ported from Godot NetRumble nr_player_actions.gd and nr_player_actions.tscn.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Screens.Focus;
using NetRumble.Text;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Dialogs
{
    /// <summary>One action of the popup of a player's actions: its words, and what a press does.</summary>
    internal readonly struct PlayerAction
    {
        /// <param name="words">The key of the action's words in the string table.</param>
        /// <param name="pressed">What a press of the action does.</param>
        public PlayerAction(TextId words, Action pressed)
        {
            Words = words;
            Pressed = pressed ?? throw new ArgumentNullException(nameof(pressed));
        }

        public TextId Words { get; }

        public Action Pressed { get; }
    }

    /// <summary>
    /// The popup of the actions for one player: a panel with the player's name,
    /// the actions that can work for that player now, and Cancel. Back closes it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each list of players opens its own kind of the popup, which gives the actions:
    /// the player's actions of an online session in the lobby, the results and the roster of a match,
    /// the actions for the player of a row of the leaderboards, and the actions for a friend of the list
    /// of friends to join. An action that cannot work is absent, not offered and refused, as in Godot.
    /// With no action, the popup says that there is nothing to do for this player. Its rows are made when it opens.
    /// </para>
    /// <para>
    /// The title is a name, which shows as it is, never as markup. A player with no name yet gets the neutral title.
    /// </para>
    /// </remarks>
    internal abstract class PlayerActionsPopup : Screen
    {
        private MenuList? _rows;

        public sealed override bool IsPopup => true;

        protected sealed override Selectable? FirstFocus => _rows?.FirstFocus;

        /// <summary>
        /// The player's name, as <see cref="ScreenText"/> formats it, or empty while the player has none.
        /// </summary>
        protected abstract string PlayerName { get; }

        /// <summary>The name in the title: the player's name, or the neutral title while the player has none.</summary>
        protected string ShownName()
        {
            var name = PlayerName;
            return name.Length > 0 ? name : Text.Words(TextId.PlayerActionsTitle);
        }

        /// <summary>
        /// The actions that can work for the player now, in the order of their rows.
        /// The popup reads them once, when it opens.
        /// </summary>
        protected abstract IReadOnlyList<PlayerAction> Actions();

        protected virtual TextId NoActionsText => TextId.NothingToDoForPlayer;

        protected sealed override void Build(RectTransform root)
        {
            var body = DialogPanel.BuildEmptyForName(root, Text, ShownName());
            var actions = Actions();

            if (actions.Count == 0)
            {
                Text.Label(body, "Status", Text.Words(NoActionsText), TextStyles.Body);
            }

            var rows = MenuList.Vertical(body, this);

            foreach (var action in actions)
            {
                rows.AddButton(action.Words, action.Pressed);
            }

            rows.AddButton(TextId.Cancel, Close);
            _rows = rows;
        }
    }
}
