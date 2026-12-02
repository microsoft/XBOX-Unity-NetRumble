// The captions of the voice chat in a match: up to six rows of "speaker: phrase" at the bottom left, over the match.
// Ported from MonoGame NetRumble SttOverlay.cs.
#nullable enable

using System;
using System.Diagnostics.CodeAnalysis;
using NetRumble.Core;
using NetRumble.Core.Online;
using NetRumble.Screens.Online;
using NetRumble.Text;
using UnityEngine;

namespace NetRumble.Screens.Gameplay
{
    /// <summary>
    /// The captions of the voice chat in a match: up to six rows of "speaker:
    /// phrase", in a panel at the bottom left, over the match.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The rows come from the captions of the session (<see cref="SessionChat.Captions"/>), oldest first, and the
    /// panel grows up from above the weapon line. A row goes after six seconds, and empty captions draw no panel.
    /// A phrase whose speaker is not in the match's roster shows no row, so a phrase never shows without
    /// its speaker's name. The notice that captions are not available is a row without a speaker.
    /// </para>
    /// <para>
    /// MonoGame NetRumble draws its captions and the typed texts in one strip across the screen.
    /// This game keeps Godot's chat log of typed texts at the bottom right,
    /// so the captions take the bottom left, and the caption setting never hides a typed text.
    /// </para>
    /// <para>
    /// The speaker's name comes only from <see cref="ScreenText.PlayerName(PlayerState)"/>,
    /// and a row shows as plain text, never as markup, because both the name and the phrase
    /// come from players (<see cref="HudTextPanel"/>). Each row wraps, up to two lines.
    /// </para>
    /// </remarks>
    internal sealed class CaptionOverlayView
    {
        private const int MaxLinesOfRow = 2;

        // From the left edge of the frame to 40 design pixels short
        // of the chat log, which is 760 wide at the right edge.
        private const float Width = 1040f;
        private const float LeftMargin = 40f;

        // 20 design pixels above the weapon line, which starts at y 910 of the 1080 design frame.
        private const float BottomMargin = 190f;

        private readonly ScreenText _text;
        private readonly HudTextPanel _panel;

        /// <summary>Builds the empty captions under <paramref name="parent"/>, which fills the canvas.</summary>
        public CaptionOverlayView(RectTransform parent, ScreenText text)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            _text = text ?? throw new ArgumentNullException(nameof(text));

            var panel = ScreenShapes.Child(parent, "Captions");
            panel.anchorMin = Vector2.zero;
            panel.anchorMax = Vector2.zero;
            panel.pivot = Vector2.zero;
            panel.anchoredPosition = new Vector2(LeftMargin, BottomMargin);
            panel.sizeDelta = new Vector2(Width, 0f);

            _panel = new HudTextPanel(panel, text, "Caption", CaptionLog.MaxLines, MaxLinesOfRow);
        }

        /// <summary>
        /// Shows the captions of <paramref name="chat"/>,
        /// with the names of their speakers among <paramref name="players"/>.
        /// </summary>
        public void Show(SessionChat? chat, PlayerRoster players)
        {
            if (players is null)
            {
                throw new ArgumentNullException(nameof(players));
            }

            var shown = 0;

            if (chat != null)
            {
                var captions = chat.Captions;

                for (var index = 0; index < captions.Count && shown < _panel.RowCount; index++)
                {
                    if (TryGetWords(chat, captions[index], players, out var words))
                    {
                        _panel.ShowRow(shown, words);
                        shown++;
                    }
                }
            }

            // Empty captions draw no panel.
            _panel.HideFrom(shown);
        }

        // The words of a row: the notice, or the phrase after its speaker's name.
        // False when no player of the roster spoke it.
        private bool TryGetWords(
            SessionChat chat,
            CaptionRow row,
            PlayerRoster players,
            [NotNullWhen(true)] out string? words)
        {
            if (row.IsNotice)
            {
                words = _text.Words(TextId.CaptionsUnavailable);
                return true;
            }

            if (chat.TryGetSpeaker(row, players, out var speaker))
            {
                words = _text.Words(
                    TextId.CaptionLine,
                    TextArgument.Text("speaker", _text.PlayerName(speaker)),
                    TextArgument.Text("text", row.Text));
                return true;
            }

            words = null;
            return false;
        }
    }
}
