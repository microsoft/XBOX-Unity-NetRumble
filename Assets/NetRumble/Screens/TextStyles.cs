// The text sizes of the screens: one class owns every size, and no size is below the readable minimum.
// The sizes are MonoGame NetRumble's: Content/Fonts/UI*.spritefont (Selawik Regular at 20, 24, 26,
// 29, 32, 38, 51 and 64 points), the roles in UI/UiTheme.cs and Content/AssetRegistry.cs:71-94,
// and the HUD in UI/Screens/GameplayScreen.cs:310-342,766,798-813.
#nullable enable

using System;

namespace NetRumble.Screens
{
    /// <summary>
    /// Every text size of the screens, in design pixels of the 1920 by 1080 canvas. No size is
    /// below <see cref="MinimumSize"/>.
    /// </summary>
    /// <remarks>
    /// <para>
    /// MonoGame's sprite fonts give a size in points, and its font importer rasterises them at
    /// 96 dots per inch, so a glyph's em is the size times 4/3 in pixels. A TextMesh Pro size
    /// is the em in pixels, so each size here is MonoGame's times 4/3.
    /// </para>
    /// <para>
    /// The minimum follows the Xbox Accessibility Guidelines (XAG 101): on a console, text at
    /// 1080p has a body height of at least 26 pixels, and on a PC at least 18. The body height
    /// runs from the lowest descender to the highest ascender, so it is not the font size.
    /// MonoGame's smallest font, 20 points, is 26.7 pixels, so it rises to the minimum of 28.
    /// </para>
    /// </remarks>
    public static class TextStyles
    {
        /// <summary>The smallest size of any text of the screens, in design pixels.</summary>
        public const float MinimumSize = 28f;

        private const float PointsToPixels = 96f / 72f;

        private const float SmallPoints = 20f * PointsToPixels;
        private const float BodyPoints = 26f * PointsToPixels;
        private const float PanelHeaderPoints = 29f * PointsToPixels;
        private const float ButtonPoints = 32f * PointsToPixels;
        private const float SubtitlePoints = 38f * PointsToPixels;
        private const float TitlePoints = 51f * PointsToPixels;
        private const float DisplayPoints = 64f * PointsToPixels;

        /// <summary>Labels, player names, and the text of the lobby panels: MonoGame's Body font, 26 points.</summary>
        public static readonly TextStyle Body = new TextStyle(BodyPoints);

        /// <summary>Buttons and menu rows: MonoGame's Button font, 32 points.</summary>
        public static readonly TextStyle Button = new TextStyle(ButtonPoints);

        /// <summary>
        /// The header of a section in a menu list: MonoGame's MenuList.AddHeader draws it in the Body font.
        /// </summary>
        public static readonly TextStyle SectionHeader = new TextStyle(BodyPoints);

        /// <summary>The header of a panel: MonoGame's PanelHeader font, 29 points.</summary>
        public static readonly TextStyle PanelHeader = new TextStyle(PanelHeaderPoints);

        /// <summary>
        /// The title of a lobby panel, such as the ship, the colour or the roster: the PanelHeader font.
        /// </summary>
        public static readonly TextStyle LobbyPanelHeader = new TextStyle(PanelHeaderPoints);

        /// <summary>The title of a dialog box: MonoGame's Subtitle font, 38 points.</summary>
        public static readonly TextStyle DialogTitle = new TextStyle(SubtitlePoints);

        /// <summary>The message of a dialog box: the Button font.</summary>
        public static readonly TextStyle DialogMessage = new TextStyle(ButtonPoints);

        /// <summary>
        /// The title of a screen, such as the match history or the leaderboards: MonoGame's Title font, 51 points.
        /// </summary>
        public static readonly TextStyle ScreenTitle = new TextStyle(TitlePoints);

        /// <summary>The caption of the loading screen: MonoGame's Display font, 64 points.</summary>
        public static readonly TextStyle LoadingCaption = new TextStyle(DisplayPoints);

        /// <summary>The line of the sign-in screen that says what happens: the Button font.</summary>
        public static readonly TextStyle SignInStatus = new TextStyle(ButtonPoints);

        /// <summary>The detail under it: the step of the sign-in, or why the sign-in failed. The Small font.</summary>
        public static readonly TextStyle SignInDetail = new TextStyle(SmallPoints);

        /// <summary>The local player's score in a match: the Subtitle font.</summary>
        public static readonly TextStyle HudScore = new TextStyle(SubtitlePoints);

        /// <summary>The time left in a match: the Title font.</summary>
        public static readonly TextStyle HudClock = new TextStyle(TitlePoints);

        /// <summary>The seconds before a match starts: the Title font drawn at scale 3.2.</summary>
        public static readonly TextStyle HudCountdown = new TextStyle(TitlePoints * 3.2f);

        /// <summary>The line while the players of a match load: the Subtitle font.</summary>
        public static readonly TextStyle HudWaiting = new TextStyle(SubtitlePoints);

        /// <summary>The weapon line of the local ship: the Body font.</summary>
        public static readonly TextStyle HudWeapon = new TextStyle(BodyPoints);

        /// <summary>The names and the scores of the roster over a match: the Small font.</summary>
        public static readonly TextStyle HudRoster = new TextStyle(SmallPoints);

        /// <summary>A row of the chat log of a match: the Small font.</summary>
        public static readonly TextStyle ChatMessage = new TextStyle(SmallPoints);

        /// <summary>
        /// The small print of the screens, such as the build number and the controls hint: the Small font.
        /// </summary>
        public static readonly TextStyle Fine = new TextStyle(SmallPoints);
    }

    /// <summary>The look of one kind of text. Only <see cref="TextStyles"/> makes them.</summary>
    public sealed class TextStyle
    {
        /// <param name="designSize">The size in the design, such as MonoGame's.
        /// A size below the minimum rises to it.</param>
        internal TextStyle(float designSize)
        {
            Size = Math.Max(designSize, TextStyles.MinimumSize);
        }

        /// <summary>The font size, in design pixels: never below <see cref="TextStyles.MinimumSize"/>.</summary>
        public float Size { get; }
    }
}
