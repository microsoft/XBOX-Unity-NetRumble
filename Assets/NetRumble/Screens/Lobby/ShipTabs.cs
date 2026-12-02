// The tabs that pick the ship: four tabs, each with the silhouette of its ship, along the top of the ship's panel.
// Ported from Godot NetRumble lobby_screen.gd.
#nullable enable

using System;
using NetRumble.Game.Content;
using NetRumble.Screens.Focus;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Lobby
{
    /// <summary>The four tabs that pick the ship, each with the silhouette of its ship.</summary>
    /// <remarks>
    /// The chosen tab has the strongest background. Left of the first tab and right of the last one,
    /// the focus stays where it is, as Godot NetRumble's tabs do.
    /// </remarks>
    internal sealed class ShipTabs
    {
        private const float TabWidth = 151.25f;
        private const float TabHeight = 100f;
        private const float TabPitch = 156.25f;
        private const float SilhouetteSize = 64f;

        /// <summary>The turn of each silhouette: Godot turns it 0.6 radians clockwise.</summary>
        private const float SilhouetteTurn = -0.6f * Mathf.Rad2Deg;

        /// <summary>The centre of the silhouette in its tab, from the top left corner of the tab.</summary>
        private static readonly Vector2 SilhouetteCentre = new Vector2(76f, 50f);

        private readonly Button[] _tabs;

        private ShipTabs(Button[] tabs)
        {
            _tabs = tabs;
        }

        /// <summary>The number of tabs: one for each ship style.</summary>
        public int Count => _tabs.Length;

        /// <summary>Makes the tabs under <paramref name="strip"/>, the area of the tabs.</summary>
        /// <param name="chooseShip">Chooses a ship style when the player presses its tab.</param>
        public static ShipTabs Build(
            RectTransform strip,
            LobbyScreen owner,
            GameContent content,
            Action<int> chooseShip)
        {
            if (content is null)
            {
                throw new ArgumentNullException(nameof(content));
            }

            var tabs = new Button[GameContent.ShipStyleCount];

            for (var style = 0; style < tabs.Length; style++)
            {
                var chosen = style;
                var tab = LobbyButton.Create(
                    strip,
                    "Ship " + style,
                    FocusName.At("ship", style + 1),
                    owner,
                    () => chooseShip(chosen));
                ScreenShapes.PlaceInParent((RectTransform)tab.transform, style * TabPitch, 0f, TabWidth, TabHeight);

                var silhouette =
                    ScreenShapes.Child((RectTransform)tab.transform, "Silhouette").gameObject.AddComponent<Image>();
                silhouette.sprite = content.GetShipSprite(style, ShipPart.Silhouette);
                silhouette.color = ScreenColours.Neutral;
                silhouette.raycastTarget = false;
                ScreenShapes.PlaceInParent(silhouette.rectTransform, 0f, 0f, SilhouetteSize, SilhouetteSize);

                // Turned about its own centre.
                silhouette.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                silhouette.rectTransform.anchoredPosition = new Vector2(SilhouetteCentre.x, -SilhouetteCentre.y);
                silhouette.rectTransform.localRotation = Quaternion.Euler(0f, 0f, SilhouetteTurn);

                LobbyButton.MarkFocus(tab);
                tabs[style] = tab;
            }

            return new ShipTabs(tabs);
        }

        /// <summary>The tab of a ship style.</summary>
        public Selectable Tab(int style) => _tabs[Math.Clamp(style, 0, _tabs.Length - 1)];

        /// <summary>Whether <paramref name="control"/> is one of the tabs.</summary>
        public bool Holds(GameObject? control)
            => control != null && Array.Exists(_tabs, tab => tab.gameObject == control);

        /// <summary>Shows which tab is chosen.</summary>
        public void Show(int chosenStyle)
        {
            for (var style = 0; style < _tabs.Length; style++)
            {
                LobbyButton.Background(_tabs[style]).color = style == chosenStyle
                    ? ScreenColours.ChosenTab
                    : ScreenColours.Tab;
            }
        }

        /// <summary>
        /// Links each tab to its neighbours in the strip, down to <paramref name="below"/>, and the last tab right to
        /// <paramref name="right"/>, such as the first slot of the roster that offers a player's actions.
        /// </summary>
        public void Link(Selectable? below, Selectable? right)
        {
            for (var style = 0; style < _tabs.Length; style++)
            {
                LobbyButton.Link(
                    _tabs[style],
                    up: null,
                    down: below,
                    left: style > 0 ? _tabs[style - 1] : null,
                    right: style < _tabs.Length - 1 ? _tabs[style + 1] : right);
            }
        }
    }
}
