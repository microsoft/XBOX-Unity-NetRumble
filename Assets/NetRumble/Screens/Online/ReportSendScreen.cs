// A report of another player in progress: "Sending report…" with Cancel, then whether the platform took it, with Close.
// Ported from Godot NetRumble nr_player_actions.gd.
#nullable enable

using System;
using NetRumble.Core;
using NetRumble.Platform;
using NetRumble.Platform.Social;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Focus;
using NetRumble.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// A report of another player while it goes: a popup that starts the report when it opens, says "Sending report…",
    /// and then says whether the platform took the report. Cancel closes it while the report goes, and Close after it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// As in Godot, a report goes once: the popup offers no second report, and its close returns to the lobby.
    /// A report goes on when the popup closes first, and its end then shows nowhere.
    /// The reports own the deadline of a report, so the popup has none.
    /// The popup shows the words of the end in its own frame, never inside a call of the reports.
    /// </para>
    /// <para>
    /// When no report can go to the platform, the popup opens the profile card of the player instead, which has the
    /// platform's own report, and closes. The title holds the player's name, which shows as it is, never as markup.
    /// </para>
    /// </remarks>
    internal sealed class ReportSendScreen : Screen
    {
        private readonly SessionProfiles _profiles;
        private readonly PlayerState _player;
        private readonly ReportReason _reason;
        private readonly string _title;
        private TextMeshProUGUI? _status;
        private MenuList? _rows;
        private MenuRow? _cancel;
        private MenuRow? _close;
        private RequestId _report;
        private PlatformResult? _end;

        /// <param name="profiles">The profile cards and the reports of the session's other players.</param>
        /// <param name="player">The player whom the report names.</param>
        /// <param name="reason">The reason that the player picked.</param>
        /// <param name="title">The title, with the name of the player whom the report names.</param>
        public ReportSendScreen(SessionProfiles profiles, PlayerState player, ReportReason reason, string title)
        {
            _profiles = profiles ?? throw new ArgumentNullException(nameof(profiles));
            _player = player ?? throw new ArgumentNullException(nameof(player));
            _reason = reason;
            _title = title ?? throw new ArgumentNullException(nameof(title));
        }

        public override bool IsPopup => true;

        protected override Selectable? FirstFocus => _rows?.FirstFocus;

        protected override void Build(RectTransform root)
        {
            var body = DialogPanel.BuildEmptyForName(root, Text, _title);
            _status = Text.Label(body, "Status", Text.Words(TextId.SendingReport), TextStyles.Body);
            var rows = MenuList.Vertical(body, this);
            _cancel = rows.AddButton(TextId.Cancel, Close);
            _close = rows.AddButton(TextId.Close, Close);
            _close.Hide();
            _rows = rows;

            // The popup listens before the report starts, so it also takes an end that comes in the next update.
            _profiles.ReportEnded += OnReportEnded;
            _report = _profiles.Report(_player, _reason);

            // The player left, or has no confirmed Xbox ID any more, so no report went.
            if (_report.IsNone)
            {
                _end = PlatformResult.Fail(PlatformStatus.Failed);
            }
        }

        protected override void OnFrame(float deltaSeconds)
        {
            if (_end is not { } end)
            {
                return;
            }

            _end = null;

            if (end.Status == PlatformStatus.Unavailable && !_profiles.ReportsGoToPlatform)
            {
                _profiles.ShowProfile(_player);
                Close();
                return;
            }

            ShowEnd(end.Succeeded ? TextId.ReportSent : TextId.ReportNotSent);
        }

        protected override void OnClosed() => _profiles.ReportEnded -= OnReportEnded;

        // A report goes once, so the end leaves only Close.
        private void ShowEnd(TextId words)
        {
            if (_status == null || _cancel is null || _close is null)
            {
                return;
            }

            _status.text = Text.Words(words);
            _close.Show();
            _cancel.Hide();
            FocusFirst();
        }

        // The end of this popup's report. The popup acts on it in its next frame.
        private void OnReportEnded(RequestId request, PlatformResult result)
        {
            if (!_report.IsNone && request == _report)
            {
                _end = result;
            }
        }
    }
}
