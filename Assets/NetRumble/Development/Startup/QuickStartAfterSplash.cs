// DEVELOPMENT ONLY. Shows the first screen of a quick start when Unity's splash screen has ended.
#nullable enable

using System;
using NetRumble.Screens;
using UnityEngine;
using UnityEngine.Rendering;
using Screen = NetRumble.Screens.Screen;

namespace NetRumble.Development.Startup
{
    /// <summary>
    /// Shows the first screen of a quick start, the sign-in screen that makes the player's choices, once Unity's splash
    /// screen has ended.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A quick start acts as soon as its first screen shows, and no person is at the screen.
    /// Unity's splash screen covers the game's screens while it shows, so without this wait the first steps of the
    /// sign-in can run under it, and no frame of a run shows them. The start-up makes the first screen at once,
    /// and this component pushes it in the first update after the splash screen has ended, then turns itself off.
    /// </para>
    /// <para>
    /// The Editor shows no splash screen in Play Mode, and a player in batch mode shows none,
    /// so there the screen shows in the first update. Nothing limits the wait:
    /// the splash screen ends when its logos have shown for their set time, and a test run limits each launch.
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    internal sealed class QuickStartAfterSplash : MonoBehaviour
    {
        private ScreenStack? _stack;
        private Screen? _firstScreen;

        /// <summary>
        /// True once Unity's splash screen has ended, and always in the Editor and in a player in batch mode.
        /// </summary>
        private static bool SplashHasEnded
            => Application.isEditor || Application.isBatchMode || SplashScreen.isFinished;

        /// <summary>
        /// Shows <paramref name="firstScreen"/> on <paramref name="stack"/>
        /// in the first update after the splash screen has ended.
        /// </summary>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        /// <exception cref="InvalidOperationException">The component has a first screen already.</exception>
        public void Show(ScreenStack stack, Screen firstScreen)
        {
            if (stack is null)
            {
                throw new ArgumentNullException(nameof(stack));
            }

            if (firstScreen is null)
            {
                throw new ArgumentNullException(nameof(firstScreen));
            }

            if (_stack is not null)
            {
                throw new InvalidOperationException("A quick start shows one first screen.");
            }

            _stack = stack;
            _firstScreen = firstScreen;
        }

        private void Update()
        {
            if (_stack is null || _firstScreen is null || !SplashHasEnded)
            {
                return;
            }

            var firstScreen = _firstScreen;
            _firstScreen = null;
            enabled = false;
            _stack.Push(firstScreen);
        }
    }
}
