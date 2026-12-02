// The look that the match history and the leaderboards share: the background, and a panel with a title and a list.
// Ported from Godot NetRumble match_history_screen.tscn and leaderboards_screen.tscn.
// The panel is MonoGame NetRumble's:
// UI/Screens/MatchHistoryScreen.cs:32 (960 by 800) and UI/Screen.cs:118-131,209-219.
#nullable enable

using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Focus;
using NetRumble.Text;
using UnityEngine;

namespace NetRumble.Screens.Records
{
    /// <summary>
    /// The look that the match history and the leaderboards share: the background, and a panel in the
    /// middle of the window with a title bar and a list that scrolls. The screen puts its rows in the list.
    /// </summary>
    /// <remarks>
    /// The panel has MonoGame NetRumble's size, 960 by 800 design pixels. The list scrolls,
    /// and it keeps the row with the focus in view, so a gamepad reaches each row of a long list.
    /// </remarks>
    internal static class RecordsPanel
    {
        private static readonly Vector2 PanelSize = new Vector2(960f, 800f);

        /// <summary>
        /// Builds the background, the panel with its title bar and <paramref name="title"/>,
        /// and the list that scrolls, under <paramref name="root"/>.
        /// </summary>
        /// <returns>The parent of the list's rows. It grows with them.</returns>
        public static RectTransform Build(RectTransform root, ScreenText text, TextId title)
        {
            ScreenShapes.Fill(root, "Background", ScreenColours.PanelScreenBackground);
            var rows = MenuPanel.Open(root, text, text.Words(title), PanelSize);
            return ScrollList.Create(rows, "List").Content;
        }
    }
}