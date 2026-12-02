// The look that the sign-in screen and the main menu share: the background and the Xbox and NetRumble logos.
// MonoGame NetRumble UI/Screens/AcquireUserScreen.cs:113-117,218-238 (the starfield and the logos) and
// UI/Screens/MainMenuScreen.cs:35-41,104-111 (a flat fill and the same logos), Fx/MenuBackdrop.cs:27-49.
#nullable enable

using UnityEngine;

namespace NetRumble.Screens.Menus
{
    /// <summary>The look that the sign-in screen and the main menu share.</summary>
    /// <remarks>
    /// Both screens put the logos at the same places, so the hand-over from the sign-in screen to the main menu
    /// changes only the part under them. The sign-in screen draws the drifting starfield over the background colour;
    /// the main menu draws the background colour alone, as MonoGame NetRumble does.
    /// </remarks>
    internal static class MenuBackdrop
    {
        /// <summary>
        /// Builds the background colour, the starfield and the logos under
        /// <paramref name="root"/>, under every other object of the screen.
        /// </summary>
        public static void BuildStarry(RectTransform root)
        {
            ScreenShapes.Fill(root, "Background", ScreenColours.ScreenBackground);
            MenuStarfield.Create(root);
            BuildLogos(root);
        }

        /// <summary>
        /// Builds the background colour and the logos under <paramref name="root"/>,
        /// under every other object of the screen.
        /// </summary>
        public static void BuildFlat(RectTransform root)
        {
            ScreenShapes.Fill(root, "Background", ScreenColours.ScreenBackground);
            BuildLogos(root);
        }

        private static void BuildLogos(RectTransform root)
        {
            var xbox = UiArt.Image(root, "Xbox Logo", UiArt.LogoXbox, Color.white);
            ScreenShapes.PlaceInDesignFrame(xbox.rectTransform, 750f, 128f, 1170f, 278f);

            var netRumble = UiArt.Image(root, "NetRumble Logo", UiArt.LogoNetRumble, Color.white);
            ScreenShapes.PlaceInDesignFrame(netRumble.rectTransform, 266f, 284f, 1646f, 523f);
        }
    }
}