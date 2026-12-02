// A list of menu rows that the focus moves through in order, from the last row back to the first.
// Ported from Godot NetRumble nr_menu_list.gd and dialog_box.tscn.
#nullable enable

using System;
using System.Collections.Generic;
using NetRumble.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Focus
{
    /// <summary>
    /// A list of rows that the focus moves through in order: buttons, and rows with a value.
    /// Past the last row the focus goes back to the first, and before the first row it goes to the last.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The list links its rows with explicit navigation, so the path of a keyboard or a gamepad
    /// does not depend on where the rows are on the screen. Only rows that show and are turned
    /// on take part. A row changes only through its own methods, and each change links the list
    /// again at once, so the focus never moves onto a hidden or turned-off row.
    /// </para>
    /// <para>
    /// A vertical list stacks its rows, and up and down move the focus. A horizontal list, such
    /// as the buttons of a dialog, puts its rows side by side, and left and right move the focus.
    /// </para>
    /// <para>
    /// The list belongs to one screen. A press of a row and the pointer's hover over a row go
    /// through that screen, so they act only while input may reach it.
    /// </para>
    /// <para>
    /// Each row has a fixed name for the outcome line of the focus (<see cref="FocusName"/>): the key of its words in
    /// the string table when the list takes the key, or else its place in the list, such as row 3. Never its words.
    /// </para>
    /// </remarks>
    internal sealed class MenuList
    {
        /// <summary>The height of a row, in design pixels.</summary>
        public const float RowHeight = 54f;

        /// <summary>
        /// The distance from the top of one row of a vertical list
        /// to the top of the next, with the usual gap between them.
        /// </summary>
        public const float RowPitch = RowHeight + VerticalGap;

        private const float VerticalGap = 5f;
        private const float HorizontalGap = 20f;

        private readonly RectTransform _area;
        private readonly Screen _owner;
        private readonly Axis _axis;
        private readonly List<IMenuListRow> _rows = new List<IMenuListRow>();

        // Filled and emptied in each link pass.
        private readonly List<IMenuListRow> _linked = new List<IMenuListRow>();

        // The control above a horizontal list, such as the field of a text entry over the buttons of its popup.
        private Selectable? _above;

        private readonly bool _bareRows;

        private MenuList(RectTransform area, Screen owner, Axis axis, bool bareRows = false)
        {
            _area = area;
            _owner = owner;
            _axis = axis;
            _bareRows = bareRows;
        }

        private enum Axis
        {
            Vertical,
            Horizontal,
        }

        /// <summary>The control of the first row that can take the focus, or null when no row can.</summary>
        public Selectable? FirstFocus
        {
            get
            {
                foreach (var row in _rows)
                {
                    if (row.TakesPart)
                    {
                        return row.Control;
                    }
                }

                return null;
            }
        }

        /// <summary>
        /// A new list of <paramref name="owner"/> under <paramref name="parent"/>
        /// that stacks its rows at the full width of the list.
        /// </summary>
        public static MenuList Vertical(RectTransform parent, Screen owner) => Vertical(parent, owner, VerticalGap);

        /// <summary>
        /// A new list of <paramref name="owner"/> under <paramref name="parent"/> that stacks its rows
        /// at the full width of the list, with <paramref name="rowGap"/> design pixels between two rows.
        /// </summary>
        public static MenuList Vertical(RectTransform parent, Screen owner, float rowGap)
            => new MenuList(StackedArea(parent, rowGap), owner, Axis.Vertical);

        /// <summary>
        /// A new vertical list whose buttons are bare words (<see cref="MenuRow.CreateBare"/>),
        /// with <paramref name="rowGap"/> design pixels between two rows:
        /// MonoGame's lists with BoxedRows false (MenuList.cs:61-62).
        /// </summary>
        public static MenuList VerticalBare(RectTransform parent, Screen owner, float rowGap)
            => new MenuList(StackedArea(parent, rowGap), owner, Axis.Vertical, bareRows: true);

        private static RectTransform StackedArea(RectTransform parent, float rowGap)
        {
            if (!(rowGap >= 0f))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(rowGap),
                    rowGap,
                    "The gap between two rows cannot be negative.");
            }

            var area = ScreenShapes.Area(parent, "Menu List");
            var layout = area.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = rowGap;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return area;
        }

        /// <summary>
        /// A new list of <paramref name="owner"/> under <paramref name="parent"/> that stacks its rows at the
        /// full width of the list, in place of everything that <paramref name="parent"/> showed until now.
        /// A screen that shows new rows after each answer of a service uses it.
        /// </summary>
        public static MenuList VerticalInPlace(RectTransform parent, Screen owner)
        {
            if (parent == null)
            {
                throw new ArgumentNullException(nameof(parent));
            }

            // The old rows leave the layout at once, and Unity destroys them at the end of the frame.
            for (var i = parent.childCount - 1; i >= 0; i--)
            {
                var old = parent.GetChild(i).gameObject;
                old.SetActive(false);
                UnityEngine.Object.Destroy(old);
            }

            return Vertical(parent, owner);
        }

        /// <summary>
        /// A new list of <paramref name="owner"/> under <paramref name="parent"/>
        /// that puts its rows side by side, in the middle of the list.
        /// </summary>
        public static MenuList Horizontal(RectTransform parent, Screen owner)
        {
            var area = ScreenShapes.Area(parent, "Button Row");
            var layout = area.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = HorizontalGap;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;
            return new MenuList(area, owner, Axis.Horizontal);
        }

        /// <summary>
        /// Adds a button with the words of <paramref name="words"/> at the end of the list, named by that key.
        /// </summary>
        /// <param name="pressed">What the button does when the player
        /// presses it while input may reach the screen.</param>
        public MenuRow AddButton(TextId words, Action pressed)
            => AddButton(_owner.Text.Words(words), FocusName.Of(words), pressed);

        /// <summary>Adds a button at the end of the list, named by its place in the list.</summary>
        /// <param name="pressed">What the button does when the player
        /// presses it while input may reach the screen.</param>
        public MenuRow AddButton(string words, Action pressed) => AddButton(words, NextRow(), pressed);

        /// <summary>Adds a button at the end of the list, with the fixed name <paramref name="name"/>.</summary>
        /// <param name="pressed">What the button does when the player
        /// presses it while input may reach the screen.</param>
        public MenuRow AddButton(string words, FocusName name, Action pressed)
        {
            var row = _bareRows
                ? MenuRow.CreateBare(this, _area, _owner, words, name, pressed)
                : MenuRow.Create(this, _area, _owner, words, name, pressed);
            _rows.Add(row);
            Relink();
            return row;
        }

        /// <summary>
        /// Adds a button whose words hold a player's name at the
        /// end of the list (<see cref="MenuRow.CreateForPlayer"/>).
        /// </summary>
        /// <param name="pressed">What the button does when the player
        /// presses it while input may reach the screen.</param>
        public MenuRow AddPlayerButton(string words, Action pressed)
        {
            var row = MenuRow.CreateForPlayer(this, _area, _owner, words, NextRow(), pressed);
            _rows.Add(row);
            Relink();
            return row;
        }

        /// <summary>
        /// Adds an entry at the end of the list, such as a match of the match history: a button that does nothing,
        /// whose words show as they are, so that they can hold a player's name or the text of a save.
        /// </summary>
        public MenuRow AddEntry(string words)
        {
            var row = MenuRow.CreateEntry(this, _area, _owner, words, NextRow());
            _rows.Add(row);
            Relink();
            return row;
        }

        /// <summary>
        /// Adds an entry of two lines at the end of the list (<see cref="MenuRow.CreateTwoLineEntry"/>):
        /// a button that does nothing, with <paramref name="first"/> over <paramref name="second"/>, shown as they are.
        /// </summary>
        public MenuRow AddTwoLineEntry(string first, string second)
        {
            var row = MenuRow.CreateTwoLineEntry(this, _area, _owner, first, second, NextRow());
            _rows.Add(row);
            Relink();
            return row;
        }

        /// <summary>
        /// Adds a row with a value at the end of the list: the name of a setting on the left, with the words of
        /// <paramref name="name"/>, and its value on the right. The row is named by that key.
        /// </summary>
        /// <param name="step">
        /// What left and right do, with -1 or +1, while input may reach the screen.
        /// Null for a row that left and right do not change; it then has no arrows.
        /// </param>
        /// <param name="pressed">What Submit and a click on the row do, or null when they do nothing.</param>
        public ValueRow AddValue(TextId name, Action<int>? step, Action? pressed)
            => AddValue(_owner.Text.Words(name), FocusName.Of(name), step, pressed);

        /// <summary>
        /// Adds a row with a value at the end of the list: the name of a setting on the left,
        /// and its value on the right. The row is named by its place in the list.
        /// </summary>
        /// <param name="step">
        /// What left and right do, with -1 or +1, while input may reach the screen.
        /// Null for a row that left and right do not change; it then has no arrows.
        /// </param>
        /// <param name="pressed">What Submit and a click on the row do, or null when they do nothing.</param>
        public ValueRow AddValue(string name, Action<int>? step, Action? pressed)
            => AddValue(name, NextRow(), step, pressed);

        public ValueRow AddSlider(TextId name, Action<int> step, Action<float> setFraction)
        {
            var row =
                ValueRow.CreateSlider(_area, _owner, _owner.Text.Words(name), FocusName.Of(name), step, setFraction);
            _rows.Add(row);
            Relink();
            return row;
        }

        /// <summary>
        /// Adds the heading of the rows under it, on the left. The focus never moves onto it.
        /// </summary>
        public TextMeshProUGUI AddHeader(string words)
        {
            var header = _owner.Text.Label(_area, "Header", words, TextStyles.SectionHeader);
            // MonoGame NetRumble UI/Widgets/MenuList.cs:130-134.
            header.color = ScreenColours.Neutral;
            header.alignment = TextAlignmentOptions.MidlineLeft;
            header.textWrappingMode = TextWrappingModes.NoWrap;

            var size = header.gameObject.AddComponent<LayoutElement>();
            size.minHeight = RowHeight;
            size.preferredHeight = RowHeight;
            return header;
        }

        /// <summary>
        /// Adds a line of words at the end of the list, such as a note about the rows. The focus never
        /// moves onto it. It has the height of a row also when it is empty, so new words never move
        /// the rows.
        /// </summary>
        public TextMeshProUGUI AddNote(string words, TextStyle style)
        {
            var note = _owner.Text.Label(_area, "Note", words, style);

            // MonoGame NetRumble UI/Widgets/MenuList.cs:138-142.
            note.color = ScreenColours.DisabledText;
            note.textWrappingMode = TextWrappingModes.NoWrap;

            var size = note.gameObject.AddComponent<LayoutElement>();
            size.minHeight = RowHeight;
            size.preferredHeight = RowHeight;
            return note;
        }

        /// <summary>
        /// Adds a message at the end of the list, such as why a read failed: words that wrap to the width of the list,
        /// as tall as their lines, and at least as tall as a row. The focus never moves onto it.
        /// </summary>
        public TextMeshProUGUI AddMessage(string words, TextStyle style)
        {
            var message = _owner.Text.Label(_area, "Message", words, style);
            message.gameObject.AddComponent<LayoutElement>().minHeight = RowHeight;
            return message;
        }

        /// <summary>
        /// Links each row of a horizontal list up to <paramref name="above"/>, such as the field of a text
        /// entry over the buttons of its popup, from now on. Null means that up moves the focus nowhere.
        /// </summary>
        /// <exception cref="InvalidOperationException">The list is vertical:
        /// up and down move along its own rows.</exception>
        public void LinkAbove(Selectable? above)
        {
            if (_axis != Axis.Horizontal)
            {
                throw new InvalidOperationException("Only a horizontal list links up to a control above it.");
            }

            _above = above;
            Relink();
        }

        /// <summary>The name of the next row by its place in the list, from 1.</summary>
        private FocusName NextRow() => FocusName.At("row", _rows.Count + 1);

        private ValueRow AddValue(string name, FocusName focusName, Action<int>? step, Action? pressed)
        {
            var row = ValueRow.Create(_area, _owner, name, focusName, step, pressed);
            _rows.Add(row);
            Relink();
            return row;
        }

        /// <summary>
        /// Links each row that takes part to the rows before and after it, and the last row to
        /// the first. A row that does not take part gets no links, and no row links to it.
        /// </summary>
        public void Relink()
        {
            foreach (var row in _rows)
            {
                if (row.TakesPart)
                {
                    _linked.Add(row);
                }
                else
                {
                    row.Unlink();
                }
            }

            var count = _linked.Count;

            for (var i = 0; i < count; i++)
            {
                var previous = _linked[(i + count - 1) % count].Control;
                var next = _linked[(i + 1) % count].Control;

                if (_axis == Axis.Vertical)
                {
                    _linked[i].LinkVertically(previous, next);
                }
                else
                {
                    _linked[i].LinkHorizontally(previous, next, _above);
                }
            }

            _linked.Clear();
        }
    }
}
