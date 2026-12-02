// Quitting the game from a screen, on a platform that lets a game offer Quit.
// Ported from Godot NetRumble main_menu_screen.gd and acquire_user_screen.gd.
#nullable enable

using System;
using UnityEngine;

namespace NetRumble.Screens
{
    /// <summary>Quits the game, on a platform that lets a game offer Quit.</summary>
    /// <remarks>
    /// <para>
    /// A console gives the game no Quit: the player leaves through the system, and a second
    /// way out that works another way is what certification flags. So the screens offer Quit
    /// only where <see cref="IsOffered"/> is true, as Godot NetRumble does.
    /// </para>
    /// <para>
    /// The Unity Editor ignores a quit of the game, so there Quit ends Play mode.
    /// </para>
    /// </remarks>
    public sealed class GameExit
    {
        /// <summary>True when the screens may offer Quit: on every platform but a console.</summary>
        public bool IsOffered => !Application.isConsolePlatform;

        /// <summary>Quits the game.</summary>
        /// <exception cref="InvalidOperationException">The platform gives the game no Quit.</exception>
        public void Quit()
        {
            if (!IsOffered)
            {
                throw new InvalidOperationException(
                    "This platform gives the game no Quit. The player leaves through the system.");
            }

#if UNITY_EDITOR
            UnityEditor.EditorApplication.ExitPlaymode();
#else
            Application.Quit();
#endif
        }
    }
}
