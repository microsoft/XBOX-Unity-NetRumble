// The leaderboards: everyone's best scores, read on each open, with Refresh, Back, the last submission and profiles.
// Ported from Godot NetRumble leaderboards_screen.gd and leaderboards_screen.tscn.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Platform;
using NetRumble.Platform.Leaderboards;
using NetRumble.Platform.Social;
using NetRumble.Screens.Focus;
using NetRumble.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Records
{
    /// <summary>
    /// The leaderboards: the best scores of all players, best first,
    /// with Refresh and Back, and the notice of the player's last score submission.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each time the screen opens, and at each Refresh, it reads the leaderboard.
    /// Within the wait of the reader's reads, a read gets the last answer again with no call, also a failure, so the
    /// screen never shows an older board than that answer, and Refresh shows turned off until the reader may read
    /// again (<see cref="ILeaderboardReader.CanReadAgain"/>). While the read runs, the list says so, and Back works.
    /// </para>
    /// <para>
    /// Each entry shows its place, the player's name and the score.
    /// The name goes through <see cref="ScreenText.PlayerName(LeaderboardEntry)"/>,
    /// so a run that masks identities shows no name, and the entry shows its words with rich text off.
    /// Each entry takes the focus, so the focus can move through the list and scroll it.
    /// </para>
    /// <para>
    /// A failed read shows the message of its status from the string table,
    /// and Refresh only when that message offers to try again. So a build without a leaderboard
    /// service says that this build does not have the feature, and offers only Back.
    /// A read that could not get the player's sign-in to the online service shows the words of every online
    /// choice for that sign-in (<see cref="LeaderboardResult.OnlineSignInFailure"/>): a player who has no PlayFab
    /// account that the game may make reads "Online play is unavailable.", as at Host Match, and gets only Back.
    /// </para>
    /// <para>
    /// Above the rows, a notice says where the player's last score submission is: pending, posted, not higher than the
    /// player's best score, or not posted. It changes as soon as the submission changes, and it shows nothing while the
    /// player has posted no score in this session. The focus never moves onto it.
    /// </para>
    /// <para>
    /// An answer that comes while another screen covers this one changes the rows,
    /// but the focus stays on the screen on top. The screen ignores an answer that it no longer waits for,
    /// and it lets go of the reader, of the submissions and of the checks of the rows when it closes.
    /// </para>
    /// </remarks>
    internal sealed class LeaderboardsScreen : Screen
    {
        private readonly ILeaderboardReader _reader;
        private readonly IScoreSubmissions _submissions;
        private readonly IProfileCards _cards;
        private LeaderboardProfiles? _profiles;
        private RectTransform? _content;
        private MenuList? _rows;
        private TextMeshProUGUI? _notice;
        private RequestId _read;
        private readonly List<LeaderboardEntry> _entries = new List<LeaderboardEntry>();
        private readonly List<MenuRow> _playerRows = new List<MenuRow>();

        // Refresh while it is turned off, until the reader may read again; then null.
        private MenuRow? _waitingRefresh;

        /// <param name="reader">The leaderboard reader.</param>
        /// <param name="submissions">The last score submission of the signed-in player.</param>
        /// <param name="cards">The platform's profile cards, for View Profile on the rows.</param>
        public LeaderboardsScreen(ILeaderboardReader reader, IScoreSubmissions submissions, IProfileCards cards)
        {
            _reader = reader ?? throw new ArgumentNullException(nameof(reader));
            _submissions = submissions ?? throw new ArgumentNullException(nameof(submissions));
            _cards = cards ?? throw new ArgumentNullException(nameof(cards));
        }

        protected override Selectable? FirstFocus => _rows?.FirstFocus;

        protected override void Build(RectTransform root)
        {
            _content = RecordsPanel.Build(root, Text, TextId.Leaderboards);
            _reader.Completed += OnReadCompleted;
            _submissions.Changed += ShowNotice;
            _profiles = new LeaderboardProfiles(_reader, _cards);
            _profiles.LabelReady += RefreshPlayerName;
            Read();
        }

        protected override void OnClosed()
        {
            _reader.Completed -= OnReadCompleted;
            _submissions.Changed -= ShowNotice;
            if (_profiles is { } profiles) { profiles.LabelReady -= RefreshPlayerName; }
            _profiles?.Dispose();
            _profiles = null;
        }

        // Turns Refresh on once the reader may read again.
        protected override void OnFrame(float deltaSeconds)
        {
            if (_waitingRefresh is { } refresh && _reader.CanReadAgain)
            {
                _waitingRefresh = null;
                refresh.Enable();
            }
        }

        /// <summary>
        /// Starts a read of the leaderboard, and shows that it runs. The checks of the earlier rows end.
        /// </summary>
        private void Read()
        {
            _profiles?.Stop();
            _entries.Clear();
            _playerRows.Clear();
            _read = _reader.ReadTop();
            _waitingRefresh = null;

            var rows = NewRows();
            rows.AddMessage(Text.Words(TextId.LeaderboardsLoading), TextStyles.Body);
            rows.AddButton(TextId.Back, Close);
            ShowRows(rows);
        }

        private void OnReadCompleted(RequestId read, LeaderboardResult result)
        {
            if (read != _read)
            {
                return;
            }

            _read = RequestId.None;
            var rows = NewRows();

            if (result.Outcome.Succeeded)
            {
                AddEntries(rows, result.Entries);
                AddRefresh(rows);
                _profiles?.Check(read);
            }
            else
            {
                var message = MessageFor(result);
                rows.AddMessage(Text.Words(message), TextStyles.Body);

                if (message.OffersRetry)
                {
                    AddRefresh(rows);
                }
            }

            rows.AddButton(TextId.Back, Close);
            ShowRows(rows);
        }

        // Refresh, turned off while the reader may not read again yet,
        // so a press cannot reach the reader within its wait.
        private void AddRefresh(MenuList rows)
        {
            var refresh = rows.AddButton(TextId.Refresh, Read);

            if (!_reader.CanReadAgain)
            {
                refresh.Disable();
                _waitingRefresh = refresh;
            }
        }

        private void AddEntries(MenuList rows, IReadOnlyList<LeaderboardEntry> entries)
        {
            if (entries.Count == 0)
            {
                rows.AddMessage(Text.Words(TextId.LeaderboardEmpty), TextStyles.Body);
                return;
            }

            for (var index = 0; index < entries.Count; index++)
            {
                var entry = entries[index];
                var row = index;
                _entries.Add(entry);
                _playerRows.Add(rows.AddPlayerButton(RowWords(entry, row), () => OpenPlayer(entry, row)));
            }
        }

        private string RowWords(LeaderboardEntry entry, int row) => Text.Words(
            TextId.LeaderboardRow,
            TextArgument.Number("rank", entry.Rank),
            TextArgument.Text("player", _profiles?.PlayerName(Text, entry, row) ?? Text.PlayerName(entry)),
            TextArgument.Number("score", entry.Score));

        private void RefreshPlayerName(int row)
        {
            if (row >= 0 && row < _playerRows.Count) { _playerRows[row]
                .RefreshPlayerWords(RowWords(_entries[row], row)); }
        }

        // The actions for the player of a row: View Profile once the row's Xbox ID is confirmed.
        private void OpenPlayer(LeaderboardEntry entry, int row)
        {
            if (_profiles is { } profiles)
            {
                Stack.Push(new LeaderboardPlayerScreen(profiles, entry, row));
            }
        }

        /// <summary>
        /// The message of a failed read. A read that could not get the player's sign-in to the online
        /// service shows the words that every online choice shows for that sign-in. A read names no sandbox,
        /// so a wrong sandbox, like a read that ended with no message of its own, shows the message of a failed call.
        /// </summary>
        private static FailureMessage MessageFor(LeaderboardResult result)
        {
            if (result.OnlineSignInFailure != PlatformStatus.Ok)
            {
                return FailureMessages.ForOnlineSignIn(result.OnlineSignInFailure);
            }

            var status = result.Outcome.Status;

            if (status != PlatformStatus.WrongSandbox && FailureMessages.TryFor(status, out var message))
            {
                return message;
            }

            FailureMessages.TryFor(PlatformStatus.Failed, out var failed);
            return failed;
        }

        /// <summary>
        /// A new list for the rows, in place of the rows that showed until now,
        /// with the notice of the last submission first.
        /// </summary>
        private MenuList NewRows()
        {
            var rows = MenuList.VerticalInPlace(
                _content ?? throw new InvalidOperationException("The screen has not been built."),
                this);
            _notice = rows.AddMessage(string.Empty, TextStyles.Body);
            ShowNotice();
            return rows;
        }

        /// <summary>
        /// Shows where the player's last score submission is, or hides the notice while the player has posted no score.
        /// </summary>
        private void ShowNotice()
        {
            if (_notice == null)
            {
                return;
            }

            var submission = _submissions.Last;
            var shown = submission.State != ScoreSubmissionState.None;
            _notice.text = shown
                ? Text.Words(TextId.LeaderboardLastSubmission, TextArgument.Text("submission", Text.Words(
                    WordsOf(submission.State),
                    TextArgument.Number("score", submission.Score),
                    TextArgument.Number("best", submission.Best))))
                : string.Empty;
            _notice.gameObject.SetActive(shown);
        }

        private static TextId WordsOf(ScoreSubmissionState state) => state switch
        {
            ScoreSubmissionState.Pending => TextId.LeaderboardSubmissionPending,
            ScoreSubmissionState.Submitted => TextId.LeaderboardSubmissionSubmitted,
            ScoreSubmissionState.NotHigher => TextId.LeaderboardSubmissionNotHigher,
            _ => TextId.LeaderboardSubmissionFailed,
        };

        private void ShowRows(MenuList rows)
        {
            _rows = rows;

            // Nothing happens while another screen covers this one, so the focus stays on that screen.
            FocusFirst();
        }
    }
}
