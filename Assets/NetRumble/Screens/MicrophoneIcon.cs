// A player's microphone icon in voice chat: Microphone_Available, Microphone_Talking or Microphone_Muted, or nothing.
// Ported from MonoGame NetRumble UI/Elements/RosterRow.cs:35-36,203-220 (the lobby's icons and tints) and
// UI/Elements/RosterOverlay.cs:86-107 (the roster's icons and tints).
#nullable enable

using System;
using NetRumble.Core.Online;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens
{
    /// <summary>
    /// The microphone icon of a player in voice chat, which shows the player's <see cref="MicrophoneMark"/>.
    /// </summary>
    /// <remarks>
    /// The available and talking icons take the neutral tint, and the muted icon takes the tint that the owner gives.
    /// The owner shows the mark in each frame, so <see cref="Show"/> allocates nothing.
    /// </remarks>
    internal sealed class MicrophoneIcon
    {
        /// <summary>The tint of the available and talking icons: MonoGame's <c>(189, 199, 199, 168)</c>.</summary>
        private static readonly Color NeutralTint = new Color32(189, 199, 199, 168);

        private readonly Image _image;
        private readonly Sprite _available;
        private readonly Sprite _talking;
        private readonly Sprite _muted;
        private readonly Color _mutedTint;

        private MicrophoneIcon(Image image, Color mutedTint)
        {
            _image = image;
            _available = UiArt.Sprite(UiArt.MicrophoneAvailable);
            _talking = UiArt.Sprite(UiArt.MicrophoneTalking);
            _muted = UiArt.Sprite(UiArt.MicrophoneMuted);
            _mutedTint = mutedTint;
        }

        /// <summary>Makes the icon in <paramref name="area"/>, which it fills, with no mark.</summary>
        public static MicrophoneIcon Build(RectTransform area, Color mutedTint)
        {
            if (area == null)
            {
                throw new ArgumentNullException(nameof(area));
            }

            var icon = new MicrophoneIcon(UiArt.Image(area, "Icon", UiArt.MicrophoneAvailable, NeutralTint), mutedTint);
            icon.Show(MicrophoneMark.None);
            return icon;
        }

        /// <summary>Shows <paramref name="mark"/>: nothing for <see cref="MicrophoneMark.None"/>.</summary>
        public void Show(MicrophoneMark mark)
        {
            switch (mark)
            {
                case MicrophoneMark.Available:
                    Set(_available, NeutralTint);
                    break;
                case MicrophoneMark.Talking:
                    Set(_talking, NeutralTint);
                    break;
                case MicrophoneMark.Muted:
                    Set(_muted, _mutedTint);
                    break;
                default:
                    _image.enabled = false;
                    break;
            }
        }

        private void Set(Sprite sprite, Color tint)
        {
            _image.sprite = sprite;
            _image.color = tint;
            _image.enabled = true;
        }
    }
}