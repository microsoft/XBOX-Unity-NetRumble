// The window's focus on PC: the game is constrained while its window does not have the focus. Godot NetRumble
// constrains a desktop game when its window loses the focus, in main.gd.
#nullable enable

using System;
using UnityEngine;

namespace NetRumble.Startup
{
    /// <summary>
    /// The window's focus on PC. The game is constrained while its window does not have the focus,
    /// and it starts constrained when its window does not have the focus at the start.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The focus never suspends the game. <see cref="PcLifecycle"/>, the PC's source of the
    /// process events, takes the constrain from here, and the suspend from Windows' notice of
    /// Sleep and Hibernate, and in development builds from the test key. A player in batch mode
    /// has no window that a person can focus, so it is never constrained.
    /// </para>
    /// <para>Use it on the main thread only.</para>
    /// </remarks>
    internal sealed class FocusLifecycle : IDisposable
    {
        private bool _constrained;

        public FocusLifecycle()
        {
            _constrained = IsConstrainedBy(Application.isFocused);
            Application.focusChanged += OnFocusChanged;
        }

        /// <summary>The game became constrained (true), or its window has the focus again (false).</summary>
        public event Action<bool>? ConstrainedChanged;

        /// <summary>
        /// True while the window of the game does not have the focus, and never in a player in batch mode.
        /// </summary>
        public bool IsConstrained => _constrained;

        public void Dispose() => Application.focusChanged -= OnFocusChanged;

        private static bool IsConstrainedBy(bool focused) => !focused && !Application.isBatchMode;

        private void OnFocusChanged(bool focused)
        {
            var constrained = IsConstrainedBy(focused);

            if (constrained == _constrained)
            {
                return;
            }

            _constrained = constrained;
            ConstrainedChanged?.Invoke(constrained);
        }
    }
}
