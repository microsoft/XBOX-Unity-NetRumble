// A match's results: each player's place, name and score, best first, and OK to the lobby. Online rows open actions.
// Ported from Godot NetRumble gameplay_screen.gd.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Core;
using NetRumble.Core.Net;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Flow;
using NetRumble.Screens.Focus;
using NetRumble.Screens.Online;
using NetRumble.Text;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Gameplay
{
    /// <summary>The results of a match that ended, over the match: a row for each player's standing, and OK.</summary>
    /// <remarks>
    /// <para>
    /// The rows come in the order of the standings, best first, each with the player's place, name and score.
    /// A standing of a player who is no longer in the match shows no name. When no standing is left,
    /// the screen says that the match has ended. When everyone else left, it says so above the rows.
    /// </para>
    /// <para>
    /// In an online match, the row of a player who is still in the match opens the player's actions
    /// (<see cref="PlayerActionsScreen"/>), as the lobby's roster does: View Profile and Report Player for another
    /// player whose Xbox ID XBOX services confirmed, and the note that there is nothing to do for the player's own row.
    /// So each other player of the results can get a profile card, which the rule of profile access of XBOX asks
    /// for each list of players. Such a row also shows the player's gamer picture, as MonoGame's list of the
    /// players of the results does (<see cref="PlayerPictures"/>). The other rows, and each row of Practice,
    /// are entries that do nothing, because no action can work for them. Godot's results take no input.
    /// </para>
    /// <para>
    /// OK has the focus first, so a press goes back to the lobby at once; up moves onto the rows.
    /// OK and Back close the results before the flow goes back to the lobby,
    /// so the flow never closes the wrong screen. A name shows as it is, never as markup.
    /// </para>
    /// </remarks>
    internal sealed class MatchResultsScreen : Screen
    {
        private readonly MatchResult _result;
        private readonly PlayerRoster _players;
        private readonly PlayFlow _flow;
        private readonly List<StandingRow> _standingRows = new List<StandingRow>();
        private Selectable? _ok;
        private bool _hasAnswered;

        /// <param name="result">The result of the match, with its standings.</param>
        /// <param name="players">The players of the match, for the names and the player's actions.</param>
        /// <param name="flow">The play flow: OK goes back to its lobby,
        /// and its online session gives the player's actions.</param>
        public MatchResultsScreen(MatchResult result, PlayerRoster players, PlayFlow flow)
        {
            _result = result ?? throw new ArgumentNullException(nameof(result));
            _players = players ?? throw new ArgumentNullException(nameof(players));
            _flow = flow ?? throw new ArgumentNullException(nameof(flow));
        }

        public override bool IsPopup => true;

        protected override Selectable? FirstFocus => _ok;

        protected override void OnFrame(float deltaSeconds)
        {
            foreach (var standingRow in _standingRows)
            {
                standingRow.Shown = standingRow.Row.HasVisiblePicture;
            }
        }

        protected override void Build(RectTransform root)
        {
            var title = Text.Words(TextId.MatchComplete);
            var note = Note();
            var body = note.Length > 0
                ? DialogPanel.Build(root, Text, title, note)
                : DialogPanel.BuildEmpty(root, Text, title);
            var rows = MenuList.Vertical(body, this);

            foreach (var standing in _result.Standings)
            {
                AddStanding(rows, standing);
            }

            _ok = rows.AddButton(TextId.Ok, ReturnToLobby).Control;
            _flow.Changed += OnFlowChanged;
        }

        protected override void OnBack() => ReturnToLobby();

        // The words above the rows: that the match has ended when no standing is left, or that everyone else left.
        private string Note()
        {
            if (_result.Standings.Count == 0)
            {
                return Text.Words(TextId.MatchNoStandings);
            }

            // The rows show the standings, so the note keeps only the words around the place of the standings.
            return _result.Reason == MatchEndReason.LastPlayerStanding
                ? Text.Words(TextId.MatchEveryoneElseLeft, TextArgument.Text("standings", string.Empty)).Trim()
                : string.Empty;
        }

        // The row of a player who is still in an online match opens the player's actions, and shows the player's
        // gamer picture, as MonoGame's list of the players of the results does. Any other row is an entry.
        private void AddStanding(MenuList rows, MatchStanding standing)
        {
            if (!_players.TryGetValue(standing.PeerId, out var player))
            {
                rows.AddEntry(StandingWords(standing, string.Empty));
                return;
            }

            var words = StandingWords(standing, Text.PlayerName(player));

            if (_flow.Chat is { } chat && _flow.Profiles is { } profiles)
            {
                var row =
                    rows.AddPlayerButton(words, () => Stack.Push(new PlayerActionsScreen(chat, profiles, player)));
                var standingRow = new StandingRow(standing, player, row, Time.unscaledTimeAsDouble);
                _standingRows.Add(standingRow);
                standingRow.Requested = Pictures.ShowOn(row, player);
                standingRow.RequestedAt = standingRow.Requested ? Time.unscaledTimeAsDouble : 0d;
                return;
            }

            rows.AddEntry(words);
        }

        private void OnFlowChanged()
        {
            foreach (var standingRow in _standingRows)
            {
                standingRow.Row.RefreshPlayerWords(
                    StandingWords(standingRow.Standing, Text.PlayerName(standingRow.Player)));

                var requested = Pictures.ShowOn(standingRow.Row, standingRow.Player);

                if (!standingRow.Requested && requested)
                {
                    standingRow.Requested = true;
                    standingRow.RequestedAt = Time.unscaledTimeAsDouble;
                }
            }
        }

        protected override void OnClosed()
        {
            _flow.Changed -= OnFlowChanged;

            foreach (var standingRow in _standingRows)
            {
                standingRow.Shown = standingRow.Row.HasVisiblePicture;
                var startedAt = standingRow.Requested ? standingRow.RequestedAt : standingRow.CreatedAt;
                var duration = TimeSpan.FromSeconds(Math.Max(0d, Time.unscaledTimeAsDouble - startedAt));
                Pictures.ReportResultsPictureRow(
                    standingRow.Player.IsLocalPlayer,
                    standingRow.Requested,
                    standingRow.Shown,
                    duration);
            }

            _standingRows.Clear();
        }

        private string StandingWords(MatchStanding standing, string name) => Text.Words(
            TextId.MatchResultLine,
            TextArgument.Number("placement", standing.Placement),
            TextArgument.Text("player", name),
            TextArgument.Number("score", standing.Score));

        private sealed class StandingRow
        {
            public StandingRow(MatchStanding standing, PlayerState player, MenuRow row, double createdAt)
            {
                Standing = standing;
                Player = player;
                Row = row;
                CreatedAt = createdAt;
            }

            public MatchStanding Standing { get; }

            public PlayerState Player { get; }

            public MenuRow Row { get; }

            public double CreatedAt { get; }

            public double RequestedAt { get; set; }

            public bool Requested { get; set; }

            public bool Shown { get; set; }
        }

        private void ReturnToLobby()
        {
            if (_hasAnswered)
            {
                return;
            }

            _hasAnswered = true;
            Close();
            _flow.ReturnToLobby();
        }
    }
}
