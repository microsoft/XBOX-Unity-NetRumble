// The pointer selects the control that it moves onto, so the pointer and the gamepad share one selection.
// Ported from Godot NetRumble nr_button.gd.
#nullable enable

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace NetRumble.Screens.Focus
{
    /// <summary>Selects its control when the pointer moves onto it.</summary>
    /// <remarks>
    /// <para>
    /// The pointer and the gamepad share one selection, so the focus mark is always on the
    /// control that Submit presses. A control that takes no input does not take the selection.
    /// </para>
    /// <para>
    /// The hover goes through the control's screen, like a press. In a frame that changed the
    /// stack, a pointer that only rests over a control does not take the focus that the stack
    /// gives back, for example to the button that opened a dialog.
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    internal sealed class SelectOnHover : MonoBehaviour, IPointerEnterHandler
    {
        private Selectable? _control;
        private Screen? _owner;

        /// <summary>
        /// Makes the pointer select <paramref name="control"/>, a control of <paramref name="owner"/>.
        /// </summary>
        public static void Attach(Selectable control, Screen owner)
        {
            var hover = control.gameObject.AddComponent<SelectOnHover>();
            hover._control = control;
            hover._owner = owner;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_owner != null && _owner.TakesInput && _control != null && _control.IsInteractable()
                && !CameFromStillMouse(eventData))
            {
                eventData.selectedObject = gameObject;
            }
        }

        private static bool CameFromStillMouse(PointerEventData eventData) =>
            eventData is ExtendedPointerEventData { device: Mouse mouse } && mouse.delta.ReadValue() == Vector2.zero;
    }
}
