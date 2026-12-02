// The controls: a row for each control with its bindings, which starts a new binding, a row to reset all, and Back.
// Ported from MonoGame NetRumble UI/Screens/ControlsScreen.cs:24-43 (the screen, its title and its 960 by 620 panel),
// which the main menu (UI/Screens/MainMenuScreen.cs:149) and the game menu (UI/Screens/GameMenuScreen.cs:98) open.
#nullable enable

using System;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Focus;
using NetRumble.Text;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Options
{
    /// <summary>The controls, on a panel of their own, with Back at the end.</summary>
    /// <remarks>
    /// MonoGame's controls screen is a list that only reads, because its bindings cannot change.
    /// Unity's bindings can, so the rows are the rows of the controls of <see cref="OptionsRows"/>:
    /// Submit on a row starts a new binding. The screen saves the settings when it closes.
    /// </remarks>
    internal sealed class ControlsScreen : Screen
    {
        private static readonly Vector2 PanelSize = new Vector2(960f, 620f);

        private readonly PlayerOptions _options;
        private readonly bool _popup;
        private MenuList? _rows;

        private ControlsScreen(PlayerOptions options, bool popup)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _popup = popup;
        }

        /// <summary>The controls as a screen of their own, over the background, as the main menu opens them.</summary>
        public static ControlsScreen FullScreen(PlayerOptions options) => new ControlsScreen(options, popup: false);

        public static ControlsScreen Popup(PlayerOptions options) => new ControlsScreen(options, popup: true);

        public override bool IsPopup => _popup;

        public override bool CanOpenOptions => false;

        protected override Selectable? FirstFocus => _rows?.FirstFocus;

        protected override void Build(RectTransform root)
        {
            if (_popup)
            {
                ScreenShapes.Fill(root, "Shade", ScreenColours.Shade);
            }
            else
            {
                ScreenShapes.Fill(root, "Background", ScreenColours.PanelScreenBackground);
            }

            var panelColour = _popup ? ScreenColours.PopupScreenPanel : ScreenColours.ScreenPanel;
            var area = MenuPanel.Open(root, Text, Text.Words(TextId.OptionsControls), PanelSize, panelColour);
            var rows = MenuList.Vertical(ScrollList.Create(area, "List").Content, this);
            OptionsRows.AddControls(rows, this, _options, Stack.Push);
            rows.AddButton(TextId.Back, Close);
            _rows = rows;
        }

        protected override void OnClosed() => _options.Save();
    }
}
