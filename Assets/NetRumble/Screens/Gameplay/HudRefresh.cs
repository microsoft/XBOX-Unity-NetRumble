// Refreshes the HUD of a match once a frame, after the match has moved.
#nullable enable

using System;
using UnityEngine;

namespace NetRumble.Screens.Gameplay
{
    /// <summary>
    /// Calls the refresh of the HUD once a frame, after every Update, so the HUD shows the match of this frame. It runs
    /// while the screen of the match is in view, also under a popup such as the game menu.
    /// </summary>
    internal sealed class HudRefresh : MonoBehaviour
    {
        private Action? _refresh;

        /// <summary>Calls <paramref name="refresh"/> once a frame from now on.</summary>
        public void Follow(Action refresh) => _refresh = refresh ?? throw new ArgumentNullException(nameof(refresh));

        private void LateUpdate() => _refresh?.Invoke();
    }
}
