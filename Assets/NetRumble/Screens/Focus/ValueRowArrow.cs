// An arrow of a row with a value: a click changes the value and focuses the row, but the arrow never takes focus.
// Ported from Godot NetRumble nr_spinner.gd.
#nullable enable

using UnityEngine;
using UnityEngine.EventSystems;

namespace NetRumble.Screens.Focus
{
    /// <summary>
    /// An arrow of a <see cref="ValueRow"/>. A left click gives the row the focus
    /// and changes the value by one step, as the arrow key on its side does.
    /// </summary>
    /// <remarks>
    /// The arrow is not selectable, so the focus never stays on a part that the keyboard and the gamepad cannot leave.
    /// </remarks>
    [DisallowMultipleComponent]
    internal sealed class ValueRowArrow : MonoBehaviour, IPointerClickHandler
    {
        private ValueRowControl? _row;
        private int _direction;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && _row != null)
            {
                _row.StepByPointer(_direction);
            }
        }

        /// <summary>
        /// Gives the arrow its row and its direction, -1 or +1. Call it once, right after the arrow is made.
        /// </summary>
        internal void Configure(ValueRowControl row, int direction)
        {
            _row = row;
            _direction = direction;
        }
    }
}
