// The colours of the screens: one class owns the colours that the screens share.
// Ported from Godot NetRumble netrumble.tres, dialog_box.tscn, loading_screen.tscn, acquire_user_screen.tscn,
// main_menu_screen.tscn, lobby_screen.gd, gameplay_screen.gd, nr_roster_row.gd and nr_roster_overlay.gd.
// The values are MonoGame NetRumble's, byte for byte: UI/UiTheme.cs:27-89,
// UI/Elements/RosterRow.cs:34-35, UI/Screens/AcquireUserScreen.cs:275 and UI/ScreenManager.cs:376-379.
#nullable enable

using UnityEngine;

namespace NetRumble.Screens
{
    /// <summary>The colours that the screens share, from NetRumble's theme.</summary>
    internal static class ScreenColours
    {
        /// <summary>
        /// The accent of the theme: the focus mark, the line under the
        /// title of a dialog, and the detail line of the sign-in screen.
        /// </summary>
        public static readonly Color Accent = new Color32(31, 212, 138, 255);

        /// <summary>Every text of the screens.</summary>
        public static readonly Color Text = new Color32(255, 255, 255, 255);

        /// <summary>The text of a button that is turned off.</summary>
        public static readonly Color DisabledText = new Color32(153, 153, 153, 255);

        /// <summary>The background of a full screen, such as the loading screen.</summary>
        public static readonly Color ScreenBackground = new Color32(5, 8, 8, 255);

        /// <summary>
        /// The background of a menu screen with a panel, such as the options:
        /// MonoGame paints no fill there, so its clear colour shows (NetRumbleGame.cs:501, Fx/Starfield.cs:44).
        /// </summary>
        public static readonly Color PanelScreenBackground = new Color32(0, 0, 16, 255);

        /// <summary>The shade over the screen under a dialog.</summary>
        public static readonly Color Shade = new Color32(0, 0, 0, 140);

        /// <summary>The fill of a panel, such as a dialog.</summary>
        public static readonly Color PanelFill = new Color32(10, 13, 13, 242);

        /// <summary>The border of a panel, and a microphone mark that is not muted: the theme's neutral.</summary>
        public static readonly Color PanelBorder = new Color32(189, 199, 199, 168);

        /// <summary>The title bar of a dialog.</summary>
        public static readonly Color TitleBar = new Color32(13, 56, 38, 255);

        /// <summary>The title bar of a dialog that reports a failure.</summary>
        public static readonly Color FailureTitleBar = new Color32(115, 15, 26, 255);

        /// <summary>The line under the title of a dialog that reports a failure.</summary>
        public static readonly Color FailureTitleLine = new Color32(255, 69, 69, 255);

        /// <summary>A button.</summary>
        public static readonly Color Button = new Color32(189, 199, 199, 46);

        /// <summary>A button with the focus. The pointer gives a button the focus too.</summary>
        public static readonly Color FocusedButton = new Color32(189, 199, 199, 97);

        /// <summary>A button while it is pressed.</summary>
        public static readonly Color PressedButton = new Color32(31, 212, 138, 89);

        /// <summary>A button that is turned off.</summary>
        public static readonly Color DisabledButton = new Color32(189, 199, 199, 18);

        /// <summary>
        /// A note that stays out of the way, such as the build line of the main menu: white at half strength.
        /// </summary>
        public static readonly Color FaintText = new Color(1f, 1f, 1f, 0.5f);

        /// <summary>The ring that turns on the sign-in screen while the sign-in runs.</summary>
        public static readonly Color Spinner = new Color32(209, 235, 224, 191);

        /// <summary>
        /// A tab of the lobby that the player has not chosen, such as a ship that is not the player's.
        /// </summary>
        public static readonly Color Tab = new Color(0.74f, 0.78f, 0.78f, 0.15f);

        /// <summary>The tab of the lobby that the player has chosen.</summary>
        public static readonly Color ChosenTab = new Color(0.74f, 0.78f, 0.78f, 0.65f);

        /// <summary>
        /// The part of its strength that a ship colour keeps when another player has it: Godot darkens it by 60%.
        /// </summary>
        public const float TakenColourStrength = 0.4f;

        /// <summary>The empty part of a bar of the match, such as the hull bar.</summary>
        public static readonly Color HudBarBackground = new Color32(31, 31, 36, 217);

        /// <summary>The full part of the hull bar.</summary>
        public static readonly Color HudHealth = new Color32(217, 56, 56, 255);

        /// <summary>The full part of the shield bar.</summary>
        public static readonly Color HudShield = new Color32(64, 140, 242, 255);

        /// <summary>The microphone mark of a muted voice on a roster slot of the lobby.</summary>
        public static readonly Color MutedMark = new Color32(255, 64, 64, 217);

        /// <summary>
        /// The microphone mark of a muted voice on the roster over a match: the theme's colour of an error.
        /// </summary>
        public static readonly Color HudMutedMark = new Color32(255, 69, 69, 255);

        // The colours below come from MonoGame NetRumble UI/UiTheme.cs:27-89.

        /// <summary>
        /// The theme's neutral, opaque: the header of a section of a list, and a ready ring's outline.
        /// </summary>
        public static readonly Color Neutral = new Color32(189, 199, 199, 255);

        /// <summary>The text of a button while it is pressed.</summary>
        public static readonly Color PressedText = new Color32(122, 242, 186, 255);

        /// <summary>The panel behind the rows of a menu screen.</summary>
        public static readonly Color ScreenPanel = new Color32(5, 8, 8, 217);

        public static readonly Color PopupScreenPanel = ScreenBackground;

        /// <summary>The fill of an overlay over a match, such as the roster.</summary>
        public static readonly Color OverlayFill = new Color32(5, 8, 8, 140);

        /// <summary>The border of an overlay over a match: the neutral at 35%.</summary>
        public static readonly Color OverlayBorder = new Color32(189, 199, 199, 89);

        /// <summary>
        /// The tint of a lobby background panel, and of a microphone icon that is not muted: the neutral at 66%.
        /// </summary>
        public static readonly Color PanelTexture = new Color32(189, 199, 199, 168);
    }
}
