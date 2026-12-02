// The focusable part of a row with a value: left and right change the value, and Submit or a click presses the row.
// Ported from Godot NetRumble nr_spinner.gd and nr_slider.gd.
#nullable enable

using System;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NetRumble.Screens.Focus
{
    /// <summary>The focusable part of a <see cref="ValueRow"/>.</summary>
    /// <remarks>
    /// Left and right change the value, and up and down move the focus as on every row of the list.
    /// The keys and the stick repeat while held, as the UI module repeats a move. Each change runs through the
    /// row's screen (<see cref="Screen.RunStep"/>), which plays the scroll sound only when the value changed,
    /// and each press through <see cref="Screen.RunCommand"/>, so neither does anything when the screen is not on top.
    /// </remarks>
    internal sealed class ValueRowControl : Selectable, ISubmitHandler, IPointerClickHandler
    {
        private Screen? _owner;
        private Func<int, bool>? _step;
        private Action? _pressed;
        private Func<float, bool>? _setFraction;
        private Func<bool>? _runStep;
        private Func<bool>? _runFraction;
        private int _direction;
        private float _fraction;
        private bool _selectOnStep;

        internal bool CanTakeInput => _owner is { TakesInput: true } && IsActive() && IsInteractable();

        /// <summary>Changes the value by <paramref name="direction"/>, -1 or +1, as left or right does.</summary>
        public void Step(int direction)
        {
            if (_step is not null && _owner is { } owner && CanTakeInput)
            {
                _direction = direction;
                _selectOnStep = false;
                owner.RunStep(_runStep!);
            }
        }

        public override void OnMove(AxisEventData eventData)
        {
            if (!CanTakeInput)
            {
                eventData.Use();
                return;
            }

            if (_step is not null
                && (eventData.moveDir == MoveDirection.Left || eventData.moveDir == MoveDirection.Right))
            {
                Step(eventData.moveDir == MoveDirection.Left ? -1 : 1);
                eventData.Use();
                return;
            }

            base.OnMove(eventData);
        }

        public override void OnPointerDown(PointerEventData eventData)
        {
            if (CanTakeInput)
            {
                base.OnPointerDown(eventData);
            }
        }

        public void OnSubmit(BaseEventData eventData) => Press();

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
            {
                Press();
            }
        }

        /// <summary>
        /// A click on an arrow of the row: the row takes the focus, and the value changes by
        /// <paramref name="direction"/>. Both happen only while input may reach the screen.
        /// </summary>
        internal void StepByPointer(int direction)
        {
            if (_step is not null && _owner is { } owner && CanTakeInput)
            {
                _direction = direction;
                _selectOnStep = true;
                owner.RunStep(_runStep!);
            }
        }

        internal void SetByPointer(float fraction)
        {
            if (_setFraction is not null && _owner is { } owner && CanTakeInput)
            {
                _fraction = fraction;
                owner.RunStep(_runFraction!);
            }
        }

        /// <summary>
        /// Gives the control its screen and what it does. <paramref name="step"/> tells
        /// whether the value changed. Call it once, right after the control is made.
        /// </summary>
        internal void Configure(
            Screen owner,
            Func<int, bool>? step,
            Action? pressed,
            Func<float, bool>? setFraction = null)
        {
            if (_owner is not null)
            {
                throw new InvalidOperationException("The value row is already configured.");
            }

            if (owner is null)
            {
                throw new ArgumentNullException(nameof(owner));
            }

            Func<bool> runStep = ApplyStep;
            Func<bool> runFraction = ApplyFraction;
            _step = step;
            _pressed = pressed;
            _setFraction = setFraction;
            _runStep = runStep;
            _runFraction = runFraction;
            _owner = owner;
        }

        protected override void OnDestroy()
        {
            _owner = null;
            _step = null;
            _pressed = null;
            _setFraction = null;
            _runStep = null;
            _runFraction = null;
            base.OnDestroy();
        }

        private bool ApplyStep()
        {
            if (_selectOnStep)
            {
                Select();
            }

            return CanTakeInput && _step!(_direction);
        }

        private bool ApplyFraction()
        {
            Select();
            return CanTakeInput && _setFraction!(_fraction);
        }

        private void Press()
        {
            if (_pressed is { } pressed && _owner is { } owner && CanTakeInput)
            {
                owner.RunCommand(pressed);
            }
        }
    }
}
