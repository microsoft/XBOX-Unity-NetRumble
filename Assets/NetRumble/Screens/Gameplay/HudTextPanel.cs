// A panel of rows of plain text over a match, which grows up from its bottom edge, for the chat log and the captions.
// Ported from Godot NetRumble nr_chat_log.tscn and netrumble.tres.
#nullable enable

using System;
using System.Globalization;
using NetRumble.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Gameplay
{
    /// <summary>
    /// A panel of rows of plain text over a match, which grows up from its bottom edge:
    /// the look of Godot NetRumble's chat log, which the chat log and the captions of the voice chat share.
    /// </summary>
    /// <remarks>
    /// The owner places the panel and says what each row shows. A row shows as plain text, never as markup, because the
    /// rows show the words of players. A panel without a row draws nothing.
    /// </remarks>
    internal sealed class HudTextPanel
    {
        private const int PaddingX = 16;
        private const int PaddingY = 12;
        private const float RowSpacing = 8f;

        private static readonly Color Background = new Color(0.02f, 0.03f, 0.03f, 0.85f);

        private readonly GameObject _panel;
        private readonly TextMeshProUGUI[] _rows;

        /// <summary>
        /// Builds the empty panel on <paramref name="panel"/>, which its owner placed over the match.
        /// </summary>
        /// <param name="panel">The place of the panel.
        /// Its height follows its rows, so anchor it at its bottom edge.</param>
        /// <param name="text">The text of the screens, which makes the rows.</param>
        /// <param name="rowName">The name of each row in the hierarchy, before the row's number from 1.</param>
        /// <param name="rowCount">The number of rows that the panel can show.</param>
        /// <param name="maxLinesOfRow">The number of lines to which a row wraps.</param>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="rowCount"/>
        /// or <paramref name="maxLinesOfRow"/> is not positive.</exception>
        public HudTextPanel(RectTransform panel, ScreenText text, string rowName, int rowCount, int maxLinesOfRow)
        {
            if (panel == null)
            {
                throw new ArgumentNullException(nameof(panel));
            }

            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (rowName is null)
            {
                throw new ArgumentNullException(nameof(rowName));
            }

            if (rowCount <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(rowCount), rowCount, "A panel needs at least one row.");
            }

            if (maxLinesOfRow <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(maxLinesOfRow),
                    maxLinesOfRow,
                    "A row needs at least one line.");
            }

            var fill = panel.gameObject.AddComponent<Image>();
            fill.color = Background;
            fill.raycastTarget = false;

            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(PaddingX, PaddingX, PaddingY, PaddingY);
            layout.spacing = RowSpacing;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var fitter = panel.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            _rows = new TextMeshProUGUI[rowCount];

            for (var index = 0; index < _rows.Length; index++)
            {
                var row = text.Label(
                    panel,
                    rowName + " " + (index + 1).ToString(CultureInfo.InvariantCulture),
                    string.Empty,
                    TextStyles.ChatMessage);
                row.alignment = TextAlignmentOptions.Left;
                row.richText = false;
                row.maxVisibleLines = maxLinesOfRow;
                row.gameObject.SetActive(false);
                _rows[index] = row;
            }

            _panel = panel.gameObject;
            _panel.SetActive(false);
        }

        /// <summary>The number of rows that the panel can show.</summary>
        public int RowCount => _rows.Length;

        /// <summary>Shows <paramref name="words"/> in row <paramref name="index"/>, from 0 at the top.</summary>
        /// <exception cref="ArgumentOutOfRangeException">The index is negative,
        /// or not below <see cref="RowCount"/>.</exception>
        public void ShowRow(int index, string words)
        {
            if ((uint)index >= (uint)_rows.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, "The panel has no row there.");
            }

            _rows[index].text = words;
            _rows[index].gameObject.SetActive(true);
        }

        /// <summary>
        /// Hides the rows from <paramref name="count"/> on, and the whole panel when <paramref name="count"/> is 0.
        /// </summary>
        public void HideFrom(int count)
        {
            for (var index = Math.Max(count, 0); index < _rows.Length; index++)
            {
                _rows[index].gameObject.SetActive(false);
            }

            _panel.SetActive(count > 0);
        }
    }
}
