// One new binding of a control from the player's next press: it refuses a control in use elsewhere and can be canceled.
#nullable enable

using System;
using UnityEngine.InputSystem;

namespace NetRumble.Game.Input
{
    /// <summary>How a rebind stands.</summary>
    /// <remarks>Zero is not a state, so an unset value never reads as one.</remarks>
    public enum ControlRebindState : byte
    {
        /// <summary>The rebind waits for the player's next press.</summary>
        Waiting = 1,

        /// <summary>The control has its new binding.</summary>
        Changed,

        /// <summary>The pressed control is already used or reserved, so the old binding stays.</summary>
        Refused,

        /// <summary>The player canceled, or the rebind was disposed of first. The old binding stays.</summary>
        Canceled,
    }

    /// <summary>One new binding of a control from the player's next press.</summary>
    /// <remarks>
    /// <para>
    /// The rebind starts at once. Only a control of the rebind's device counts:
    /// a key or a mouse button for the keyboard and the mouse, a button, a trigger or a stick direction for a gamepad.
    /// The pointer's position, its movement and the mouse wheel never count.
    /// Escape cancels a rebind of the keyboard, and B a rebind of a gamepad, so neither can be bound.
    /// </para>
    /// <para>
    /// The Input System changes no binding of an action that is on, so the rebind turns the action off while it waits,
    /// and turns it on again at the end if it was on. The press that ends the rebind reaches no action. A new binding
    /// also goes to the action that follows the control, if any (<see cref="ControlRemapping"/>).
    /// </para>
    /// <para>Read <see cref="State"/> once a frame. Dispose of the rebind when it has ended, or to cancel it.</para>
    /// </remarks>
    public sealed class ControlRebind : IDisposable
    {
        private readonly ControlRemapping _remapping;
        private readonly InputAction _action;
        private readonly int _bindingIndex;
        private readonly bool _actionWasOn;
        private InputActionRebindingExtensions.RebindingOperation? _operation;

        internal ControlRebind(
            ControlRemapping remapping,
            RemappableControl control,
            ControlDevice device,
            InputAction action,
            int bindingIndex)
        {
            _remapping = remapping;
            Control = control;
            Device = device;
            _action = action;
            _bindingIndex = bindingIndex;
            _actionWasOn = action.enabled;

            if (_actionWasOn)
            {
                action.Disable();
            }

            var operation = action.PerformInteractiveRebinding(bindingIndex)
                .WithControlsExcluding("<Mouse>/scroll")
                .WithControlsExcluding("<Mouse>/position")
                .WithControlsExcluding("<Mouse>/delta")
                .OnApplyBinding(ApplyBinding)
                .OnComplete(
                    _ => End(
                        ReservedForOptions || TakenBy.HasValue
                            ? ControlRebindState.Refused
                            : ControlRebindState.Changed))
                .OnCancel(_ => End(ControlRebindState.Canceled));

            if (device == ControlDevice.Gamepad)
            {
                operation.WithControlsHavingToMatchPath("<Gamepad>").WithCancelingThrough("<Gamepad>/buttonEast");
            }
            else
            {
                operation.WithControlsHavingToMatchPath("<Keyboard>")
                    .WithControlsHavingToMatchPath("<Mouse>")
                    .WithCancelingThrough("<Keyboard>/escape");
            }

            State = ControlRebindState.Waiting;
            _operation = operation;
            operation.Start();
        }

        /// <summary>The control that the rebind changes.</summary>
        public RemappableControl Control { get; }

        /// <summary>The device whose binding the rebind changes.</summary>
        public ControlDevice Device { get; }

        /// <summary>How the rebind stands.</summary>
        public ControlRebindState State { get; private set; }

        /// <summary>The other control that uses the pressed control, after a refusal. Null otherwise.</summary>
        public RemappableControl? TakenBy { get; private set; }

        public bool ReservedForOptions { get; private set; }

        /// <summary>
        /// Cancels a rebind that still waits, and lets go of what it holds. A second call does nothing.
        /// </summary>
        public void Dispose()
        {
            var operation = _operation;

            if (operation is null)
            {
                return;
            }

            if (State == ControlRebindState.Waiting)
            {
                operation.Cancel();
            }

            // The cancel can end the rebind through its callback, which disposes of the operation itself.
            if (_operation is not null)
            {
                _operation = null;
                operation.Dispose();
                Finish(State == ControlRebindState.Waiting ? ControlRebindState.Canceled : State);
            }
        }

        private void ApplyBinding(InputActionRebindingExtensions.RebindingOperation operation, string path)
        {
            if (_remapping.IsOptionsControl(path))
            {
                ReservedForOptions = true;
                return;
            }

            if (_remapping.ControlUsing(path, Control, Device) is { } other)
            {
                TakenBy = other;
                return;
            }

            _action.ApplyBindingOverride(_bindingIndex, path);
            _remapping.FollowLink(Control);
        }

        private void End(ControlRebindState state)
        {
            var operation = _operation;
            _operation = null;
            operation?.Dispose();
            Finish(state);
        }

        private void Finish(ControlRebindState state)
        {
            State = state;

            if (_actionWasOn && !_action.enabled)
            {
                _action.Enable();
            }
        }
    }
}
