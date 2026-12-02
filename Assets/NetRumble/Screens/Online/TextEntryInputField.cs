#nullable enable

using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.Scripting;

namespace NetRumble.Screens.Online
{
    [Preserve]
    internal sealed class TextEntryInputField : TMP_InputField
    {
        private readonly Event _processingEvent = new Event();
        private bool _enterHeldBack;
        private bool _keypadEnterHeldBack;
        private int _latchUpdateFrame = -1;

        public override void OnUpdateSelected(BaseEventData eventData)
        {
            UpdateEnterLatches();

            if (isFocused && (_enterHeldBack || _keypadEnterHeldBack))
            {
                var droppedKeyDown = false;
                while (Event.PopEvent(_processingEvent))
                {
                    droppedKeyDown |= _processingEvent.rawType == EventType.KeyDown;
                }

                if (droppedKeyDown)
                {
                    eventData.Use();
                }

                return;
            }

            base.OnUpdateSelected(eventData);
        }

        protected override void LateUpdate()
        {
            UpdateEnterLatches();
            base.LateUpdate();
        }

        private void UpdateEnterLatches()
        {
            if (_latchUpdateFrame == Time.frameCount)
            {
                return;
            }

            _latchUpdateFrame = Time.frameCount;
            var keyboard = Keyboard.current;
            if (keyboard == null)
            {
                _enterHeldBack = false;
                _keypadEnterHeldBack = false;
                return;
            }

            var altDown = keyboard.leftAltKey.isPressed || keyboard.rightAltKey.isPressed;
            _enterHeldBack = HoldBackEnter(keyboard.enterKey, _enterHeldBack, altDown);
            _keypadEnterHeldBack = HoldBackEnter(keyboard.numpadEnterKey, _keypadEnterHeldBack, altDown);
        }

        private static bool HoldBackEnter(KeyControl key, bool heldBack, bool altDown)
            => key.wasPressedThisFrame
                ? altDown
                : key.isPressed ? heldBack || altDown : heldBack && key.wasReleasedThisFrame;

        protected override void OnDisable()
        {
            _enterHeldBack = false;
            _keypadEnterHeldBack = false;
            _latchUpdateFrame = -1;
            base.OnDisable();
        }
    }
}
