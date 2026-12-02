#nullable enable

using System;
using NetRumble.Game.Input;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Focus;
using NetRumble.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace NetRumble.Screens.Options
{
    internal sealed class OptionsScreen : Screen
    {
        private static readonly Vector2 PanelSize = new Vector2(1200f, 1040f);
        private const float HintHeight = 48f;
        private const float HintGap = 16f;

        private readonly PlayerOptions _options;
        private readonly GameInputActions.MenuActions _menu;
        private readonly InputAction _optionsKey;
        private readonly Action _openControls;
        private readonly Action _close;
        private MenuList? _rows;
        private TextMeshProUGUI? _hint;
        private ControlDevice _hintDevice;

        public OptionsScreen(PlayerOptions options)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _menu = options.Menu;
            _optionsKey = options.OptionsKey;
            _openControls = OpenControls;
            _close = Close;
        }

        public override bool IsPopup => true;

        public override bool CanOpenOptions => false;

        protected override Selectable? FirstFocus => _rows?.FirstFocus;

        protected override void Build(RectTransform root)
        {
            ScreenShapes.Fill(root, "Shade", ScreenColours.Shade);
            var area = MenuPanel.Open(root, Text, Text.Words(TextId.OptionsTitle), PanelSize,
                ScreenColours.PopupScreenPanel);
            var list = ScreenShapes.Area(area, "Settings");
            list.offsetMin = new Vector2(0f, HintHeight + HintGap);
            var rows = MenuList.Vertical(ScrollList.Create(list, "List").Content, this, rowGap: 0f);
            OptionsRows.Add(rows, this, _options);
            rows.AddButton(TextId.OptionsControls, _openControls);
            rows.AddButton(TextId.Back, _close);
            _rows = rows;

            var hint = Text.Label(area, "Hint", string.Empty, TextStyles.Fine);
            hint.alignment = TextAlignmentOptions.Center;
            hint.textWrappingMode = TextWrappingModes.NoWrap;
            hint.rectTransform.anchorMax = new Vector2(1f, 0f);
            hint.rectTransform.pivot = new Vector2(0.5f, 0f);
            hint.rectTransform.anchoredPosition = Vector2.zero;
            hint.rectTransform.sizeDelta = new Vector2(0f, HintHeight);
            _hint = hint;
            ShowHint();
        }

        protected override void OnFrame(float deltaSeconds)
        {
            if (_menu.LastPressDevice != _hintDevice)
            {
                ShowHint();
            }
        }

        protected override void OnClosed() => _options.Save();

        private void OpenControls() => Stack.Push(ControlsScreen.Popup(_options));

        private void ShowHint()
        {
            if (_hint == null)
            {
                return;
            }

            _hintDevice = _menu.LastPressDevice;
            var gamepad = Application.isConsolePlatform || _hintDevice == ControlDevice.Gamepad;
            var change = Text.Words(gamepad ? TextId.OptionsChangeGamepad : TextId.OptionsChangeKeys);
            _hint.text = Text.Words(
                TextId.OptionsHint,
                TextArgument.Text(
                    "change",
                    PromptIcons.Plain(
                        gamepad ? change : Text.Words(TextId.KeyPrompt, TextArgument.Text("key", change)))),
                TextArgument.Text("choose", ControlPrompt.For(_menu.Submit, _hintDevice, Text)),
                TextArgument.Text("back", ControlPrompt.For(_menu.Back, _hintDevice, Text)),
                TextArgument.Text("options", ControlPrompt.For(_optionsKey, _hintDevice, Text)));
        }
    }
}