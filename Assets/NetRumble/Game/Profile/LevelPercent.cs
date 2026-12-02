// The whole percent of a level of the player's settings, from 0 to 1, as the options show it.
// Ported from Godot NetRumble nr_menu_list.gd.
#nullable enable

using System;

namespace NetRumble.Game.Profile
{
    /// <summary>The whole percent of a level of the player's settings, such as a volume, from 0 to 1.</summary>
    /// <remarks>
    /// The options show each level as this percent, and the start-up's line of the settings writes the same percent, so
    /// the log names what the player sees. A half rounds away from zero, as Godot's <c>roundi</c> rounds.
    /// </remarks>
    public static class LevelPercent
    {
        /// <summary>The percent of the highest level.</summary>
        public const int Max = 100;

        /// <summary>The whole percent of <paramref name="level"/>, kept from 0 to <see cref="Max"/>.</summary>
        public static int Of(float level)
            => Math.Clamp((int)Math.Round(level * Max, MidpointRounding.AwayFromZero), 0, Max);
    }
}
