// One button of a menu list: its words, its look, and whether it shows and takes input.
// Ported from Godot NetRumble nr_button.gd, netrumble.tres and dialog_box.tscn.
#nullable enable

using System;
using NetRumble.Platform.Social;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Focus
{
    /// <summary>One button of a <see cref="MenuList"/>.</summary>
    /// <remarks>
    /// <para>
    /// The pointer gives the button the focus when it moves onto it, so the pointer and the
    /// gamepad share one selection, and the focus mark shows on the button that Submit presses.
    /// </para>
    /// <para>
    /// A press runs through the button's screen (<see cref="Screen.RunCommand"/>), so it does
    /// nothing when the screen is not on top, or when the stack has changed in this frame.
    /// </para>
    /// <para>
    /// The button shows, hides, turns on and turns off only through its own methods, so its list
    /// links its rows again after each change.
    /// </para>
    /// </remarks>
    internal sealed class MenuRow : IMenuListRow
    {
        /// <summary>The narrowest button, in design pixels.</summary>
        private const float MinimumWidth = 180f;

        /// <summary>The space between the words and each side of the button.</summary>
        private const float SidePadding = 12f;

        private readonly MenuList _list;
        private readonly Button _button;
        private readonly TextMeshProUGUI _label;
        private readonly FocusMark _mark;
        private bool _shown = true;
        private bool _enabled = true;

        private MenuRow(MenuList list, Button button, TextMeshProUGUI label, FocusMark mark)
        {
            _list = list;
            _button = button;
            _label = label;
            _mark = mark;
        }

        /// <summary>The control of the row, for the focus.</summary>
        public Selectable Control => _button;

        /// <summary>True when the row shows and is turned on, so the focus can move onto it.</summary>
        public bool TakesPart => _shown && _enabled;

        /// <summary>
        /// Makes a button of <paramref name="owner"/> under <paramref name="parent"/>, the area of its list.
        /// </summary>
        /// <param name="name">The fixed name of the button for the outcome line of the focus.</param>
        public static MenuRow Create(
            MenuList list,
            RectTransform parent,
            Screen owner,
            string words,
            FocusName name,
            Action pressed)
            => Build(list, parent, owner, words, name, pressed, boxed: true);

        /// <summary>
        /// Makes a bare button of <paramref name="owner"/> under <paramref name="parent"/>:
        /// only its words show, accent while it has the focus, as MonoGame's
        /// unboxed rows of the main menu and the sign-in screen (Button.cs:79-102).
        /// </summary>
        public static MenuRow CreateBare(
            MenuList list,
            RectTransform parent,
            Screen owner,
            string words,
            FocusName name,
            Action pressed)
            => Build(list, parent, owner, words, name, pressed, boxed: false);

        private static MenuRow Build(
            MenuList list,
            RectTransform parent,
            Screen owner,
            string words,
            FocusName name,
            Action pressed,
            bool boxed)
        {
            var row = ScreenShapes.Child(parent, words);
            var button = AddButton(row, owner, name, pressed, boxed);

            var label = owner.Text.Label(row, "Words", words, TextStyles.Button);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.rectTransform.offsetMin = new Vector2(SidePadding, 0f);
            label.rectTransform.offsetMax = new Vector2(-SidePadding, 0f);

            var size = row.gameObject.AddComponent<LayoutElement>();
            size.minHeight = MenuList.RowHeight;
            size.preferredHeight = MenuList.RowHeight;
            size.minWidth = MinimumWidth;
            size.preferredWidth = Mathf.Max(MinimumWidth, label.GetPreferredValues(words).x + (2f * SidePadding));

            var mark = boxed ? FocusMark.Attach(row, label) : FocusMark.AttachBare(row, label);
            return new MenuRow(list, button, label, mark);
        }

        /// <summary>
        /// Makes an entry of two lines in the small font, such as a match of the match history:
        /// a boxed button that does nothing, with <paramref name="first"/> over
        /// <paramref name="second"/>, both on the left and shown as they are.
        /// </summary>
        /// <remarks>MonoGame NetRumble UI/Screens/MatchHistoryScreen.cs:107-140 (MatchHistoryRow).</remarks>
        public static MenuRow CreateTwoLineEntry(
            MenuList list,
            RectTransform parent,
            Screen owner,
            string first,
            string second,
            FocusName name)
        {
            var row = ScreenShapes.Child(parent, "Entry");
            var button = AddButton(row, owner, name, () => { }, boxed: true);
            var top = EntryLine(row, owner, "First Line", first, TwoLineEntryFirstCentre);
            var bottom = EntryLine(row, owner, "Second Line", second, TwoLineEntrySecondCentre);

            var size = row.gameObject.AddComponent<LayoutElement>();
            size.minHeight = TwoLineEntryHeight;
            size.preferredHeight = TwoLineEntryHeight;

            var mark = FocusMark.Attach(row, top, bottom);
            return new MenuRow(list, button, top, mark);
        }

        // MonoGame's MatchHistoryRow: 72 high, 18 in from each side, the lines centred 22 and 50 below the top.
        private const float TwoLineEntryHeight = 72f;
        private const float TwoLineEntryPadding = 18f;
        private const float TwoLineEntryFirstCentre = 22f;
        private const float TwoLineEntrySecondCentre = 50f;

        private static TextMeshProUGUI EntryLine(
            RectTransform row,
            Screen owner,
            string objectName,
            string words,
            float centreFromTop)
        {
            var line = owner.Text.Label(row, objectName, words, TextStyles.Fine);
            line.richText = false;
            line.textWrappingMode = TextWrappingModes.NoWrap;
            line.overflowMode = TextOverflowModes.Ellipsis;
            line.alignment = TextAlignmentOptions.MidlineLeft;

            var rect = line.rectTransform;
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(-2f * TwoLineEntryPadding, ScreenShapes.LineHeight(line));
            rect.anchoredPosition = new Vector2(0f, -centreFromTop);
            return line;
        }

        // The button part of a row: its image, its colours, its press and its focus name.
        private static Button AddButton(RectTransform row, Screen owner, FocusName name, Action pressed, bool boxed)
        {
            // White, so the colour tint of the button gives exactly the colours of the theme.
            // A bare row keeps a clear image for the pointer.
            var background = row.gameObject.AddComponent<Image>();
            background.color = boxed ? Color.white : Color.clear;

            var button = row.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.colors = ThemeColours();
            button.transition = boxed ? Selectable.Transition.ColorTint : Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.Explicit };
            button.onClick.AddListener(() => owner.RunCommand(pressed));

            SelectOnHover.Attach(button, owner);
            FocusNameTag.Attach(button, name);
            return button;
        }

        /// <summary>
        /// Makes an entry of a list of <paramref name="owner"/>, such as a match of the match history:
        /// a button that does nothing, whose words show as they are.
        /// </summary>
        /// <remarks>
        /// The entry takes the focus, so that the focus can move through a long list and scroll it,
        /// as in Godot NetRumble. Its words can hold a player's name or the text of a save,
        /// which is not the game's text, so rich text is off.
        /// </remarks>
        public static MenuRow CreateEntry(
            MenuList list,
            RectTransform parent,
            Screen owner,
            string words,
            FocusName name)
        {
            var entry = Create(list, parent, owner, words, name, () => { });
            entry._label.richText = false;

            // The object of a button has the button's words as its name, but an entry's words can name a player.
            entry._button.gameObject.name = "Entry";
            return entry;
        }

        /// <summary>
        /// Makes a button of <paramref name="owner"/> whose words hold a player's name, such as a friend to join. A
        /// name is not the game's text, so the words show as they are, and the button's object takes no name from them.
        /// </summary>
        public static MenuRow CreateForPlayer(
            MenuList list,
            RectTransform parent,
            Screen owner,
            string words,
            FocusName name,
            Action pressed)
        {
            var row = Create(list, parent, owner, words, name, pressed);
            row._label.richText = false;
            row._button.gameObject.name = "Player";
            return row;
        }

        /// <summary>
        /// Gives the row the gamer picture of the player whom its words name:
        /// a square at the left of the row that shows once the picture has come, while the words leave room for
        /// it (<see cref="PlayerPictureView"/>). Call it again when the row names a different confirmed player.
        /// </summary>
        /// <param name="pictures">The gamer pictures of the players.</param>
        /// <param name="xboxUserId">The player's Xbox ID, as a decimal number. Never write it to a log.</param>
        /// <param name="masked">True to show a neutral tile in place of the picture.</param>
        public void ShowPicture(IPlayerPictures pictures, string xboxUserId, bool masked)
            => PlayerPictureView.Attach((RectTransform)_button.transform, _label, pictures, xboxUserId, masked);

        internal bool HasVisiblePicture => _button.GetComponent<PlayerPictureView>()?.IsVisible == true;

        internal void ClearPicture() => _button.GetComponent<PlayerPictureView>()?.Clear();

        internal void RefreshPlayerWords(string words)
        {
            _label.text = words;
            _label.richText = false;
            _button.GetComponent<PlayerPictureView>()?.RefreshLayout();
        }

        public void Show()
        {
            if (_shown)
            {
                return;
            }

            _shown = true;
            _button.gameObject.SetActive(true);

            // A row that had the focus when it was hidden got no deselect.
            _mark.Refresh();
            _list.Relink();
        }

        public void Hide()
        {
            if (!_shown)
            {
                return;
            }

            _shown = false;
            _button.gameObject.SetActive(false);
            _list.Relink();
        }

        public void Enable()
        {
            if (_enabled)
            {
                return;
            }

            _enabled = true;
            _button.interactable = true;
            _mark.Refresh();
            _list.Relink();
        }

        /// <summary>
        /// Turns the row off. A row with the focus loses it, and the focus keeper moves it to a row that takes input.
        /// </summary>
        public void Disable()
        {
            if (!_enabled)
            {
                return;
            }

            _enabled = false;
            _button.interactable = false;
            _mark.Refresh();
            _list.Relink();
        }

        public void LinkVertically(Selectable previous, Selectable next) => SetLinks(previous, next, null, null);

        /// <summary>
        /// Links the row to the rows beside it, and up to <paramref name="above"/> when it is not null.
        /// </summary>
        public void LinkHorizontally(Selectable previous, Selectable next, Selectable? above)
            => SetLinks(above, null, previous, next);

        public void Unlink() => SetLinks(null, null, null, null);

        /// <summary>The colours of a row of a menu list in each state, from the theme.</summary>
        internal static ColorBlock ThemeColours()
        {
            var colours = ColorBlock.defaultColorBlock;
            colours.normalColor = ScreenColours.Button;
            colours.highlightedColor = ScreenColours.FocusedButton;
            colours.selectedColor = ScreenColours.FocusedButton;
            colours.pressedColor = ScreenColours.PressedButton;
            colours.disabledColor = ScreenColours.DisabledButton;
            colours.colorMultiplier = 1f;

            // The theme changes the look at once, with no fade.
            colours.fadeDuration = 0f;
            return colours;
        }

        private void SetLinks(Selectable? up, Selectable? down, Selectable? left, Selectable? right)
        {
            _button.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = up,
                selectOnDown = down,
                selectOnLeft = left,
                selectOnRight = right,
            };
        }
    }
}
