// The chat log of a match: up to four rows of "sender: text" at the bottom right, over the match.
// Ported from Godot NetRumble nr_chat_log.gd, nr_chat_log.tscn,
// gameplay_screen.gd and gameplay_screen.tscn.
#nullable enable

using System;
using NetRumble.Core;
using NetRumble.Core.Online;
using NetRumble.Screens.Online;
using NetRumble.Text;
using UnityEngine;

namespace NetRumble.Screens.Gameplay
{
    /// <summary>The chat log of a match: up to four rows of "sender: text", in a panel at the bottom right.</summary>
    /// <remarks>
    /// <para>
    /// The rows come from the chat log of the session (<see cref="SessionChat.Log"/>),
    /// oldest first, and the panel grows up from the bottom. An empty log draws no panel.
    /// A row whose sender is not in the match's roster shows no row, so a text never shows without its sender's name.
    /// </para>
    /// <para>
    /// The sender's name comes only from <see cref="ScreenText.PlayerName(PlayerState)"/>,
    /// and a row shows as plain text, never as markup, because both the name and the text
    /// come from players (<see cref="HudTextPanel"/>). Each row wraps, up to four lines.
    /// </para>
    /// </remarks>
    internal sealed class ChatLogView
    {
        private const int MaxLinesOfRow = 4;
        private const float Width = 760f;
        private const float RightMargin = 40f;
        private const float BottomMargin = 40f;

        private readonly ScreenText _text;
        private readonly HudTextPanel _panel;

        /// <summary>Builds the empty log under <paramref name="parent"/>, which fills the canvas.</summary>
        public ChatLogView(RectTransform parent, ScreenText text)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            _text = text ?? throw new ArgumentNullException(nameof(text));

            var panel = ScreenShapes.Child(parent, "Chat Log");
            panel.anchorMin = new Vector2(1f, 0f);
            panel.anchorMax = new Vector2(1f, 0f);
            panel.pivot = new Vector2(1f, 0f);
            panel.anchoredPosition = new Vector2(-RightMargin, BottomMargin);
            panel.sizeDelta = new Vector2(Width, 0f);

            _panel = new HudTextPanel(panel, text, "Message", ChatLog.MaxRows, MaxLinesOfRow);
        }

        /// <summary>
        /// Shows the rows of the chat log of <paramref name="chat"/>,
        /// with the names of their senders among <paramref name="players"/>.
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
                var log = chat.Log;

                for (var index = 0; index < log.Count && shown < _panel.RowCount; index++)
                {
                    var row = log[index];

                    if (!chat.TryGetSender(row, players, out var sender))
                    {
                        continue;
                    }

                    _panel.ShowRow(shown, _text.Words(
                        TextId.ChatLine,
                        TextArgument.Text("sender", _text.PlayerName(sender)),
                        TextArgument.Text("text", row.Text)));
                    shown++;
                }
            }

            // An empty log draws no panel.
            _panel.HideFrom(shown);
        }
    }
}
