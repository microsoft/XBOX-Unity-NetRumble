// A line of text that the player types, such as a join code or a chat message: a TextMeshPro input field built in code.
// Ported from Godot NetRumble nr_join_code_entry.gd,
// nr_join_code_entry.tscn and nr_chat_entry.gd.
#nullable enable

using System;
using System.Text;
using NetRumble.Screens.Focus;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Online
{
    /// <summary>
    /// What a line of text takes: its most characters,
    /// the characters it keeps, its hint while it is empty, and its height.
    /// </summary>
    internal readonly struct TextEntryRules
    {
        /// <param name="characterLimit">The most characters of the line.</param>
        /// <param name="keep">Gives the character to add for each typed
        /// or pasted character, or the null character to drop it.</param>
        /// <param name="placeholder">The faint hint that the empty line shows.</param>
        /// <param name="height">The height of the line, in design pixels.</param>
        public TextEntryRules(int characterLimit, Func<char, char> keep, string placeholder, float height)
        {
            if (characterLimit <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(characterLimit),
                    characterLimit,
                    "A line takes at least one character.");
            }

            if (height <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(height), height, "A line has a height.");
            }

            CharacterLimit = characterLimit;
            Keep = keep ?? throw new ArgumentNullException(nameof(keep));
            Placeholder = placeholder ?? throw new ArgumentNullException(nameof(placeholder));
            Height = height;
        }

        public int CharacterLimit { get; }

        public Func<char, char> Keep { get; }

        public string Placeholder { get; }

        public float Height { get; }

        /// <summary>
        /// The part of <paramref name="text"/> that the line keeps when the text comes from elsewhere,
        /// such as the system keyboard: each character through <see cref="Keep"/>, as if the player typed it,
        /// and at most <see cref="CharacterLimit"/> characters, as the line takes typed text.
        /// </summary>
        /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
        public string Filter(string text)
        {
            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            var kept = new StringBuilder(Math.Min(text.Length, CharacterLimit));

            foreach (var typed in text)
            {
                if (kept.Length >= CharacterLimit)
                {
                    break;
                }

                var character = Keep(typed);

                if (character != '\0')
                {
                    kept.Append(character);
                }
            }

            return kept.ToString();
        }
    }

    /// <summary>
    /// A line of text that the player types: a TextMeshPro input field in the game's font, built in code.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The field keeps one line of plain text. It never takes markup, because the text comes from a player. The field
    /// takes the focus as a control, and typing starts when it has the focus, as Godot's line edit does on a PC.
    /// </para>
    /// <para>
    /// Left and right move the caret, so the focus leaves the field only down, to the buttons of its popup.
    /// A gamepad has no keys to type with, so the entry of the field opens the platform's system
    /// keyboard for a player of a gamepad (<see cref="SystemKeyboard"/>), and the text of its
    /// window goes into the field through the same rules (<see cref="TextEntryRules.Filter"/>).
    /// </para>
    /// </remarks>
    internal static class TextEntryField
    {
        private const float BorderWidth = 2f;
        private const float SidePadding = 16f;
        private const float EndPadding = 6f;

        /// <summary>
        /// Builds the field at the bottom of <paramref name="parent"/>, a vertical layout, with the rules of its line.
        /// </summary>
        public static TMP_InputField Build(RectTransform parent, ScreenText text, TextEntryRules rules)
        {
            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (rules.Keep is null)
            {
                throw new ArgumentException("The rules are not set.", nameof(rules));
            }

            var area = ScreenShapes.Child(parent, "Entry");
            var size = area.gameObject.AddComponent<LayoutElement>();
            size.minHeight = rules.Height;
            size.preferredHeight = rules.Height;

            // Off while the parts come together, because the field makes its caret when it turns on.
            area.gameObject.SetActive(false);

            var background = area.gameObject.AddComponent<Image>();
            background.color = ScreenColours.Button;

            var viewport = ScreenShapes.Child(area, "Text Area");
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(SidePadding, EndPadding);
            viewport.offsetMax = new Vector2(-SidePadding, -EndPadding);
            viewport.gameObject.AddComponent<RectMask2D>();

            var hint = text.Label(viewport, "Placeholder", rules.Placeholder, TextStyles.Body);
            hint.alignment = TextAlignmentOptions.Left;
            hint.textWrappingMode = TextWrappingModes.NoWrap;
            hint.color = ScreenColours.FaintText;

            var words = text.Label(viewport, "Text", string.Empty, TextStyles.Body);
            words.alignment = TextAlignmentOptions.Left;
            words.textWrappingMode = TextWrappingModes.NoWrap;

            // The text comes from a player, so it shows as it is, never as markup.
            words.richText = false;

            var field = area.gameObject.AddComponent<TextEntryInputField>();
            field.textViewport = viewport;
            field.textComponent = words;
            field.placeholder = hint;
            field.fontAsset = words.font;
            field.targetGraphic = background;
            field.transition = Selectable.Transition.None;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.characterLimit = rules.CharacterLimit;
            field.richText = false;
            field.onFocusSelectAll = false;
            field.customCaretColor = true;
            field.caretColor = ScreenColours.Text;
            field.selectionColor = ScreenColours.PressedButton;
            var keep = rules.Keep;
            field.onValidateInput = (_, _, added) => keep(added);
            field.navigation = new Navigation { mode = Navigation.Mode.Explicit };
            FocusNameTag.Attach(field, FocusName.Named("TextEntry"));

            // Only the entry's system keyboard (SystemKeyboard) opens the platform's text entry window.
            // On a console, TextMeshPro would also open it, as Unity's touch screen keyboard,
            // each time the field takes the focus, and would leave it open over the next screens
            // once a popup covers the field. On a PC, TextMeshPro opens no such keyboard.
            field.shouldHideSoftKeyboard = true;

            ScreenShapes.Frame(area, "Border", BorderWidth, ScreenColours.PanelBorder);
            area.gameObject.SetActive(true);
            return field;
        }

        /// <summary>Links the field down to <paramref name="below"/>, such as the first button of its popup.</summary>
        public static void LinkDown(TMP_InputField field, Selectable? below)
            => field.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnDown = below };
    }
}
