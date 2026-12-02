// The tabs that pick the ship's colour: one tab for each palette colour. The chosen tab shows the ship in its colour.
// Ported from Godot NetRumble lobby_screen.gd.
// The chosen tab's panel is MonoGame's LobbyBackground_Color at UiTheme.PanelTexture,
// and the strip is LobbyBackground_ColorSlot (MonoGame NetRumble UI/Screens/LobbyScreen.cs:2039-2070).
#nullable enable

using System;
using NetRumble.Game.Content;
using NetRumble.Screens.Flow;
using NetRumble.Screens.Focus;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Lobby
{
    /// <summary>The tabs that pick the ship's colour, one for each colour of the palette.</summary>
    /// <remarks>
    /// <para>
    /// A tab shows its colour as a strip. The chosen tab also shows the panel and the ship's
    /// silhouette in the colour, with the strip at its bottom. A colour that another player has is
    /// darker, and its tab is turned off, so the focus skips it.
    /// </para>
    /// <para>Left of the first tab and right of the last one, the focus stays where it is.</para>
    /// </remarks>
    internal sealed class ColourTabs
    {
        private const float TabWidth = 75f;
        private const float TabHeight = 100f;
        private const float StripWidth = 76f;
        private const float StripHeight = 16f;
        private const float SilhouetteSize = 64f;

        /// <summary>The turn of the silhouette: Godot turns it 0.6 radians clockwise.</summary>
        private const float SilhouetteTurn = -0.6f * Mathf.Rad2Deg;

        private static readonly Vector2[] SilhouetteCentres =
        {
            new Vector2(44.80f, 37.63f),
            new Vector2(41.08f, 39.00f),
            new Vector2(42.02f, 36.01f),
            new Vector2(38.06f, 42.26f),
        };

        private readonly Button[] _tabs;
        private readonly Image[] _silhouettes;
        private readonly Image[] _strips;

        private ColourTabs(Button[] tabs, Image[] silhouettes, Image[] strips)
        {
            _tabs = tabs;
            _silhouettes = silhouettes;
            _strips = strips;
        }

        /// <summary>Makes a tab for each colour under <paramref name="strip"/>, the area of the tabs.</summary>
        /// <param name="chooseColour">Chooses a colour when the player presses its tab.</param>
        public static ColourTabs Build(RectTransform strip, LobbyScreen owner, Action<int> chooseColour)
        {
            var count = ShipColours.Count;
            var tabs = new Button[count];
            var silhouettes = new Image[count];
            var strips = new Image[count];

            for (var colour = 0; colour < count; colour++)
            {
                var chosen = colour;
                var tab = LobbyButton.Create(
                    strip,
                    "Colour " + colour,
                    FocusName.At("colour", colour + 1),
                    owner,
                    () => chooseColour(chosen));
                var tabArea = (RectTransform)tab.transform;
                ScreenShapes.PlaceInParent(tabArea, colour * TabWidth, 0f, TabWidth, TabHeight);

                var silhouette = ScreenShapes.Child(tabArea, "Silhouette").gameObject.AddComponent<Image>();
                silhouette.raycastTarget = false;
                ScreenShapes.PlaceInParent(silhouette.rectTransform, 0f, 0f, SilhouetteSize, SilhouetteSize);
                silhouette.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                silhouette.rectTransform.localRotation = Quaternion.Euler(0f, 0f, SilhouetteTurn);

                var colourStrip = ScreenShapes.Child(tabArea, "Strip").gameObject.AddComponent<Image>();
                colourStrip.raycastTarget = false;
                colourStrip.sprite = UiArt.Sprite(UiArt.LobbyColourSlot);
                LobbyButton.Background(tab).sprite = UiArt.Sprite(UiArt.LobbyColour);

                LobbyButton.MarkFocus(tab);
                tabs[colour] = tab;
                silhouettes[colour] = silhouette;
                strips[colour] = colourStrip;
            }

            return new ColourTabs(tabs, silhouettes, strips);
        }

        /// <summary>
        /// Shows the chosen colour, the ship's silhouette on its tab, and the colours that other players have.
        /// </summary>
        public void Show(PlayFlow flow, GameContent content)
        {
            var style = Math.Clamp(flow.ShipStyle, 0, SilhouetteCentres.Length - 1);
            var silhouette = content.GetShipSprite(style, ShipPart.Silhouette);
            var silhouetteCentre = SilhouetteCentres[style];

            for (var colour = 0; colour < _tabs.Length; colour++)
            {
                var chosen = colour == flow.ShipColour;
                var taken = flow.IsColourTaken(colour);
                var tint = ShipColours.Of(colour);

                if (taken)
                {
                    tint = new Color(
                        tint.r * ScreenColours.TakenColourStrength,
                        tint.g * ScreenColours.TakenColourStrength,
                        tint.b * ScreenColours.TakenColourStrength,
                        tint.a);
                }

                // The background takes the pointer, so it stays on: clear on a tab that is not chosen.
                LobbyButton.Background(_tabs[colour]).color = chosen ? ScreenColours.PanelTexture : Color.clear;
                _tabs[colour].interactable = !taken;

                _silhouettes[colour].gameObject.SetActive(chosen);
                _silhouettes[colour].sprite = silhouette;
                _silhouettes[colour].rectTransform.anchoredPosition =
                    new Vector2(silhouetteCentre.x, -silhouetteCentre.y);
                _silhouettes[colour].color = tint;

                _strips[colour].color = tint;
                ScreenShapes.PlaceInParent(
                    _strips[colour].rectTransform,
                    0f,
                    chosen ? TabHeight - StripHeight : 0f,
                    StripWidth,
                    StripHeight);
            }
        }

        /// <summary>
        /// The tab that the focus moves to from another row: the chosen colour, or else the first
        /// colour that the player can take. Null when the player can take none.
        /// </summary>
        public Selectable? FocusTarget(int chosenColour)
        {
            if (chosenColour >= 0 && chosenColour < _tabs.Length && LobbyButton.TakesFocus(_tabs[chosenColour]))
            {
                return _tabs[chosenColour];
            }

            foreach (var tab in _tabs)
            {
                if (LobbyButton.TakesFocus(tab))
                {
                    return tab;
                }
            }

            return null;
        }

        /// <summary>
        /// Links each tab that takes the focus to the next ones on each side that take it, up to
        /// <paramref name="above"/>, down to <paramref name="below"/>, and the last such tab right to
        /// <paramref name="right"/>. A tab that is off gets no links.
        /// </summary>
        public void Link(Selectable? above, Selectable? below, Selectable? right)
        {
            for (var colour = 0; colour < _tabs.Length; colour++)
            {
                var tab = _tabs[colour];

                if (!LobbyButton.TakesFocus(tab))
                {
                    LobbyButton.Link(tab, null, null, null, null);
                    continue;
                }

                var next = NextTakingFocus(colour, 1);
                LobbyButton.Link(tab, above, below, NextTakingFocus(colour, -1), next != null ? next : right);
            }
        }

        private Selectable? NextTakingFocus(int from, int step)
        {
            for (var colour = from + step; colour >= 0 && colour < _tabs.Length; colour += step)
            {
                if (LobbyButton.TakesFocus(_tabs[colour]))
                {
                    return _tabs[colour];
                }
            }

            return null;
        }
    }
}
