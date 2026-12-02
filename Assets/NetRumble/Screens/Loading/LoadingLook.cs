// The look of a loading screen: five rings that turn at their own speeds around a caption, and Cancel if work can stop.
// Ported from Godot NetRumble loading_screen.gd and loading_screen.tscn, and from MonoGame NetRumble LoadingScreen.cs.
// The rings are MonoGame NetRumble's Loading_Ring texture, with the sizes,
// speeds and tints of UI/Screens/LoadingScreen.cs:29-36 and the draw of :58-82.
#nullable enable

using System;
using NetRumble.Screens.Focus;
using NetRumble.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Loading
{
    /// <summary>
    /// The look of a loading screen: five rings that turn around a caption, and Cancel at the bottom
    /// when the work can stop. The loading screen and the progress screen of an online attempt share it.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Each ring is larger than the ring inside it by the same factor, not by the same step,
    /// because evenly spaced rings overlap. The tints start dark, so the caption over the rings
    /// stays easy to read. Each ring turns the other way from the ring inside it, a little
    /// faster. Each ring is the Loading_Ring texture, tinted.
    /// </para>
    /// <para>
    /// The look owns no work. The screen that builds it words the caption,
    /// and decides when Cancel shows and what it does.
    /// </para>
    /// </remarks>
    internal sealed class LoadingLook
    {
        private const float FullTurn = 2f * Mathf.PI;
        private const float CaptionWidth = 600f;
        private const float CaptionHeight = 80f;
        private const float CancelWidth = 220f;

        /// <summary>The space between the bottom of the Cancel button and the bottom of the screen.</summary>
        private const float CancelBottom = 70f;

        // Half the width of each ring, its first angle in radians, its speed in radians a second
        // (a positive speed turns clockwise), and its tint.
        private static readonly Ring[] Rings =
        {
            new Ring(88.178f, 0.05f, 0.1f, new Color32(5, 51, 33, 168)),
            new Ring(112.867f, 0.075f, -0.11f, new Color32(10, 92, 59, 168)),
            new Ring(144.47f, 0.1f, 0.1221f, new Color32(18, 133, 87, 168)),
            new Ring(184.922f, 0.125f, -0.137008f, new Color32(23, 173, 112, 168)),
            new Ring(236.7f, 0.15f, 0.155779f, new Color32(31, 212, 138, 168)),
        };

        private readonly RectTransform[] _ringObjects;
        private readonly float[] _angles;
        private readonly TextMeshProUGUI _caption;
        private readonly MenuList? _cancelList;
        private readonly MenuRow? _cancelRow;

        private LoadingLook(
            RectTransform[] ringObjects,
            float[] angles,
            TextMeshProUGUI caption,
            MenuList? cancelList,
            MenuRow? cancelRow)
        {
            _ringObjects = ringObjects;
            _angles = angles;
            _caption = caption;
            _cancelList = cancelList;
            _cancelRow = cancelRow;
        }

        /// <summary>The Cancel button, while it shows and acts, for the screen's first focus; otherwise null.</summary>
        public Selectable? CancelFocus => _cancelList?.FirstFocus;

        /// <summary>
        /// Builds the look under <paramref name="root"/>, which fills the canvas: the background,
        /// the rings and the caption, and Cancel when <paramref name="cancel"/> is not null.
        /// </summary>
        /// <param name="owner">The screen that shows the look. Its commands run Cancel.</param>
        /// <param name="cancel">What Cancel does, or null when the work cannot stop.</param>
        public static LoadingLook Build(
            RectTransform root,
            Screen owner,
            ScreenText text,
            string caption,
            Action? cancel)
        {
            if (owner is null)
            {
                throw new ArgumentNullException(nameof(owner));
            }

            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            ScreenShapes.Fill(root, "Background", ScreenColours.ScreenBackground);
            var ringObjects = new RectTransform[Rings.Length];
            var angles = new float[Rings.Length];
            BuildRings(root, ringObjects, angles);

            var captionLabel = text.Label(root, "Caption", caption, TextStyles.LoadingCaption);
            var captionBox = captionLabel.rectTransform;
            captionBox.anchorMin = new Vector2(0.5f, 0.5f);
            captionBox.anchorMax = new Vector2(0.5f, 0.5f);
            captionBox.sizeDelta = new Vector2(CaptionWidth, CaptionHeight);

            MenuList? cancelList = null;
            MenuRow? cancelRow = null;

            if (cancel != null)
            {
                var area = ScreenShapes.Child(root, "Cancel");
                area.anchorMin = new Vector2(0.5f, 0f);
                area.anchorMax = new Vector2(0.5f, 0f);
                area.pivot = new Vector2(0.5f, 0f);
                area.sizeDelta = new Vector2(CancelWidth, MenuList.RowHeight);
                area.anchoredPosition = new Vector2(0f, CancelBottom);

                cancelList = MenuList.Vertical(area, owner);
                cancelRow = cancelList.AddButton(TextId.Cancel, cancel);
            }

            return new LoadingLook(ringObjects, angles, captionLabel, cancelList, cancelRow);
        }

        /// <summary>Turns the rings by the time of one frame.</summary>
        /// <param name="deltaSeconds">The time since the last frame, in seconds.</param>
        public void Turn(float deltaSeconds)
        {
            for (var i = 0; i < Rings.Length; i++)
            {
                // Kept within one turn, so a long wait loses no precision.
                _angles[i] = Mathf.Repeat(_angles[i] + (Rings[i].Speed * deltaSeconds), FullTurn);
                Turn(_ringObjects[i], _angles[i]);
            }
        }

        /// <summary>Shows other words in the caption.</summary>
        public void ShowCaption(string words)
            => _caption.text = words ?? throw new ArgumentNullException(nameof(words));

        /// <summary>Shows Cancel. A look that was built without Cancel has none to show.</summary>
        public void ShowCancel() => _cancelRow?.Show();

        /// <summary>Hides Cancel, for a wait that cannot stop.</summary>
        public void HideCancel() => _cancelRow?.Hide();

        /// <summary>Turns Cancel off, once the work was asked to stop.</summary>
        public void TurnCancelOff() => _cancelRow?.Disable();

        private static void BuildRings(RectTransform root, RectTransform[] ringObjects, float[] angles)
        {
            var rings = ScreenShapes.Child(root, "Rings");
            rings.anchorMin = new Vector2(0.5f, 0.5f);
            rings.anchorMax = new Vector2(0.5f, 0.5f);
            rings.sizeDelta = Vector2.zero;

            for (var i = 0; i < Rings.Length; i++)
            {
                var ring = ScreenShapes.Child(rings, "Ring");
                var width = 2f * Rings[i].HalfWidth;
                ring.sizeDelta = new Vector2(width, width);

                UiArt.Image(ring, "Texture", UiArt.LoadingRing, Rings[i].Tint);

                ringObjects[i] = ring;
                angles[i] = Rings[i].StartAngle;
                Turn(ring, angles[i]);
            }
        }

        private static void Turn(RectTransform ring, float angle)
        {
            // Godot's y axis points down, so its positive angles turn clockwise. Unity's y axis points up.
            ring.localRotation = Quaternion.Euler(0f, 0f, -angle * Mathf.Rad2Deg);
        }

        /// <summary>One ring of the loading screen.</summary>
        private readonly struct Ring
        {
            public Ring(float halfWidth, float startAngle, float speed, Color tint)
            {
                HalfWidth = halfWidth;
                StartAngle = startAngle;
                Speed = speed;
                Tint = tint;
            }

            public float HalfWidth { get; }

            public float StartAngle { get; }

            public float Speed { get; }

            public Color Tint { get; }
        }
    }
}
