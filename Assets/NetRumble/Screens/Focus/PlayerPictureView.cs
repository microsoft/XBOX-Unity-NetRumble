// One row's gamer picture of a player: a square at the left of the row, after the focus marker.
// Ported from MonoGame NetRumble ProfileList.cs and FriendList.cs.
#nullable enable

using System;
using NetRumble.Platform.Social;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NetRumble.Screens.Focus
{
    /// <summary>
    /// The gamer picture of one player on one row: a square at the left of the row,
    /// after the marker of the focus, that shows once the picture has come and while the
    /// row's words leave room for it. A masked development run shows a neutral tile.
    /// </summary>
    /// <remarks>
    /// <para>
    /// MonoGame NetRumble draws a picture over the left inset of each row of its friend list and of its
    /// lists of players: a square of the row's height less 6 design pixels above and below. A row draws its
    /// words alone until the picture comes, and for good when none comes. This view does the same in uGUI.
    /// It never moves the words: the picture shows only while the words, in the middle of the row,
    /// start after it, so no picture ever covers or cuts a name, which the rule of the gamertag asks (XR-046).
    /// </para>
    /// <para>
    /// The row holds a picture while its confirmed name shows (<see cref="IPlayerPictures.Hold"/>). The view looks
    /// at the pictures again only when their version changes, and decodes each new picture once, on the main thread.
    /// It owns the texture that it made: it destroys it when a new picture of the player comes and when the row goes.
    /// In a masked development run, the decoded texture is not assigned to any Graphic; only a neutral tile can show.
    /// A picture that does not decode shows nothing, and is not decoded again. The view writes no log line.
    /// </para>
    /// </remarks>
    [DisallowMultipleComponent]
    internal sealed class PlayerPictureView : MonoBehaviour
    {
        // MonoGame's square: the row's height less 6 design pixels above and below.
        private const float Margin = 6f;

        // The left edge of the picture.
        private const float PictureLeft = 32f;

        // The least space between the picture and the words.
        private const float Gap = 8f;

        private const float PictureSide = MenuList.RowHeight - (2f * Margin);

        private IPlayerPictures? _pictures;
        private string _xboxUserId = string.Empty;
        private TMP_Text? _words;
        private RawImage? _image;
        private Image? _maskedTile;
        private bool _maskPixels;
        private Texture2D? _texture;
        private int _seenVersion;
        private int _shownStamp;

        /// <summary>
        /// Gives <paramref name="row"/> the picture of the player whom its words name, and holds that picture while the
        /// confirmed name shows. Call it again when the row names a different confirmed player.
        /// </summary>
        /// <param name="row">The row: a button whose words fill it, in the middle.</param>
        /// <param name="words">The row's words.</param>
        /// <param name="pictures">The gamer pictures of the players.</param>
        /// <param name="xboxUserId">The player's Xbox ID, as a decimal number. Never write it to a log.</param>
        /// <param name="maskPixels">True to show a neutral tile in place of the picture.</param>
        public static void Attach(
            RectTransform row,
            TMP_Text words,
            IPlayerPictures pictures,
            string xboxUserId,
            bool maskPixels)
        {
            if (row == null)
            {
                throw new ArgumentNullException(nameof(row));
            }

            if (words == null)
            {
                throw new ArgumentNullException(nameof(words));
            }

            if (pictures is null)
            {
                throw new ArgumentNullException(nameof(pictures));
            }

            if (xboxUserId is null)
            {
                throw new ArgumentNullException(nameof(xboxUserId));
            }

            if (row.GetComponent<PlayerPictureView>() is { } existing)
            {
                existing.Bind(pictures, xboxUserId, maskPixels);
                return;
            }

            row.gameObject.AddComponent<PlayerPictureView>().Build(row, words, pictures, xboxUserId, maskPixels);
        }

        private void Build(
            RectTransform row,
            TMP_Text words,
            IPlayerPictures pictures,
            string xboxUserId,
            bool maskPixels)
        {
            var area = ScreenShapes.Child(row, "Picture");
            area.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            area.anchorMin = new Vector2(0f, 0.5f);
            area.anchorMax = new Vector2(0f, 0.5f);
            area.pivot = new Vector2(0f, 0.5f);
            area.sizeDelta = new Vector2(PictureSide, PictureSide);
            area.anchoredPosition = new Vector2(PictureLeft, 0f);

            var image = area.gameObject.AddComponent<RawImage>();
            image.raycastTarget = false;
            image.enabled = false;

            _image = image;
            _words = words;
            Bind(pictures, xboxUserId, maskPixels);
        }

        internal void Bind(IPlayerPictures pictures, string xboxUserId, bool maskPixels)
        {
            if (_maskPixels != maskPixels)
            {
                _maskPixels = maskPixels;

                if (_maskPixels)
                {
                    if (_maskedTile == null)
                    {
                        _maskedTile = MakeMaskedTile();
                    }

                    if (_image != null)
                    {
                        _image.texture = null;
                        _image.enabled = false;
                    }
                }
                else
                {
                    if (_maskedTile != null)
                    {
                        _maskedTile.enabled = false;
                    }

                    if (_image != null)
                    {
                        _image.texture = _texture;
                    }
                }

                Place();
            }

            if (_pictures == pictures && _xboxUserId == xboxUserId)
            {
                return;
            }

            if (_pictures is { } previous)
            {
                previous.Release(_xboxUserId);
            }

            DropTexture();
            _shownStamp = 0;
            _xboxUserId = xboxUserId;
            _seenVersion = unchecked(pictures.Version - 1);
            pictures.Hold(xboxUserId);
            _pictures = pictures;
        }

        internal void Clear()
        {
            if (_pictures is { } pictures)
            {
                _pictures = null;
                pictures.Release(_xboxUserId);
            }

            _xboxUserId = string.Empty;
            _seenVersion = 0;
            _shownStamp = 0;
            DropTexture();
        }

        internal bool IsVisible
        {
            get
            {
                if (_maskPixels)
                {
                    return _maskedTile != null && _maskedTile.enabled && _texture != null;
                }

                return _image != null && _image.enabled && _texture != null;
            }
        }

        internal void RefreshLayout() => Place();

        private void LateUpdate()
        {
            if (_pictures is not { } pictures || pictures.Version == _seenVersion)
            {
                return;
            }

            _seenVersion = pictures.Version;

            if (pictures.TryGetPicture(_xboxUserId, out var picture) && picture.Stamp != _shownStamp)
            {
                Show(picture);
            }
        }

        // The layout gave the row another size, so the words can start somewhere else.
        private void OnRectTransformDimensionsChange() => Place();

        private void OnDestroy()
        {
            Clear();
            DropTexture();
        }

        private void Show(PlayerPicture picture)
        {
            _shownStamp = picture.Stamp;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                name = "Gamer Picture",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };

            // A copy of the bytes, because the decoder takes an array, and the picture stays its owner's.
            if (!texture.LoadImage(picture.Image.ToArray(), true))
            {
                Destroy(texture);
                return;
            }

            DropTexture();
            _texture = texture;

            if (_maskPixels)
            {
                if (_image != null)
                {
                    _image.texture = null;
                    _image.enabled = false;
                }
            }
            else if (_image != null)
            {
                _image.texture = texture;
            }

            Place();
        }

        // Shows the picture while it is there and the words start after it and its gap.
        private void Place()
        {
            if (_image == null || _words == null)
            {
                return;
            }

            if (_maskPixels)
            {
                if (_image != null)
                {
                    _image.texture = null;
                    _image.enabled = false;
                }

                if (_maskedTile != null)
                {
                    _maskedTile.enabled = _texture != null && WordsStartAfterPicture(_words);
                }

                return;
            }

            if (_maskedTile != null)
            {
                _maskedTile.enabled = false;
            }

            _image.enabled = _texture != null && WordsStartAfterPicture(_words);
        }

        // A neutral square in place of the picture, made the first time the row masks it.
        private Image MakeMaskedTile()
        {
            var tile = ScreenShapes.Area(_image!.rectTransform, "MaskedPicture").gameObject.AddComponent<Image>();
            tile.color = new Color(0.35f, 0.35f, 0.35f, 1f);
            tile.raycastTarget = false;
            tile.enabled = false;
            return tile;
        }

        private static bool WordsStartAfterPicture(TMP_Text words)
        {
            var label = words.rectTransform;
            var width = label.rect.width;

            if (width <= 0f)
            {
                return false;
            }

            // The words are in the middle of their label, which fills the row less its sides.
            var wordsWidth = Mathf.Min(words.GetPreferredValues(words.text).x, width);
            var wordsStart = label.offsetMin.x + ((width - wordsWidth) * 0.5f);
            return wordsStart >= PictureLeft + PictureSide + Gap;
        }

        private void DropTexture()
        {
            var texture = _texture;
            _texture = null;

            if (_image != null)
            {
                _image.texture = null;
                _image.enabled = false;
            }

            if (texture != null)
            {
                Destroy(texture);
            }
        }
    }
}
