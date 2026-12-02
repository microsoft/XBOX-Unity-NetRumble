// The match history: the signed-in player's newest completed matches, newest first, with Back at the end.
// Ported from Godot NetRumble match_history_screen.gd and
// match_history_screen.tscn.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Game.Profile;
using NetRumble.Platform.Identity;
using NetRumble.Screens.Focus;
using NetRumble.Text;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Records
{
    /// <summary>
    /// The match history: the signed-in player's newest completed matches, newest first, with Back at the end.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The screen reads the history from the player's saves when it opens, so it needs no network. Each match is one
    /// entry with its date, its game mode, the player's score and the player's place, and Practice matches are there
    /// too. An entry does nothing, but it takes the focus, so the focus can move through a long list and scroll it.
    /// </para>
    /// <para>
    /// A history with no match says so. When the player's saves are not ready,
    /// or the history save cannot be read, a note says so, and Back is the only row.
    /// </para>
    /// <para>
    /// The parts of an entry come from the save, as the game wrote them. The game mode shows its name from the string
    /// table when it is a mode of this build, and the other parts show as the save holds them.
    /// </para>
    /// </remarks>
    internal sealed class MatchHistoryScreen : Screen
    {
        private readonly PlatformUser _player;
        private readonly MatchHistoryStore _history;
        private MenuList? _rows;

        /// <param name="player">The signed-in player, whose saves hold the history.</param>
        /// <param name="history">The store of the match history.</param>
        public MatchHistoryScreen(PlatformUser player, MatchHistoryStore history)
        {
            _player = player ?? throw new ArgumentNullException(nameof(player));
            _history = history ?? throw new ArgumentNullException(nameof(history));
        }

        protected override Selectable? FirstFocus => _rows?.FirstFocus;

        protected override void Build(RectTransform root)
        {
            var content = RecordsPanel.Build(root, Text, TextId.MatchHistory);
            var rows = MenuList.Vertical(content, this);
            var read = _history.Read(_player);

            switch (read.Status)
            {
                case MatchHistoryReadStatus.Read:
                    AddMatches(rows, read.Matches);
                    break;
                case MatchHistoryReadStatus.SavesNotReady:
                    rows.AddMessage(Text.Words(TextId.MatchHistoryNotReady), TextStyles.Body);
                    break;
                default:
                    rows.AddMessage(Text.Words(TextId.MatchHistoryNotRead), TextStyles.Body);
                    break;
            }

            rows.AddButton(TextId.Back, Close);
            _rows = rows;
        }

        private void AddMatches(MenuList rows, IReadOnlyList<MatchRecord> matches)
        {
            if (matches.Count == 0)
            {
                // MonoGame NetRumble UI/Screens/MatchHistoryScreen.cs:70-73: a note, as Options' notes.
                rows.AddNote(Text.Words(TextId.MatchHistoryEmpty), TextStyles.Body);
                return;
            }

            foreach (var match in matches)
            {
                // MonoGame NetRumble UI/Screens/MatchHistoryScreen.cs:107-140: the date over the rest of the match.
                rows.AddTwoLineEntry(match.Date, DetailWords(match));
            }
        }

        /// <summary>
        /// The words of one match under its date: its game mode,
        /// the score and the place, each part only when the save has it.
        /// </summary>
        private string DetailWords(MatchRecord match)
        {
            var parts = new List<string>(3);

            if (match.GameMode.Length > 0)
            {
                parts.Add(
                    GameModeWords.TryForSavedName(match.GameMode, out var mode) ? Text.Words(mode) : match.GameMode);
            }

            parts.Add(Text.Words(TextId.MatchHistoryScore, TextArgument.Number("score", match.Score)));

            if (match.Placement > 0 && match.PlayerCount > 0)
            {
                parts.Add(Text.Words(
                    TextId.MatchHistoryPlacement,
                    TextArgument.Number("placement", match.Placement),
                    TextArgument.Number("players", match.PlayerCount)));
            }

            return string.Join(Text.Words(TextId.MatchHistoryPartSeparator), parts);
        }
    }
}
