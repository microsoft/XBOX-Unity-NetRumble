// The controls reminder at the bottom when a match starts: it shows for ten seconds and fades over the last one.
// The text, the place, the time and the fade are MonoGame NetRumble's:
// UI/Screens/GameplayScreen.cs:77-80,284-287,796-813 and UI/UiInput.cs:160-162.
#nullable enable

using System;
using NetRumble.Game.Input;
using NetRumble.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NetRumble.Screens.Gameplay
{
    /// <summary>
    /// The reminder of the controls of a match, across the bottom of the screen when the match starts. It names the
    /// controls of the device of the player's last press, and it changes when that device changes.
    /// </summary>
    /// <remarks>
    /// The aim is on the right stick or on the arrow keys, which a first-time player cannot guess,
    /// so the reminder names it. The sticks and the arrow keys are composites,
    /// which have no single control name, so the reminder names them with fixed words, as MonoGame does.
    /// </remarks>
    internal sealed class MatchControlsHint
    {
        private const float ShowSeconds = 10f;

        private static readonly DesignBox HintBox = new DesignBox(160f, 1020f, 1760f, 1060f);

        private readonly ScreenText _text;
        private readonly GameInputActions.MatchActions _controls;
        private readonly InputAction _optionsKey;
        private readonly TextMeshProUGUI _label;
        private float _secondsLeft = ShowSeconds;
        private ControlDevice _shownDevice;

        /// <summary>
        /// Builds the reminder under <paramref name="parent"/>, which fills the canvas, and shows it at once.
        /// </summary>
        public MatchControlsHint(
            RectTransform parent,
            ScreenText text,
            GameInputActions.MatchActions controls,
            InputAction optionsKey)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            _text = text ?? throw new ArgumentNullException(nameof(text));
            _controls = controls ?? throw new ArgumentNullException(nameof(controls));
            _optionsKey = optionsKey ?? throw new ArgumentNullException(nameof(optionsKey));

            // The prompts are rich text (ControlPrompt): icons, and the names of controls as plain words.
            _label = text.Label(parent, "Controls Hint", string.Empty, TextStyles.Fine);
            _label.alignment = TextAlignmentOptions.Center;
            _label.textWrappingMode = TextWrappingModes.NoWrap;
            _label.color = ScreenColours.Text;
            HintBox.Place(_label.rectTransform);

            ShowWords(controls.LastPressDevice);
        }

        /// <summary>Moves the reminder on by <paramref name="deltaSeconds"/>. Call it once a frame.</summary>
        public void Advance(float deltaSeconds)
        {
            if (_secondsLeft <= 0f)
            {
                return;
            }

            _secondsLeft -= deltaSeconds;

            if (_secondsLeft <= 0f)
            {
                _label.gameObject.SetActive(false);
                return;
            }

            if (_controls.LastPressDevice != _shownDevice)
            {
                ShowWords(_controls.LastPressDevice);
            }

            _label.alpha = Mathf.Clamp01(_secondsLeft);
        }

        private void ShowWords(ControlDevice device)
        {
            _shownDevice = device;
            var gamepad = Application.isConsolePlatform || device == ControlDevice.Gamepad;

            _label.text = _text.Words(
                TextId.MatchControlsHint,
                TextArgument.Text(
                    "fly",
                    gamepad ? StickPrompt(TextId.MatchControlsFlyStick) : KeysPrompt(TextId.MatchControlsFlyKeys)),
                TextArgument.Text(
                    "aim",
                    gamepad ? StickPrompt(TextId.MatchControlsAimStick) : KeysPrompt(TextId.MatchControlsAimKeys)),
                TextArgument.Text("mine", ControlPrompt.For(_controls.DeployMine, device, _text)),
                TextArgument.Text("chat", ControlPrompt.For(_controls.VoiceChat, device, _text)),
                TextArgument.Text("menu", ControlPrompt.For(_controls.GameMenu, device, _text)),
                TextArgument.Text("options", ControlPrompt.For(_optionsKey, device, _text)));
        }

        private string StickPrompt(TextId stick) => PromptIcons.Plain(_text.Words(stick));

        private string KeysPrompt(TextId keys)
            => PromptIcons.Plain(_text.Words(TextId.KeyPrompt, TextArgument.Text("key", _text.Words(keys))));
    }
}
