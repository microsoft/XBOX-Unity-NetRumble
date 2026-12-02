// The words of each game mode: the name that the lobby and the match history show.
#nullable enable

using System;
using NetRumble.Core;
using NetRumble.Core.Tuning;
using NetRumble.Text;

namespace NetRumble.Screens
{
    /// <summary>
    /// The words of each game mode, from the string table: the name that the lobby and the match history show.
    /// </summary>
    internal static class GameModeWords
    {
#pragma warning disable CS8524 // A value outside the enumeration has no words. A missing value still shows as CS8509.
        /// <summary>The name of <paramref name="mode"/>.</summary>
        public static TextId For(GameModeType mode) => mode switch
        {
            GameModeType.Deathmatch => TextId.Deathmatch,
        };
#pragma warning restore CS8524

        /// <summary>
        /// The name of the game mode whose rules have the name <paramref name="savedName"/>,
        /// as the save of the match history keeps it. False for a name that no game mode of this build has.
        /// </summary>
        public static bool TryForSavedName(string savedName, out TextId words)
        {
            if (savedName is null)
            {
                throw new ArgumentNullException(nameof(savedName));
            }

            foreach (GameModeType mode in Enum.GetValues(typeof(GameModeType)))
            {
                if (string.Equals(TuningLibrary.GameMode(mode).DisplayName, savedName, StringComparison.Ordinal))
                {
                    words = For(mode);
                    return true;
                }
            }

            words = default;
            return false;
        }
    }
}
