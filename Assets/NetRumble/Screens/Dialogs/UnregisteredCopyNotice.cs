#nullable enable

using System;
using NetRumble.Platform;
using NetRumble.Platform.Social;

namespace NetRumble.Screens.Dialogs
{
    public sealed class UnregisteredCopyNotice
    {
        private readonly ScreenStack _stack;
        private readonly IPackageIdentity _packageIdentity;
        private SystemWindow _waiting;
        private UnregisteredCopyDialog? _shown;
        private bool _quitting;

        public UnregisteredCopyNotice(ScreenStack stack, IPackageIdentity packageIdentity)
        {
            _stack = stack ?? throw new ArgumentNullException(nameof(stack));
            _packageIdentity = packageIdentity ?? throw new ArgumentNullException(nameof(packageIdentity));
        }

        public event Action<SystemWindow>? Shown;

        public void Report(SystemWindow window, PlatformResult result)
        {
            if (window == default)
            {
                throw new ArgumentException("The report needs the system window that closed.", nameof(window));
            }

            if (_quitting || _waiting != default || IsShowing || !IsCausedByMissingIdentity(window, result))
            {
                return;
            }

            _waiting = window;
        }

        public void StopForQuit()
        {
            _quitting = true;
            _waiting = default;
        }

        public void Update()
        {
            if (_waiting == default)
            {
                return;
            }

            var dialog = new UnregisteredCopyDialog(_ => _shown = null);
            _stack.Push(dialog);
            var window = _waiting;
            _waiting = default;
            _shown = dialog;
            Shown?.Invoke(window);
        }

        private bool IsShowing => _shown is { } shown && _stack.Contains(shown);

        private bool IsCausedByMissingIdentity(SystemWindow window, PlatformResult result)
            => IsFailureOf(window, result) && _packageIdentity.State == PackageIdentityState.Missing;

        private static bool IsFailureOf(SystemWindow window, PlatformResult result)
            => result.Failed && (window == SystemWindow.InviteWindow || !result.WasCanceled);
    }
}
