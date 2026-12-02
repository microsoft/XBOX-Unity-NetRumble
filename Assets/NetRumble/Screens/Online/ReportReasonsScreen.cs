// The reasons of a report of another player: a popup with the four reasons and Cancel. A reason starts the report.
// Ported from Godot NetRumble nr_player_actions.gd and moderation_service.gd.
#nullable enable

using System;
using NetRumble.Platform.Social;
using NetRumble.Screens.Dialogs;
using NetRumble.Screens.Focus;
using NetRumble.Text;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// The reasons of a report of another player: a popup over the player's actions, with the four reasons and Cancel.
    /// A reason starts the report. Cancel and Back return to the player's actions, as in Godot.
    /// </summary>
    /// <remarks>
    /// The reasons are kinds of feedback that XBOX services know, in Godot's order, so the service takes each of them.
    /// The title holds the player's name, which shows as it is, never as markup.
    /// </remarks>
    internal sealed class ReportReasonsScreen : Screen
    {
        private readonly string _title;
        private readonly Action<ReportReason> _picked;
        private MenuList? _rows;

        /// <param name="title">The title, with the name of the player whom the report names.</param>
        /// <param name="picked">What the player's actions do with the picked reason: they start the report.</param>
        public ReportReasonsScreen(string title, Action<ReportReason> picked)
        {
            _title = title ?? throw new ArgumentNullException(nameof(title));
            _picked = picked ?? throw new ArgumentNullException(nameof(picked));
        }

        public override bool IsPopup => true;

        protected override Selectable? FirstFocus => _rows?.FirstFocus;

        protected override void Build(RectTransform root)
        {
            var body = DialogPanel.BuildEmptyForName(root, Text, _title);
            var rows = MenuList.Vertical(body, this);
            AddReason(rows, ReportReason.AbusiveVoice, TextId.ReportReasonAbusiveVoice);
            AddReason(rows, ReportReason.InappropriateMessages, TextId.ReportReasonInappropriateMessages);
            AddReason(rows, ReportReason.UnsportingBehavior, TextId.ReportReasonUnsportingBehavior);
            AddReason(rows, ReportReason.Cheating, TextId.ReportReasonCheating);
            rows.AddButton(TextId.Cancel, Close);
            _rows = rows;
        }

        private void AddReason(MenuList rows, ReportReason reason, TextId words)
            => rows.AddButton(words, () => _picked(reason));
    }
}
