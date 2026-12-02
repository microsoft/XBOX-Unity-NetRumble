// The words of a send of typed text that did not go: the chat entry shows them, and it keeps the player's text.
// Ported from Godot NetRumble net_manager.gd, chat_service.gd,
// moderation_service.gd and platform_session.gd.
#nullable enable

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using NetRumble.Core.Online;

namespace NetRumble.Text
{
    /// <summary>The words of a send of typed text that did not go.</summary>
    /// <remarks>
    /// <para>
    /// The chat entry shows the words and keeps the player's text, so that the player can change the
    /// text and send it again. A send that went, a refusal while another send runs, and a send that a
    /// suspend, a sign-out, a quit or a change of account ended have no words. When the communications
    /// privilege stopped chat, the words of the denial, or of a check that failed, say why.
    /// </para>
    /// <para>
    /// The switch has an arm for each status and no default arm, so a status without words shows as
    /// warning CS8509 in the build report.
    /// </para>
    /// </remarks>
    public static class ChatTexts
    {
        /// <summary>Gets the words of a send that did not go. False for an end that has no words.</summary>
        /// <param name="end">The end of a send, or the refusal to start one.</param>
        /// <param name="culture">The culture that writes the numbers of the words.</param>
        /// <param name="words">The words, when the method returns true.</param>
        public static bool TryFormat(ChatSendEnd end, CultureInfo culture, [NotNullWhen(true)] out string? words)
        {
            var found = EndText(end);
            if (!found.HasValue)
            {
                words = null;
                return false;
            }

            // Only the words of a wrong length have a placeholder. The others ignore the value.
            words = TextFormatter.Format(found.Value, culture, TextArgument.Number("count", MatchChat.MaxTextLength));
            return true;
        }

#pragma warning disable CS8524 // A value outside the enumeration has no words. A missing entry still shows as CS8509.
        private static TextId? EndText(ChatSendEnd end) => end.Status switch
        {
            ChatSendStatus.Sent => null,
            ChatSendStatus.TextLength => TextId.ChatTextLength,
            ChatSendStatus.NotInMatch => TextId.ChatOnlyInMatch,
            ChatSendStatus.ChatStopped => PrivilegeTexts.RefusalText(end.Restriction) ?? TextId.ChatNotAllowed,
            ChatSendStatus.ChatUnavailable => TextId.ChatUnavailable,
            ChatSendStatus.Busy => null,
            ChatSendStatus.NoRecipient => TextId.ChatNoRecipient,
            ChatSendStatus.Refused => TextId.ChatTextRefused,
            ChatSendStatus.NotChecked => TextId.ChatTextNotChecked,
            ChatSendStatus.ChatChanged => TextId.ChatChanged,
            ChatSendStatus.MatchEnded => TextId.ChatMatchEnded,
            ChatSendStatus.TimedOut => TextId.ChatTextNotChecked,
            ChatSendStatus.Failed => TextId.ChatSendFailed,
            ChatSendStatus.Retired => null,
        };
#pragma warning restore CS8524
    }
}
