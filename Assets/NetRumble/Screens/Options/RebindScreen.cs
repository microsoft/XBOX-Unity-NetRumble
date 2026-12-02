// The popup while a control waits for its new binding: it starts the rebind, waits for a press, then keeps or refuses.
#nullable enable

using System;
using NetRumble.Game.Input;
using NetRumble.Screens.Dialogs;
using NetRumble.Text;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Options
{
    /// <summary>The popup while a control of the options waits for its new binding.</summary>
    /// <remarks>
    /// <para>
    /// The popup starts the rebind when it shows, and it says which press it waits for and how to cancel.
    /// It has no button, so the next key, mouse button or gamepad control of the device
    /// becomes the new binding, and it presses nothing. Escape cancels a rebind of
    /// the keyboard and the mouse, and B a rebind of a gamepad. Back cancels either.
    /// </para>
    /// <para>
    /// A new binding that another control of the same map and device uses is refused:
    /// the old binding stays, and a notice names the other control.
    /// A kept binding goes into the player's settings, which the options save when the player leaves them.
    /// The popup takes the pointer, so a click that becomes the new binding reaches no row under it.
    /// </para>
    /// </remarks>
    internal sealed class RebindScreen : Screen
    {
        private readonly PlayerOptions _options;
        private readonly RemappableControl _control;
        private readonly ControlDevice _device;
        private readonly Action _ended;
        private ControlRebind? _rebind;
        private bool _hasEnded;

        /// <param name="options">The options, whose control changes.</param>
        /// <param name="control">The control that gets a new binding.</param>
        /// <param name="device">The device of the new binding. The control has a binding there.</param>
        /// <param name="ended">Runs when the popup has closed, so the options show the bindings again.</param>
        public RebindScreen(PlayerOptions options, RemappableControl control, ControlDevice device, Action ended)
        {
            _options = options ?? throw new ArgumentNullException(nameof(options));
            _control = control;
            _device = device;
            _ended = ended ?? throw new ArgumentNullException(nameof(ended));
        }

        public override bool IsPopup => true;

        public override bool CanOpenOptions => false;

        protected override Selectable? FirstFocus => null;

        protected override void Build(RectTransform root)
        {
            // Clear, but it takes the pointer, so neither a click nor the hover reaches the rows under the popup.
            ScreenShapes.Area(root, "Pointer Block").gameObject.AddComponent<Image>().color = Color.clear;

            var prompt = _device == ControlDevice.Gamepad ? TextId.RebindGamepadPrompt : TextId.RebindKeyboardPrompt;
            DialogPanel.Build(
                root,
                Text,
                Text.Words(TextId.RebindTitle),
                Text.Words(prompt, TextArgument.Text("control", Text.Words(OptionsRows.NameOf(_control)))));

            _rebind = _options.Remapping.Rebind(_control, _device);
        }

        protected override void OnFrame(float deltaSeconds)
        {
            if (!(_rebind is { } rebind))
            {
                return;
            }

            switch (rebind.State)
            {
                case ControlRebindState.Changed:
                    End();
                    break;

                case ControlRebindState.Refused when rebind.TakenBy is { } other:
                    End();
                    Stack.Push(new DialogBox(TakenWords(other), _ => { }));
                    break;

                case ControlRebindState.Refused when rebind.ReservedForOptions:
                    End();
                    Stack.Push(new DialogBox(RefusedWords(Text.Words(TextId.RebindReservedForOptions)), _ => { }));
                    break;

                case ControlRebindState.Refused:
                case ControlRebindState.Canceled:
                    End();
                    break;
            }
        }

        protected override void OnBack() => End();

        protected override void OnClosed()
        {
            var rebind = _rebind;
            _rebind = null;

            try
            {
                if (rebind is { State: ControlRebindState.Changed })
                {
                    _options.KeepControls();
                }
            }
            finally
            {
                rebind?.Dispose();
            }
        }

        private DialogWords TakenWords(RemappableControl other)
            => RefusedWords(
                Text.Words(TextId.RebindTaken, TextArgument.Text("control", Text.Words(OptionsRows.NameOf(other)))));

        private DialogWords RefusedWords(string message)
            => new DialogWords(
                Text.Words(TextId.RebindTitle),
                message,
                Text.Words(TextId.Ok));

        private void End()
        {
            if (_hasEnded)
            {
                return;
            }

            _hasEnded = true;
            Close();
            _ended();
        }
    }
}
