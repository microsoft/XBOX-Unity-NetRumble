// DEVELOPMENT ONLY. F9 suspends and resumes the game on PC, as a console does.
#nullable enable

using System;
using UnityEngine.InputSystem;

namespace NetRumble.Development.Practice
{
    /// <summary>
    /// DEVELOPMENT ONLY. F9, the key that tests the suspend path on PC: the first press suspends
    /// the game, and the next press resumes it.
    /// </summary>
    /// <remarks>
    /// Unity's GDK package gives no suspend event on PC, so the start-up turns this key into the
    /// same two events that a console gives. A PC's own Sleep and Hibernate come from Windows'
    /// notice instead, as a suspend of another kind. The key is one input action that is not one of
    /// the game's input actions, so a remap never changes it, and a release build does not have it.
    /// </remarks>
    public sealed class SuspendTestKey : IDisposable
    {
        private readonly InputAction _action = new InputAction("Test Suspend", InputActionType.Button, "<Keyboard>/f9");

        public SuspendTestKey() => _action.Enable();

        /// <summary>True on the frame that F9 was pressed.</summary>
        public bool WasPressedThisFrame() => _action.WasPressedThisFrame();

        public void Dispose()
        {
            _action.Disable();
            _action.Dispose();
        }
    }
}
