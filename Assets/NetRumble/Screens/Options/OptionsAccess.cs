#nullable enable

using System;
using UnityEngine;

namespace NetRumble.Screens.Options
{
    public sealed class OptionsAccess : IDisposable
    {
        private ScreenStack? _stack;
        private PlayerOptions? _options;
        private readonly Action _open;
        private readonly Action _close;
        private int _readOnFrame = -1;

        public OptionsAccess(ScreenStack stack, PlayerOptions options)
        {
            if (stack is null)
            {
                throw new ArgumentNullException(nameof(stack));
            }

            if (options is null)
            {
                throw new ArgumentNullException(nameof(options));
            }

            _stack = stack;
            _options = options;
            _open = Push;
            _close = Remove;
        }

        public bool CanOpen => _options is { CanChange: true }
            && _stack?.TopScreen is { CanOpenOptions: true } top
            && _stack.Find<OptionsScreen>() is null
            && top.TakesInput;

        public void Update()
        {
            var options = _options ?? throw new ObjectDisposedException(nameof(OptionsAccess));

            if (_readOnFrame == Time.frameCount)
            {
                return;
            }

            _readOnFrame = Time.frameCount;
            var pressed = options.OptionsKey.WasPressedThisFrame();

            if (!pressed || !options.CanChange)
            {
                return;
            }

            if (_stack!.TopScreen is OptionsScreen popup)
            {
                popup.RunCommand(_close);
            }
            else
            {
                Open();
            }
        }

        public void Open()
        {
            ThrowIfDisposed();

            if (CanOpen)
            {
                _stack!.TopScreen!.RunCommand(_open);
            }
        }

        public void Close()
        {
            ThrowIfDisposed();

            if (_stack!.Find<OptionsScreen>() is { } popup)
            {
                _stack.CloseFrom(popup);
            }
        }

        public void Dispose()
        {
            _stack = null;
            _options = null;
        }

        private void Push() => _stack!.Push(new OptionsScreen(_options!));

        private void Remove() => _stack!.Remove(_stack.TopScreen!);

        private void ThrowIfDisposed()
        {
            if (_stack is null)
            {
                throw new ObjectDisposedException(nameof(OptionsAccess));
            }
        }
    }
}
