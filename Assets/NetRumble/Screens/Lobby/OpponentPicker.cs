// The part of the lobby that picks the number of bots in Practice: the number, and buttons for one less and one more.
// Ported from Godot NetRumble lobby_screen.gd and lobby_screen.tscn.
// The number sits in the middle of its row,
// and the steppers take the button fills (MonoGame NetRumble UI/Screens/LobbyScreen.cs:2175-2207).
#nullable enable

using System;
using NetRumble.Screens.Flow;
using NetRumble.Screens.Focus;
using NetRumble.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace NetRumble.Screens.Lobby
{
    /// <summary>The part of the lobby that picks the number of bots in Practice.</summary>
    /// <remarks>
    /// The buttons stop at the ends of the range. The button that cannot act there is off, so the
    /// player sees the limit. When a press turns its own button off, the focus moves to the other
    /// button, which always acts at an end.
    /// </remarks>
    internal sealed class OpponentPicker
    {
        private static readonly DesignBox NumberBox = new DesignBox(846f, 653f, 1046f, 702f);
        private static readonly DesignBox FewerBox = new DesignBox(1056f, 647f, 1106f, 696f);
        private static readonly DesignBox MoreBox = new DesignBox(1116f, 647f, 1166f, 696f);

        private readonly TextMeshProUGUI _number;
        private readonly Button _fewer;
        private readonly Button _more;
        private readonly TextMeshProUGUI _fewerWords;
        private readonly TextMeshProUGUI _moreWords;

        private OpponentPicker(
            TextMeshProUGUI number,
            Button fewer,
            Button more,
            TextMeshProUGUI fewerWords,
            TextMeshProUGUI moreWords)
        {
            _number = number;
            _fewer = fewer;
            _more = more;
            _fewerWords = fewerWords;
            _moreWords = moreWords;
        }

        /// <summary>
        /// The button that the focus moves to from another row: one bot less, or else one bot more.
        /// Null when neither button acts.
        /// </summary>
        public Selectable? FocusTarget
            => LobbyButton.TakesFocus(_fewer) ? _fewer : LobbyButton.TakesFocus(_more) ? _more : null;

        /// <summary>Makes the number and the buttons under <paramref name="group"/>, which fills the canvas.</summary>
        public static OpponentPicker Build(RectTransform group, LobbyScreen owner, ScreenText text, PlayFlow flow)
        {
            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (flow is null)
            {
                throw new ArgumentNullException(nameof(flow));
            }

            var number = text.Label(group, "Opponents", string.Empty, TextStyles.Body);
            number.alignment = TextAlignmentOptions.Left;
            number.textWrappingMode = TextWrappingModes.NoWrap;
            NumberBox.Place(number.rectTransform);

            var (fewer, fewerWords) =
                MakeButton("Fewer Opponents", TextId.LobbyFewerOpponents, flow.RemoveOpponent, FewerBox);
            var (more, moreWords) = MakeButton("More Opponents", TextId.LobbyMoreOpponents, flow.AddOpponent, MoreBox);
            return new OpponentPicker(number, fewer, more, fewerWords, moreWords);

            (Button Button, TextMeshProUGUI Words) MakeButton(string name, TextId words, Action pressed, DesignBox box)
            {
                var button = LobbyButton.Create(group, name, FocusName.Of(words), owner, pressed);
                box.Place((RectTransform)button.transform);
                var label = text.Label((RectTransform)button.transform, "Words", text.Words(words), TextStyles.Button);
                label.textWrappingMode = TextWrappingModes.NoWrap;
                LobbyButton.MarkFocus(button);
                return (button, label);
            }
        }

        /// <summary>Shows the number of bots, and turns off the button that cannot act.</summary>
        public void Show(PlayFlow flow, ScreenText text)
        {
            _number.text = flow.Opponents == 0
                ? text.Words(TextId.LobbyNoOpponents)
                : text.Words(TextId.WholeNumber, TextArgument.Number("number", flow.Opponents));

            Turn(_fewer, _fewerWords, flow.CanRemoveOpponent);
            Turn(_more, _moreWords, flow.CanAddOpponent);
            HandTheFocusOver();
        }

        /// <summary>
        /// Links the two buttons to each other, and up to <paramref name="above"/>. A button that is off gets no links.
        /// </summary>
        public void Link(Selectable? above)
        {
            LinkButton(_fewer, above, right: _more);
            LinkButton(_more, above, left: _fewer);
        }

        private static void Turn(Button button, TextMeshProUGUI words, bool on)
        {
            button.interactable = on;
            LobbyButton.Background(button).color = on ? ScreenColours.Button : ScreenColours.DisabledButton;
            words.color = on ? ScreenColours.Text : ScreenColours.DisabledText;
        }

        private static void LinkButton(
            Button button,
            Selectable? above,
            Selectable? left = null,
            Selectable? right = null)
        {
            if (!LobbyButton.TakesFocus(button))
            {
                LobbyButton.Link(button, null, null, null, null);
                return;
            }

            LobbyButton.Link(
                button,
                up: above,
                down: null,
                left: left != null && LobbyButton.TakesFocus(left) ? left : null,
                right: right != null && LobbyButton.TakesFocus(right) ? right : null);
        }

        /// <summary>Moves the focus off a button that the last press turned off, to the other button.</summary>
        private void HandTheFocusOver()
        {
            var events = EventSystem.current;

            if (events == null || events.alreadySelecting)
            {
                return;
            }

            var selected = events.currentSelectedGameObject;

            if (selected == _fewer.gameObject && !_fewer.interactable && _more.interactable)
            {
                events.SetSelectedGameObject(_more.gameObject);
            }
            else if (selected == _more.gameObject && !_more.interactable && _fewer.interactable)
            {
                events.SetSelectedGameObject(_fewer.gameObject);
            }
        }
    }
}
