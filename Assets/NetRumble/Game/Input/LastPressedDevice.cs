// The device of the player's last press of a key or a button: the keyboard with the mouse, or a gamepad.
#nullable enable

using System;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;

namespace NetRumble.Game.Input
{
    /// <summary>
    /// The device of the player's last press of a key or a button: the keyboard with the mouse, or a gamepad. Until the
    /// first press, it is the keyboard with the mouse.
    /// </summary>
    /// <remarks>
    /// A press on another kind of device, such as a joystick, changes nothing.
    /// A move of a stick or of the mouse is not a press, so a stick that drifts never changes the device.
    /// The Input System reports each press on the main thread. Dispose of it to stop listening.
    /// </remarks>
    internal sealed class LastPressedDevice : IDisposable
    {
        private readonly IDisposable _listener;

        public LastPressedDevice()
        {
            _listener = InputSystem.onAnyButtonPress.Call(Follow);
        }

        /// <summary>The device of the last press.</summary>
        public ControlDevice Device { get; private set; } = ControlDevice.KeyboardMouse;

        /// <summary>Stops listening. The device stays as it is.</summary>
        public void Dispose() => _listener.Dispose();

        private void Follow(InputControl button)
        {
            switch (button.device)
            {
                case Gamepad:
                    Device = ControlDevice.Gamepad;
                    break;

                case Keyboard:
                case Mouse:
                    Device = ControlDevice.KeyboardMouse;
                    break;
            }
        }
    }
}
