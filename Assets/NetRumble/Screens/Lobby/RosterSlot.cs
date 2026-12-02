// One slot of the lobby's roster: the player's ship silhouette, ready mark, name and microphone mark, or an empty slot.
// Ported from Godot NetRumble nr_roster_row.gd and nr_roster_row.tscn.
// The look is MonoGame NetRumble's UI/Elements/RosterRow.cs:150-220: the LobbyBackground_Roster panel,
// the silhouette, the ReadyUp ring and checkmark, the name at x 119, and the microphone icon outside the left edge.
#nullable enable

using System;
using NetRumble.Core;
using NetRumble.Core.Online;
using NetRumble.Game.Content;
using NetRumble.Screens.Focus;
using NetRumble.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Lobby
{
    /// <summary>
    /// One slot of the lobby's roster: a player's ship, ready mark, name and microphone mark, or an empty slot.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The lobby makes its slots once and binds the players to them again after each change, so
    /// nothing is made or destroyed when a player joins, leaves or gets ready. A slot with no player
    /// shows the words of an empty slot, faint; while the player can invite friends to the session, it
    /// shows them at full strength, and its press opens the platform's window of game invitations, as
    /// in Godot.
    /// </para>
    /// <para>
    /// The ready mark is MonoGame's ring background and outline, with the checkmark over them while the player is
    /// ready. The name is not the game's text, so the slot shows it with rich text off.
    /// </para>
    /// <para>
    /// Online, the microphone mark hangs outside the slot's left edge, and a slot of another player is a control while
    /// the player has something to do for that player: its press opens the player's actions, as in Godot. A slot that
    /// is no control takes neither the focus nor the pointer.
    /// </para>
    /// </remarks>
    internal sealed class RosterSlot
    {
        /// <summary>The width of a slot, in design pixels.</summary>
        public const float Width = 520f;

        /// <summary>The height of a slot, in design pixels.</summary>
        public const float Height = 61f;

        /// <summary>The distance from the top of one slot to the top of the next.</summary>
        public const float Pitch = 64f;

        /// <summary>The right edge of the score, from the slot's left edge: MonoGame's Bounds.Right - 96.</summary>
        private const float ScoreRight = Width - 96f;

        private const float ScoreWidth = 120f;

        private readonly RectTransform _area;
        private readonly Image _silhouette;
        private readonly GameObject _ready;
        private readonly Image _checkmark;
        private readonly TextMeshProUGUI _name;
        private readonly TextMeshProUGUI _score;
        private readonly MicrophoneIcon _microphone;
        private readonly Button _button;

        private RosterSlot(
            RectTransform area,
            Image silhouette,
            GameObject ready,
            Image checkmark,
            TextMeshProUGUI name,
            TextMeshProUGUI score,
            MicrophoneIcon microphone,
            Button button)
        {
            _area = area;
            _silhouette = silhouette;
            _ready = ready;
            _checkmark = checkmark;
            _name = name;
            _score = score;
            _microphone = microphone;
            _button = button;
        }

        /// <summary>
        /// The control of the slot, for the focus. It takes the focus only
        /// while the slot offers the player's actions or invitations.
        /// </summary>
        public Selectable Control => _button;

        /// <summary>
        /// Makes the slot at <paramref name="index"/> of the roster under <paramref name="list"/>, the area of the
        /// roster. A press of the slot, while it is a control, runs <paramref name="pressed"/> with its index.
        /// </summary>
        public static RosterSlot Build(RectTransform list, int index, LobbyScreen owner, Action<int> pressed)
        {
            if (owner is null)
            {
                throw new ArgumentNullException(nameof(owner));
            }

            if (pressed is null)
            {
                throw new ArgumentNullException(nameof(pressed));
            }

            var text = owner.Text;
            var area = ScreenShapes.Child(list, "Slot " + index);
            ScreenShapes.PlaceInParent(area, 0f, index * Pitch, Width, Height);

            // The pointer's target: clear, so the slot's own look shows.
            var target = area.gameObject.AddComponent<Image>();
            target.color = Color.clear;
            var button = area.gameObject.AddComponent<Button>();
            button.targetGraphic = target;
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.Explicit };
            button.interactable = false;
            button.onClick.AddListener(() => owner.RunControl(() => pressed(index)));
            SelectOnHover.Attach(button, owner);
            FocusNameTag.Attach(button, FocusName.At("slot", index + 1));

            // The texture is one row, 520 by 61, so it fills the slot.
            UiArt.Image(area, "Background", UiArt.LobbyRoster, ScreenColours.PanelTexture).preserveAspect = false;

            var silhouette = ScreenShapes.Child(area, "Silhouette").gameObject.AddComponent<Image>();
            silhouette.preserveAspect = true;
            silhouette.raycastTarget = false;
            ScreenShapes.PlaceInParent(silhouette.rectTransform, 6f, 5f, 51f, 51f);

            var ready = ScreenShapes.Child(area, "Ready");
            ScreenShapes.PlaceInParent(ready, 62f, 10f, 42f, 42f);
            UiArt.Image(ready, "Ring Background", UiArt.ReadyRingBackground, Color.white);
            UiArt.Image(ready, "Ring Outline", UiArt.ReadyRingOutline, ScreenColours.Neutral);
            var checkmark = UiArt.Image(ready, "Checkmark", UiArt.ReadyCheckmark, ScreenColours.Accent);

            var name = text.Label(area, "Name", string.Empty, TextStyles.Body);
            name.alignment = TextAlignmentOptions.Left;
            name.textWrappingMode = TextWrappingModes.NoWrap;
            name.overflowMode = TextOverflowModes.Ellipsis;

            // A name is not the game's text, so it shows as it is.
            name.richText = false;
            ScreenShapes.PlaceInParent(name.rectTransform, 119f, 9f, 391f, 43f);

            // MonoGame's score column, which the original lobby never showed:
            // right-aligned at 96 from the slot's right edge.
            var score = text.Label(area, "Score", string.Empty, TextStyles.Fine);
            score.alignment = TextAlignmentOptions.Right;
            score.textWrappingMode = TextWrappingModes.NoWrap;
            score.color = ScreenColours.DisabledText;
            ScreenShapes.PlaceInParent(score.rectTransform, ScoreRight - ScoreWidth, 9f, ScoreWidth, 43f);

            var microphoneArea = ScreenShapes.Child(area, "Microphone");
            ScreenShapes.PlaceInParent(microphoneArea, -62f, 6f, 50f, 50f);
            var microphone = MicrophoneIcon.Build(microphoneArea, ScreenColours.MutedMark);

            // Last, so the mark of the focus draws over the slot.
            FocusMark.Attach(area);
            return new RosterSlot(area, silhouette, ready.gameObject, checkmark, name, score, microphone, button);
        }

        /// <summary>Shows a player in the slot, with no microphone mark, and no actions.</summary>
        public void Show(PlayerState player, GameContent content, ScreenText text)
        {
            _area.gameObject.SetActive(true);

            _silhouette.enabled = true;
            _silhouette.sprite = content.GetShipSprite(player.ShipStyleId, ShipPart.Silhouette);
            _silhouette.color = ShipColours.Of(player.ShipColorId);

            _ready.SetActive(true);
            _checkmark.enabled = player.IsReady;

            _name.text = text.LobbyPlayerName(player);
            _name.color = ScreenColours.Text;
            _score.text = player.InGame
                ? text.Words(TextId.WholeNumber, TextArgument.Number("number", player.Score))
                : string.Empty;
            ShowVoice(MicrophoneMark.None, offersActions: false);
        }

        /// <summary>
        /// Shows the player's microphone mark, and whether the slot is a control
        /// that offers the player's actions. Call it after <see cref="Show"/>.
        /// </summary>
        public void ShowVoice(MicrophoneMark mark, bool offersActions)
        {
            _button.interactable = offersActions;
            ShowMark(mark);
        }

        /// <summary>
        /// Shows the player's microphone mark only. The lobby calls it in each frame,
        /// because the mark changes each time that the player starts or stops talking. Allocates nothing.
        /// </summary>
        public void ShowMark(MicrophoneMark mark) => _microphone.Show(mark);

        /// <summary>Shows the slot with no player.</summary>
        public void ShowEmpty(ScreenText text)
        {
            _area.gameObject.SetActive(true);
            _silhouette.enabled = false;
            _ready.SetActive(false);
            _score.text = string.Empty;
            _name.text = text.Words(TextId.LobbyEmptySlot);
            _name.color = ScreenColours.FaintText;
            ShowVoice(MicrophoneMark.None, offersActions: false);
        }

        /// <summary>
        /// Shows the slot with no player as a control that invites friends: the words of an empty slot at
        /// full strength, and a press that the lobby turns into the platform's window of game invitations.
        /// </summary>
        public void ShowInvitable(ScreenText text)
        {
            ShowEmpty(text);
            _name.color = ScreenColours.Text;
            _button.interactable = true;
        }

        /// <summary>Hides the slot: the roster of this match has fewer slots.</summary>
        public void Hide() => _area.gameObject.SetActive(false);
    }
}
