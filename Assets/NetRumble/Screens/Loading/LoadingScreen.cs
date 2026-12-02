// The loading screen: five rings that turn at their own speeds around a caption, with Cancel when the work can stop.
// Ported from Godot NetRumble loading_screen.gd and loading_screen.tscn, and from MonoGame NetRumble LoadingScreen.cs.
#nullable enable

using System;
using NetRumble.Text;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Loading
{
    /// <summary>The loading screen: five rings that turn around a caption while work runs.</summary>
    /// <remarks>
    /// <para>
    /// The rings, the caption and Cancel are the shared look of a loading screen (<see cref="LoadingLook"/>).
    /// </para>
    /// <para>
    /// The screen offers Cancel only when its work can stop. Then Cancel and Back ask the work
    /// to stop, once: the button turns off, and the caption says that the work is canceling.
    /// The work owns its deadline. When the deadline passes, the work ends with the timeout
    /// failure, and the code that opened this screen closes it.
    /// </para>
    /// </remarks>
    public sealed class LoadingScreen : Screen
    {
        private readonly TextId _caption;
        private readonly Action? _cancel;
        private LoadingLook? _look;
        private bool _canceling;

        /// <summary>A loading screen with the caption "Loading", and no Cancel.</summary>
        public LoadingScreen()
            : this(TextId.Loading)
        {
        }

        /// <summary>A loading screen for work that cannot stop: it has no Cancel, and Back does nothing.</summary>
        /// <exception cref="ArgumentException">The caption is not set.</exception>
        public LoadingScreen(TextId caption)
        {
            _caption = RequireCaption(caption);
        }

        /// <summary>A loading screen for work that can stop: it has Cancel, and Back cancels too.</summary>
        /// <param name="cancel">Asks the work to stop. The screen calls it once.</param>
        /// <exception cref="ArgumentException">The caption is not set.</exception>
        public LoadingScreen(TextId caption, Action cancel)
        {
            _caption = RequireCaption(caption);
            _cancel = cancel ?? throw new ArgumentNullException(nameof(cancel));
        }

        protected override Selectable? FirstFocus => _look?.CancelFocus;

        protected override void Build(RectTransform root)
            => _look =
                LoadingLook.Build(root, this, Text, Text.Words(_caption), _cancel is null ? null : (Action)Cancel);

        protected override void OnBack()
        {
            // Back stops only work that can stop.
            if (_cancel != null)
            {
                Cancel();
            }
        }

        protected override void OnFrame(float deltaSeconds) => _look?.Turn(deltaSeconds);

        private static TextId RequireCaption(TextId caption)
            => caption != default
                ? caption
                : throw new ArgumentException("The loading screen needs a caption.", nameof(caption));

        private void Cancel()
        {
            if (_cancel == null || _canceling)
            {
                return;
            }

            _canceling = true;
            _look?.TurnCancelOff();
            _look?.ShowCaption(Text.Words(TextId.Canceling));
            _cancel();
        }
    }
}
