// The play-mode list: the ways to play of this build, in the order of the main menu's rows.
#nullable enable

using System;

namespace NetRumble.Screens.Menus
{
    /// <summary>The play modes of this build, in the order of the main menu's rows.</summary>
    /// <remarks>
    /// <para>
    /// The start-up fills the list. The main menu shows a row for each mode in this order. The
    /// modes of <see cref="PlayModeGroup.Join"/> share one row, Join Match, at the place of the
    /// first of them, and that row opens their rows.
    /// </para>
    /// <para>
    /// The list keeps its own copy of the modes, so a later change to the caller's array does
    /// not reach it.
    /// </para>
    /// </remarks>
    public sealed class PlayModes
    {
        private readonly PlayMode[] _modes;

        /// <exception cref="ArgumentException">The list is empty, or holds a null mode.</exception>
        public PlayModes(params PlayMode[] modes)
        {
            if (modes is null)
            {
                throw new ArgumentNullException(nameof(modes));
            }

            if (modes.Length == 0)
            {
                throw new ArgumentException("The main menu needs at least one play mode.", nameof(modes));
            }

            foreach (var mode in modes)
            {
                if (mode is null)
                {
                    throw new ArgumentException("A play-mode list holds no null mode.", nameof(modes));
                }
            }

            _modes = (PlayMode[])modes.Clone();
        }

        /// <summary>The number of modes.</summary>
        internal int Count => _modes.Length;

        /// <summary>The mode at <paramref name="index"/>, in the order of the rows.</summary>
        internal PlayMode this[int index] => _modes[index];
    }
}
