// The roster over a match: each player's microphone mark, name and score, best score first, in a panel at the top left.
// Ported from Godot NetRumble nr_roster_overlay.gd, gameplay_screen.gd,
// gameplay_screen.tscn and netrumble.tres, and from MonoGame NetRumble RosterOverlay.cs.
// The geometry, the colours and the icons are MonoGame NetRumble's
// UI/Elements/RosterOverlay.cs:31-112 and UI/Screens/GameplayScreen.cs:766 (the panel at 40, 40).
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core;
using NetRumble.Core.Online;
using NetRumble.Screens.Online;
using NetRumble.Text;
using TMPro;
using UnityEngine;

namespace NetRumble.Screens.Gameplay
{
    /// <summary>The roster over a match: up to four players, each with a name and a score, best score first.</summary>
    /// <remarks>
    /// <para>
    /// The name column is as wide as the longest name, and the score column follows it, so a short roster stays narrow.
    /// A row is never wider than 280 design pixels: a longer name ends in an ellipsis.
    /// Each row keeps Godot's room at its left for the microphone icon of voice chat, which only an online match shows:
    /// a muted voice in the theme's colour of an error, as in Godot, and a player who talks,
    /// as MonoGame's roster shows it. The marks change each time that a player starts or stops talking,
    /// so the screen shows them again in each frame (<see cref="ShowMarks"/>).
    /// </para>
    /// <para>
    /// The panel fits the rows that show, and an empty roster draws no panel. A name comes only from
    /// <see cref="ScreenText.PlayerName(PlayerState)"/>, and it shows as plain text, never as markup.
    /// </para>
    /// <para>
    /// The rows keep Godot's height of 36 design pixels, which is lower than a line of the minimum text size.
    /// TextMeshPro draws nothing of a name that can end in an ellipsis when its line is higher than its label,
    /// so each label of a row is as high as its line, and stays in the middle of the row.
    /// </para>
    /// </remarks>
    internal sealed class RosterOverlay
    {
        /// <summary>A match is four players, so four rows are the whole roster.</summary>
        private const int MaxRows = 4;
        private const float RowHeight = 36f;

        /// <summary>The side of the microphone mark, in design pixels.</summary>
        private const float IconSize = 24f;

        /// <summary>The left of the name column: Godot's microphone mark of 24 design pixels, and a gap of 8.</summary>
        private const float NameLeft = 32f;

        private const float NameScoreGap = 16f;

        /// <summary>
        /// The narrowest score column: two digits, so the panel does not jitter as the scores change.
        /// </summary>
        private const float MinScoreWidth = 24f;

        private const float MaxScoreWidth = 64f;
        private const float MaxRowWidth = 280f;
        private const float PaddingX = 12f;
        private const float PaddingY = 6f;
        private const float PanelLeft = 40f;
        private const float PanelTop = 40f;
        private const float BorderWidth = 2f;

        private readonly ScreenText _text;
        private readonly RectTransform _panel;
        private readonly GameObject _panelLook;
        private readonly RectTransform[] _rows = new RectTransform[MaxRows];
        private readonly TextMeshProUGUI[] _names = new TextMeshProUGUI[MaxRows];
        private readonly TextMeshProUGUI[] _scores = new TextMeshProUGUI[MaxRows];
        private readonly MicrophoneIcon[] _microphones = new MicrophoneIcon[MaxRows];

        // The player of each row that shows, for the microphone marks of each frame. Null for a row that does not show.
        private readonly PlayerState?[] _players = new PlayerState?[MaxRows];

        /// <summary>Builds the empty roster under <paramref name="parent"/>, which fills the canvas.</summary>
        public RosterOverlay(RectTransform parent, ScreenText text)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            _text = text ?? throw new ArgumentNullException(nameof(text));
            _panel = ScreenShapes.Child(parent, "Roster");

            var look = ScreenShapes.Area(_panel, "Panel");
            ScreenShapes.Fill(look, "Fill", ScreenColours.OverlayFill);
            ScreenShapes.Frame(look, "Border", BorderWidth, ScreenColours.OverlayBorder);
            _panelLook = look.gameObject;

            for (var index = 0; index < MaxRows; index++)
            {
                var row = ScreenShapes.Child(
                    _panel,
                    "Row " + (index + 1).ToString(System.Globalization.CultureInfo.InvariantCulture));

                var name = text.Label(row, "Name", string.Empty, TextStyles.HudRoster);
                name.alignment = TextAlignmentOptions.Left;
                name.textWrappingMode = TextWrappingModes.NoWrap;
                name.overflowMode = TextOverflowModes.Ellipsis;
                name.richText = false;

                var score = text.Label(row, "Score", string.Empty, TextStyles.HudRoster);
                score.alignment = TextAlignmentOptions.Right;
                score.textWrappingMode = TextWrappingModes.NoWrap;
                score.color = ScreenColours.Accent;

                var microphoneArea = ScreenShapes.Child(row, "Microphone");
                ScreenShapes.PlaceInParent(microphoneArea, 0f, (RowHeight - IconSize) * 0.5f, IconSize, IconSize);
                var microphone = MicrophoneIcon.Build(microphoneArea, ScreenColours.HudMutedMark);

                row.gameObject.SetActive(false);
                _rows[index] = row;
                _names[index] = name;
                _scores[index] = score;
                _microphones[index] = microphone;
            }

            PlacePanel(MaxRowWidth, 0);
        }

        /// <summary>
        /// Shows the roster, or hides it, as the player's setting asks. The rows keep their players while it is hidden.
        /// </summary>
        public void SetShown(bool shown)
        {
            if (_panel.gameObject.activeSelf != shown)
            {
                _panel.gameObject.SetActive(shown);
            }
        }

        /// <summary>
        /// Shows <paramref name="players"/>, which come best score first, up to four of them, with the microphone
        /// mark of each from <paramref name="chat"/>, the chat of an online session, or none in Practice.
        /// </summary>
        public void Show(IReadOnlyList<PlayerState> players, SessionChat? chat)
        {
            if (players is null)
            {
                throw new ArgumentNullException(nameof(players));
            }

            var shown = Math.Min(players.Count, MaxRows);
            var nameWidth = 0f;
            var scoreWidth = MinScoreWidth;

            for (var index = 0; index < MaxRows; index++)
            {
                var visible = index < shown;
                _rows[index].gameObject.SetActive(visible);
                _players[index] = visible ? players[index] : null;

                if (!visible)
                {
                    continue;
                }

                var player = players[index];
                var name = _names[index];
                var score = _scores[index];
                name.text = _text.PlayerName(player);
                score.text = _text.Words(TextId.WholeNumber, TextArgument.Number("number", player.Score));
                nameWidth = Math.Max(nameWidth, name.GetPreferredValues(name.text).x);
                scoreWidth = Math.Max(scoreWidth, score.GetPreferredValues(score.text).x);
            }

            ShowMarks(chat);

            // The columns are shared by every row, so the scores line up.
            scoreWidth = Math.Min(scoreWidth, MaxScoreWidth);
            nameWidth = Mathf.Clamp(nameWidth, 0f, MaxRowWidth - NameLeft - NameScoreGap - scoreWidth);
            var rowWidth = NameLeft + nameWidth + NameScoreGap + scoreWidth;

            for (var index = 0; index < shown; index++)
            {
                ScreenShapes.PlaceInParent(_rows[index], PaddingX, PaddingY + (RowHeight * index), rowWidth, RowHeight);

                // A row is lower than a line of the minimum text size, so each label takes the height of its line.
                ScreenShapes.PlaceLineInParent(_names[index], NameLeft, 0f, nameWidth, RowHeight);
                ScreenShapes.PlaceLineInParent(_scores[index], rowWidth - scoreWidth, 0f, scoreWidth, RowHeight);
            }

            PlacePanel(rowWidth, shown);
        }

        /// <summary>
        /// Shows the microphone mark of each player of the rows from <paramref name="chat"/>,
        /// the chat of an online session, or none in Practice. Call it in each frame while the roster shows,
        /// because a mark changes each time that a player starts or stops talking. Allocates nothing.
        /// </summary>
        public void ShowMarks(SessionChat? chat)
        {
            for (var index = 0; index < MaxRows; index++)
            {
                _microphones[index]
                    .Show(_players[index] is { } player && chat != null ? chat.MarkOf(player) : MicrophoneMark.None);
            }
        }

        private void PlacePanel(float rowWidth, int shown)
        {
            ScreenShapes.PlaceInDesignFrame(
                _panel,
                PanelLeft,
                PanelTop,
                PanelLeft + rowWidth + (2f * PaddingX),
                PanelTop + (RowHeight * shown) + (2f * PaddingY));

            // An empty roster draws no bare panel.
            _panelLook.SetActive(shown > 0);
        }
    }
}
