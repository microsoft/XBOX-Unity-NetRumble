// One row of a menu list that the focus can move onto: a button, or a row with a value.
#nullable enable

using UnityEngine.UI;

namespace NetRumble.Screens.Focus
{
    /// <summary>
    /// One row of a <see cref="MenuList"/> that the focus can move onto, such as a button or a row with a value.
    /// </summary>
    internal interface IMenuListRow
    {
        /// <summary>The control of the row, for the focus.</summary>
        Selectable Control { get; }

        /// <summary>True when the row shows and is turned on, so the focus can move onto it.</summary>
        bool TakesPart { get; }

        /// <summary>Up goes to <paramref name="previous"/>, and down to <paramref name="next"/>.</summary>
        void LinkVertically(Selectable previous, Selectable next);

        /// <summary>
        /// Left goes to <paramref name="previous"/>, and right to <paramref name="next"/>.
        /// Up goes to <paramref name="above"/> when it is not null,
        /// such as the field of a text entry over the buttons of its popup.
        /// </summary>
        void LinkHorizontally(Selectable previous, Selectable next, Selectable? above);

        /// <summary>The focus moves to no other row from this row.</summary>
        void Unlink();
    }
}
