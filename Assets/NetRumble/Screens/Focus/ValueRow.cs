// One row of a menu list with a value: a setting's name on the left, and its value with arrows or a slider. The look is
// MonoGame NetRumble's spinner (UI/Widgets/Spinner.cs:25-33, 129-139, 169-210): the name in the body font 20 px in from
// the left, the 24-px Shape_LeftArrow and Shape_RightArrow textures and the value centred between them. Ported from
// Godot NetRumble nr_spinner.gd, nr_spinner.tscn, nr_slider.gd and nr_slider.tscn.
#nullable enable

using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Focus
{
    /// <summary>One row of a <see cref="MenuList"/> with a value, such as a setting of the options.</summary>
    /// <remarks>
    /// <para>
    /// The name takes the left of the row, and the value an area of fixed width on the right,
    /// so the values of every row line up. A choice row has an arrow on each side of its value,
    /// and a click on an arrow or near it changes the value too. A slider row shows a track
    /// and handle under its value. A row without arrows gives their space to its value.
    /// A value too long for its area gets smaller, down to the minimum text size, and only then ends in an ellipsis.
    /// </para>
    /// <para>
    /// The row shows only what the code that made it gives it, after each change of the value.
    /// It counts the changes of what it shows, so a step that changes nothing plays no sound.
    /// </para>
    /// </remarks>
    internal sealed class ValueRow : IMenuListRow
    {
        /// <summary>The side of an arrow texture (Spinner.cs:26).</summary>
        private const float ArrowSize = 24f;

        /// <summary>How far outside the arrow a click still counts (Spinner.cs:33).</summary>
        private const float ArrowClickPadding = 22f;

        /// <summary>
        /// The distance from the right of the row to the left edge of the left arrow (Spinner.cs:135).
        /// </summary>
        private const float LeftArrowInset = 280f;

        /// <summary>
        /// The distance from the right of the row to the left edge of the right arrow (Spinner.cs:137).
        /// </summary>
        private const float RightArrowInset = 44f;

        /// <summary>The distance from the left of the row to the name (Spinner.cs:191).</summary>
        private const float NameInset = 20f;

        /// <summary>The space between the name and the value area.</summary>
        private const float NameGap = 12f;

        /// <summary>The space between the right of a value without arrows and the right of the row.</summary>
        private const float ValueInset = 20f;

        private const float BarHeight = 6f;

        /// <summary>The space between the bar and the bottom of the row.</summary>
        private const float BarBottom = 6f;

        private const float SliderHitHeight = 16f;
        private const float HandleWidth = 12f;
        private const float HandleHeight = 12f;

        private readonly ValueRowControl _control;
        private readonly TextMeshProUGUI _value;
        private RectTransform? _barFill;
        private RectTransform? _handle;
        private int _changes;

        private ValueRow(ValueRowControl control, TextMeshProUGUI value)
        {
            _control = control;
            _value = value;
        }

        public Selectable Control => _control;

        public bool TakesPart => true;

        /// <summary>
        /// Makes a row of <paramref name="owner"/> under <paramref name="parent"/>, the area of its list.
        /// </summary>
        /// <param name="focusName">The fixed name of the row for the outcome line of the focus.</param>
        /// <param name="step">What left and right do, or null for a row without arrows.</param>
        /// <param name="pressed">What Submit and a click on the row do, or null when they do nothing.</param>
        public static ValueRow Create(
            RectTransform parent,
            Screen owner,
            string name,
            FocusName focusName,
            Action<int>? step,
            Action? pressed)
            => Create(parent, owner, name, focusName, step, pressed, null);

        public static ValueRow CreateSlider(
            RectTransform parent,
            Screen owner,
            string name,
            FocusName focusName,
            Action<int> step,
            Action<float> setFraction)
            => Create(parent, owner, name, focusName,
                step ?? throw new ArgumentNullException(nameof(step)), null,
                setFraction ?? throw new ArgumentNullException(nameof(setFraction)));

        private static ValueRow Create(
            RectTransform parent,
            Screen owner,
            string name,
            FocusName focusName,
            Action<int>? step,
            Action? pressed,
            Action<float>? setFraction)
        {
            var row = ScreenShapes.Child(parent, name);

            // White, so the colour tint of the control gives exactly the colours of the theme.
            var background = row.gameObject.AddComponent<Image>();
            background.color = Color.white;

            var control = row.gameObject.AddComponent<ValueRowControl>();
            control.targetGraphic = background;
            control.colors = MenuRow.ThemeColours();
            control.navigation = new Navigation { mode = Navigation.Mode.Explicit };
            FocusNameTag.Attach(control, focusName);

            var label = owner.Text.Label(row, "Name", name, TextStyles.Body);
            label.alignment = TextAlignmentOptions.Left;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            label.rectTransform.offsetMin = new Vector2(NameInset, 0f);
            label.rectTransform.offsetMax = new Vector2(-(LeftArrowInset + NameGap), 0f);

            var value = owner.Text.Label(row, "Value", string.Empty, TextStyles.Body);
            value.textWrappingMode = TextWrappingModes.NoWrap;
            value.fontSizeMin = TextStyles.MinimumSize;
            value.fontSizeMax = value.fontSize;
            value.enableAutoSizing = true;
            value.overflowMode = TextOverflowModes.Ellipsis;

            var valueArea = value.rectTransform;
            valueArea.anchorMin = new Vector2(1f, 0f);
            valueArea.anchorMax = new Vector2(1f, 1f);
            valueArea.pivot = new Vector2(1f, 0.5f);

            if (step is null || setFraction is not null)
            {
                valueArea.sizeDelta = new Vector2(LeftArrowInset - ValueInset, 0f);
                valueArea.anchoredPosition = new Vector2(-ValueInset, 0f);
                FocusMark.Attach(row, label, value);
            }
            else
            {
                // Between the right edge of the left arrow and the left edge of the right arrow, as Spinner.cs:204-209.
                valueArea.sizeDelta = new Vector2(LeftArrowInset - ArrowSize - RightArrowInset, 0f);
                valueArea.anchoredPosition = new Vector2(-RightArrowInset, 0f);
                var less = AddArrow(row, control, -1);
                var more = AddArrow(row, control, 1);
                FocusMark.Attach(row, label, value, less, more);
            }

            var size = row.gameObject.AddComponent<LayoutElement>();
            size.minHeight = MenuList.RowHeight;
            size.preferredHeight = MenuList.RowHeight;

            SelectOnHover.Attach(control, owner);

            var valueRow = new ValueRow(control, value);

            if (setFraction is not null)
            {
                valueArea.offsetMin = new Vector2(valueArea.offsetMin.x, SliderHitHeight);
                (valueRow._barFill, valueRow._handle) = MakeSlider(row, control);
            }

            control.Configure(owner, step is null ? null : StepThat(valueRow, step), pressed,
                setFraction is null ? null : FractionThat(valueRow, setFraction));
            return valueRow;
        }

        /// <summary>Shows <paramref name="words"/> as the value.</summary>
        public void ShowValue(string words)
        {
            if (_value.text != words)
            {
                _value.text = words;
                _changes++;
            }
        }

        /// <summary>
        /// Marks where the value is in its range on the bar under it,
        /// from 0 at the left to 1 at the right. The first call makes the bar.
        /// </summary>
        public void ShowFraction(float fraction)
        {
            _barFill ??= MakeBar(_value.rectTransform);
            var shown = new Vector2(Mathf.Clamp01(fraction), 1f);

            if (_barFill.anchorMax.x != shown.x)
            {
                _barFill.anchorMax = shown;
                _changes++;
            }

            if (_handle != null)
            {
                _handle.anchorMin = new Vector2(shown.x, 0.5f);
                _handle.anchorMax = _handle.anchorMin;
            }
        }

        public void LinkVertically(Selectable previous, Selectable next) => SetLinks(previous, next, null, null);

        public void LinkHorizontally(Selectable previous, Selectable next, Selectable? above)
            => SetLinks(above, null, previous, next);

        public void Unlink() => SetLinks(null, null, null, null);

        /// <summary>A step of <paramref name="row"/> that tells whether it changed what the row shows.</summary>
        private static Func<int, bool> StepThat(ValueRow row, Action<int> step) => direction =>
        {
            var before = row._changes;
            step(direction);
            return row._changes != before;
        };

        private static Func<float, bool> FractionThat(ValueRow row, Action<float> setFraction) => fraction =>
        {
            var before = row._changes;
            setFraction(fraction);
            return row._changes != before;
        };

        private static (RectTransform Fill, RectTransform Handle) MakeSlider(RectTransform row, ValueRowControl control)
        {
            var hit = ScreenShapes.Child(row, "Slider");
            hit.anchorMin = new Vector2(1f, 0f);
            hit.anchorMax = new Vector2(1f, 0f);
            hit.pivot = new Vector2(1f, 0f);
            hit.sizeDelta = new Vector2(LeftArrowInset - ValueInset, SliderHitHeight);
            hit.anchoredPosition = new Vector2(-ValueInset, 0f);
            hit.gameObject.AddComponent<Image>().color = Color.clear;

            var track = ScreenShapes.Child(hit, "Track");
            track.anchorMin = new Vector2(0f, 0.5f);
            track.anchorMax = new Vector2(1f, 0.5f);
            track.offsetMin = new Vector2(HandleWidth / 2f, -BarHeight / 2f);
            track.offsetMax = new Vector2(-HandleWidth / 2f, BarHeight / 2f);
            var trackColour = track.gameObject.AddComponent<Image>();
            trackColour.color = ScreenColours.HudBarBackground;
            trackColour.raycastTarget = false;

            var fill = ScreenShapes.Child(track, "Fill");
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(0f, 1f);
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;
            var fillColour = fill.gameObject.AddComponent<Image>();
            fillColour.color = ScreenColours.Accent;
            fillColour.raycastTarget = false;

            var handle = ScreenShapes.Child(track, "Handle");
            handle.anchorMin = new Vector2(0f, 0.5f);
            handle.anchorMax = handle.anchorMin;
            handle.sizeDelta = new Vector2(HandleWidth, HandleHeight);
            handle.anchoredPosition = Vector2.zero;
            var handleColour = handle.gameObject.AddComponent<Image>();
            handleColour.color = ScreenColours.Text;
            handleColour.raycastTarget = false;

            hit.gameObject.AddComponent<ValueRowSlider>().Configure(control, track);
            return (fill, handle);
        }

        /// <summary>
        /// Adds the arrow texture on one side of the value, and around it the area that takes a
        /// click (Spinner.cs:129-149). Returns the arrow image, which the focus look colours.
        /// </summary>
        private static Image AddArrow(RectTransform row, ValueRowControl control, int direction)
        {
            var less = direction < 0;
            var hitSide = ArrowSize + (2f * ArrowClickPadding);

            var hit = ScreenShapes.Child(row, less ? "Left Arrow" : "Right Arrow");
            hit.anchorMin = new Vector2(1f, 0f);
            hit.anchorMax = new Vector2(1f, 1f);
            hit.pivot = new Vector2(0.5f, 0.5f);
            hit.sizeDelta = new Vector2(hitSide, 0f);
            hit.anchoredPosition = new Vector2(-(less ? LeftArrowInset : RightArrowInset) + (ArrowSize / 2f), 0f);

            // Clear, but it takes the pointer, so a click near the arrow changes the value.
            hit.gameObject.AddComponent<Image>().color = Color.clear;
            hit.gameObject.AddComponent<ValueRowArrow>().Configure(control, direction);

            var arrow = ScreenShapes.Child(hit, "Texture");
            arrow.anchorMin = new Vector2(0.5f, 0.5f);
            arrow.anchorMax = new Vector2(0.5f, 0.5f);
            arrow.sizeDelta = new Vector2(ArrowSize, ArrowSize);
            arrow.anchoredPosition = Vector2.zero;

            var image = arrow.gameObject.AddComponent<Image>();
            image.sprite = UiArt.Sprite(less ? UiArt.ShapeLeftArrow : UiArt.ShapeRightArrow);
            image.raycastTarget = false;
            return image;
        }

        /// <summary>
        /// A bar along the bottom of <paramref name="value"/>:
        /// a dark track, and a fill in the accent colour from its left end.
        /// </summary>
        private static RectTransform MakeBar(RectTransform value)
        {
            var track = ScreenShapes.Child(value, "Bar");
            track.anchorMin = Vector2.zero;
            track.anchorMax = new Vector2(1f, 0f);
            track.pivot = new Vector2(0.5f, 0f);
            track.sizeDelta = new Vector2(0f, BarHeight);
            track.anchoredPosition = new Vector2(0f, BarBottom);

            var trackColour = track.gameObject.AddComponent<Image>();
            trackColour.color = ScreenColours.HudBarBackground;
            trackColour.raycastTarget = false;

            var fill = ScreenShapes.Child(track, "Fill");
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(0f, 1f);
            fill.offsetMin = Vector2.zero;
            fill.offsetMax = Vector2.zero;

            var fillColour = fill.gameObject.AddComponent<Image>();
            fillColour.color = ScreenColours.Accent;
            fillColour.raycastTarget = false;
            return fill;
        }

        private void SetLinks(Selectable? up, Selectable? down, Selectable? left, Selectable? right)
        {
            _control.navigation = new Navigation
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
