// Runs the screen stack once a frame, after the event system.
#nullable enable

using UnityEngine;

namespace NetRumble.Screens
{
    /// <summary>Runs the <see cref="ScreenStack"/> once a frame.</summary>
    /// <remarks>
    /// The event system runs at the default order, zero, and this component runs after it. So
    /// the UI module handles the frame's pointer, move and submit input before the stack reads
    /// Back.
    /// </remarks>
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    internal sealed class ScreenStackRunner : MonoBehaviour
    {
        private ScreenStack? _stack;

        public void Drive(ScreenStack stack) => _stack = stack;

        private void Update()
        {
            if (_stack != null)
            {
                // Unscaled, so the screens do not depend on the time scale of the game.
                _stack.RunFrame(Time.unscaledDeltaTime);
            }
        }
    }
}
