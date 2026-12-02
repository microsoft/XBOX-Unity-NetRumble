#nullable enable

using System;
using NetRumble.Text;

namespace NetRumble.Screens.Dialogs
{
    internal sealed class UnregisteredCopyDialog : DialogScreen<DialogAnswer>
    {
        public UnregisteredCopyDialog(Action<DialogAnswer> closed)
            : base(closed)
        {
        }

        protected override string Title => Text.Words(TextId.UnregisteredCopyTitle);

        protected override string Message => Text.Words(TextId.UnregisteredCopyMessage);

        protected override bool ReportsFailure => true;

        protected override DialogAnswer BackAnswer => DialogAnswer.Accept;

        protected override (string Words, DialogAnswer Answer)[] Buttons
            => new[] { (Text.Words(TextId.Close), DialogAnswer.Accept) };
    }
}
