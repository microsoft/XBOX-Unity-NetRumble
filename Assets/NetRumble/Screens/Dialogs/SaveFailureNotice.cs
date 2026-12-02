// The one "Could Not Save" notice: each failed save write reports to it, and it opens in the next update, one by one.
// Ported from Godot NetRumble main.gd.
#nullable enable

using System;
using NetRumble.Platform.Identity;

namespace NetRumble.Screens.Dialogs
{
    /// <summary>
    /// The one notice "Could Not Save" of the game, for every write of the player's saves that fails.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each writer of the player's saves reports a write that failed, with the player whose saves it wrote:
    /// the settings do, and so can every later writer, such as the match history. The writer keeps its changes.
    /// The notice opens over the screens in the next update, never in the middle of the command or the
    /// step that wrote, as Godot opens it after the frame. Failures that come together open one notice.
    /// A failure that comes while the notice shows opens it again once the player has closed it.
    /// </para>
    /// <para>
    /// A failure of a player who is no longer the signed-in player opens no notice.
    /// Once the quit has begun, no notice opens, because the quit waits for no person.
    /// Godot asks a question then instead, retry or go back to the game; NetRumble for Unity does not ask it yet.
    /// </para>
    /// <para>Use the notice on the main thread only.</para>
    /// </remarks>
    public sealed class SaveFailureNotice
    {
        private readonly ScreenStack _stack;
        private readonly Func<PlatformUser?> _signedInPlayer;
        private PlatformUser? _waiting;
        private SaveFailedDialog? _shown;
        private bool _quitting;

        /// <param name="stack">The screens, over which the notice opens.</param>
        /// <param name="signedInPlayer">The signed-in player now, or null.</param>
        public SaveFailureNotice(ScreenStack stack, Func<PlatformUser?> signedInPlayer)
        {
            _stack = stack ?? throw new ArgumentNullException(nameof(stack));
            _signedInPlayer = signedInPlayer ?? throw new ArgumentNullException(nameof(signedInPlayer));
        }

        /// <summary>
        /// A write of the saves of <paramref name="player"/> failed. The notice opens in the next update.
        /// </summary>
        public void Report(PlatformUser player)
        {
            if (player is null)
            {
                throw new ArgumentNullException(nameof(player));
            }

            if (!_quitting)
            {
                _waiting = player;
            }
        }

        /// <summary>The quit has begun: no notice opens from now on.</summary>
        public void StopForQuit()
        {
            _quitting = true;
            _waiting = null;
        }

        /// <summary>
        /// Opens the notice when a failure waits and no notice shows.
        /// Call it once a frame, after the screens have changed.
        /// </summary>
        public void Update()
        {
            if (_quitting || !(_waiting is { } player) || (_shown != null && _stack.Contains(_shown)))
            {
                return;
            }

            _waiting = null;
            _shown = null;

            if (!ReferenceEquals(player, _signedInPlayer()))
            {
                return;
            }

            var dialog = new SaveFailedDialog(_ => { });
            _shown = dialog;
            _stack.Push(dialog);
        }
    }
}
