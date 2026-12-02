// The chat notices of a match: "Chat Unavailable" when the entry cannot open, "Message Not Sent" when a text failed.
// Ported from Godot NetRumble gameplay_screen.gd.
#nullable enable

using System;
using NetRumble.Core.Online;
using NetRumble.Screens.Dialogs;
using NetRumble.Text;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// A notice of the chat of a match, with OK: "Chat Unavailable" says why the chat
    /// entry cannot open, and "Message Not Sent" says why a typed text did not go.
    /// </summary>
    /// <remarks>
    /// The words come from the string table (<see cref="ChatTexts"/>), never from a service,
    /// and the message shows as it is, never as markup. "Message Not Sent" has the look of a failure,
    /// as Godot's error dialog does; "Chat Unavailable" has the look of a warning.
    /// </remarks>
    internal sealed class ChatNotice : DialogScreen<DialogAnswer>
    {
        private readonly TextId _title;
        private readonly Func<ScreenText, string> _message;
        private readonly bool _reportsFailure;

        private ChatNotice(TextId title, Func<ScreenText, string> message, bool reportsFailure)
            : base(_ => { })
        {
            _title = title;
            _message = message;
            _reportsFailure = reportsFailure;
        }

        protected override string Title => Text.Words(_title);

        protected override string Message => _message(Text);

        protected override bool ReportsFailure => _reportsFailure;

        protected override DialogAnswer BackAnswer => DialogAnswer.Accept;

        protected override (string Words, DialogAnswer Answer)[] Buttons
            => new[] { (Text.Words(TextId.Ok), DialogAnswer.Accept) };

        /// <summary>
        /// The notice when the chat entry cannot open: typed text is only for an online match. Practice has no chat.
        /// </summary>
        public static ChatNotice OnlyInMatch()
            => new ChatNotice(
                TextId.ChatUnavailableTitle,
                text => text.Words(TextId.ChatOnlyInMatch),
                reportsFailure: false);

        /// <summary>
        /// The notice when the chat entry of an online match cannot open, with the words of <paramref name="refusal"/>.
        /// </summary>
        public static ChatNotice Unavailable(ChatSendEnd refusal)
            => new ChatNotice(TextId.ChatUnavailableTitle, text => WordsOf(text, refusal), reportsFailure: false);

        /// <summary>The notice when a typed text did not go, with the words of <paramref name="end"/>.</summary>
        public static ChatNotice NotSent(ChatSendEnd end)
            => new ChatNotice(TextId.MessageNotSent, text => WordsOf(text, end), reportsFailure: true);

        /// <summary>True for "Message Not Sent", and false for "Chat Unavailable".</summary>
        internal bool IsNotSent => _title == TextId.MessageNotSent;

        // An end with no words of its own gets the general words of a chat that is not there.
        private static string WordsOf(ScreenText text, ChatSendEnd end)
            => text.TryWords(end, out var words) ? words : text.Words(TextId.ChatUnavailable);
    }
}
