// The colours of the ships, from the palette of the game rules, as colours of the screens.
#nullable enable

using NetRumble.Core.Tuning;
using UnityEngine;

namespace NetRumble.Screens
{
    /// <summary>The colours of the ships, from the palette of the game rules, for the screens.</summary>
    internal static class ShipColours
    {
        /// <summary>The number of ship colours.</summary>
        public static int Count => TuningLibrary.Palette.Size;

        /// <summary>The colour of a ship colour ID.</summary>
        public static Color Of(int colourId)
        {
            var colour = TuningLibrary.Palette.ColorAt(colourId);
            return new Color32(colour.R, colour.G, colour.B, colour.A);
        }
    }
}
