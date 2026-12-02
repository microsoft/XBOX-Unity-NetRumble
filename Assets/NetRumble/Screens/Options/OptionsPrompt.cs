#nullable enable

using System;
using NetRumble.Game.Input;
using NetRumble.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace NetRumble.Screens.Options
{
    [DisallowMultipleComponent]
    internal sealed class OptionsPrompt : MonoBehaviour, IPointerClickHandler
    {
        private ScreenStack? _stack;
        private ScreenText? _text;
        private GameInputActions.MenuActions? _menu;
        private InputAction? _optionsKey;
        private OptionsAccess? _access;
        private GameObject? _view;
        private TextMeshProUGUI? _label;
        private ControlDevice _shownDevice;
        private bool _shown;

        internal void Configure(ScreenStack stack, ScreenText text, PlayerOptions options, OptionsAccess access)
        {
            if (stack is null)
            {
                throw new ArgumentNullException(nameof(stack));
            }

            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (options is null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            if (access is null)
            {
                throw new ArgumentNullException(nameof(access));
            }

            if (_access != null)
            {
                throw new InvalidOperationException("The Options prompt is already configured.");
            }

            var view = ScreenShapes.Child((RectTransform)transform, "Options Prompt");
            ScreenShapes.PlaceInDesignFrame(view, 1632f, 24f, 1896f, 80f);
            var fill = view.gameObject.AddComponent<Image>();
            fill.color = ScreenColours.PanelFill;
            fill.raycastTarget = true;
            ScreenShapes.Frame(view, "Border", 2f, ScreenColours.PanelBorder);

            var label = text.Label(view, "Prompt", string.Empty, TextStyles.Fine);
            label.alignment = TextAlignmentOptions.Right;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.rectTransform.offsetMin = new Vector2(12f, 0f);
            label.rectTransform.offsetMax = new Vector2(-12f, 0f);
            view.gameObject.SetActive(false);

            _stack = stack;
            _text = text;
            _menu = options.Menu;
            _optionsKey = options.OptionsKey;
            _access = access;
            _view = view.gameObject;
            _label = label;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && CanShow)
            {
                _access!.Open();
            }
        }

        internal void Release()
        {
            if (_view != null)
            {
                _view.SetActive(false);
            }

            _stack = null;
            _text = null;
            _menu = null;
            _optionsKey = null;
            _access = null;
            _view = null;
            _label = null;
            _shown = false;
        }

        private bool CanShow => _access?.CanOpen == true && _stack?.HasMatchActions == false;

        private void LateUpdate()
        {
            if (_view == null)
            {
                return;
            }

            var shown = CanShow;
            var device = _menu!.LastPressDevice;

            if (shown && (!_shown || device != _shownDevice))
            {
                _label!.text = ControlPrompt.For(_optionsKey!, device, _text!) + " " + _text!.Words(TextId.Options);
                _shownDevice = device;
            }

            if (shown != _shown)
            {
                _view.SetActive(shown);
                _shown = shown;
            }
        }

        private void OnDestroy() => Release();
    }
}
