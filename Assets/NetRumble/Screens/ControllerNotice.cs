// The notice over every screen while the player has lost the controller: it takes no focus or input, pauses nothing.
// Ported from Godot NetRumble controller_disconnect_overlay.gd and controller_disconnect_overlay.tscn.
// The look is MonoGame NetRumble's:
// UI/ControllerDisconnectOverlay.cs:76-111 (the 760 by 132 panel, the title at 34 and the message at 82 from its top).
#nullable enable

using System;
using NetRumble.Platform;
using NetRumble.Text;
using TMPro;
using UnityEngine;

namespace NetRumble.Screens
{
    /// <summary>
    /// The notice "Please reconnect your controller to continue."
    /// over every screen, while the signed-in player has lost the controller that they had.
    /// It goes only when a controller comes back, or when nobody has lost one any more.
    /// </summary>
    /// <remarks>
    /// <para>
    /// It is no screen of the stack and no dialog: a dialog closes when the player presses a button,
    /// and the player has nothing to press it with. So it lies on the layer of the notices above the
    /// screens (<see cref="UiRoot.NoticeParent"/>), which has no raycaster, and it has no control
    /// that can take the focus. The screen under it keeps the focus and reads its input as before.
    /// It has the look of MonoGame's prompt: a dim shade, and a small panel with a title and a message.
    /// </para>
    /// <para>
    /// It pauses nothing, in every mode: an online match cannot stop because one player unplugged a controller.
    /// It reads only <see cref="IControllerPresence"/>, so it knows no input device, no XBOX user and no service.
    /// </para>
    /// <para>
    /// Make it on the main thread, where the presence raises its change.
    /// </para>
    /// </remarks>
    public sealed class ControllerNotice : IDisposable
    {
        private const string ViewName = "Controller Notice";
        private const float PanelWidth = 760f;
        private const float PanelHeight = 132f;
        private const float TitleCentre = 34f;
        private const float MessageCentre = 82f;
        private const float BorderWidth = 2f;

        private readonly IControllerPresence _presence;
        private readonly GameObject _view;
        private bool _disposed;

        /// <param name="presence">Whether the signed-in player has lost the controller.</param>
        /// <param name="text">The text of the screens, which gives the words of the notice.</param>
        /// <param name="noticeParent">The layer of the notices over every screen:
        /// <see cref="UiRoot.NoticeParent"/>.</param>
        public ControllerNotice(IControllerPresence presence, ScreenText text, RectTransform noticeParent)
        {
            _presence = presence ?? throw new ArgumentNullException(nameof(presence));

            if (text is null)
            {
                throw new ArgumentNullException(nameof(text));
            }

            if (noticeParent == null)
            {
                throw new ArgumentNullException(nameof(noticeParent));
            }

            var view = ScreenShapes.Area(noticeParent, ViewName);
            Build(view, text);
            _view = view.gameObject;

            ShowPresence();
            _presence.Changed += ShowPresence;
        }

        /// <summary>Stops following the presence, and removes the notice. A second call does nothing.</summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _presence.Changed -= ShowPresence;

            // Unity may have destroyed the view already,
            // with the layer of the notices, for example when the game quits.
            if (_view != null)
            {
                UnityEngine.Object.Destroy(_view);
            }
        }

        private void ShowPresence() => _view.SetActive(_presence.IsControllerLost);

        private static void Build(RectTransform view, ScreenText text)
        {
            ScreenShapes.Fill(view, "Shade", ScreenColours.OverlayFill);

            var panel = ScreenShapes.Child(view, "Panel");
            panel.anchorMin = new Vector2(0.5f, 0.5f);
            panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.sizeDelta = new Vector2(PanelWidth, PanelHeight);
            ScreenShapes.Fill(panel, "Fill", ScreenColours.PanelFill);
            ScreenShapes.Frame(panel, "Border", BorderWidth, ScreenColours.PanelBorder);

            Line(panel, text, "Title", TextId.ControllerDisconnected, TextStyles.LobbyPanelHeader, TitleCentre).color =
                ScreenColours.Text;
            Line(panel, text, "Message", TextId.ReconnectController, TextStyles.Body, MessageCentre).color =
                ScreenColours.Neutral;
        }

        // A line of the panel, across its width, in the middle of a row
        // whose centre is centre design pixels from the panel's top.
        private static TextMeshProUGUI Line(
            RectTransform panel,
            ScreenText text,
            string name,
            TextId words,
            TextStyle style,
            float centre)
        {
            var line = text.Label(panel, name, text.Words(words), style);
            line.alignment = TextAlignmentOptions.Center;
            line.textWrappingMode = TextWrappingModes.NoWrap;
            ScreenShapes.PlaceInParent(line.rectTransform, 0f, 0f, PanelWidth, centre * 2f);
            return line;
        }
    }
}
