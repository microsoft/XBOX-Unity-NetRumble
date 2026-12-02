// Holds the fixed name of a control on its object, for the outcome line of the focus.
#nullable enable

using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Focus
{
    /// <summary>The fixed name of the control on the same object, for the outcome line of the focus.</summary>
    /// <remarks>
    /// The code that makes a control that can take the focus gives it its name once, when it makes it.
    /// </remarks>
    internal sealed class FocusNameTag : MonoBehaviour
    {
        private FocusName _name;

        /// <summary>Gives <paramref name="control"/> its fixed name.</summary>
        public static void Attach(Selectable control, FocusName name)
        {
            var tag = control.gameObject.AddComponent<FocusNameTag>();
            tag._name = name;
        }

        /// <summary>
        /// The fixed name of the selected object: no name when nothing is selected,
        /// and <see cref="FocusName.Unnamed"/> for an object whose code gave it none.
        /// </summary>
        public static FocusName Of(GameObject? selected)
        {
            if (selected == null)
            {
                return default;
            }

            var tag = selected.GetComponent<FocusNameTag>();
            return tag != null ? tag._name : FocusName.Unnamed;
        }
    }
}
