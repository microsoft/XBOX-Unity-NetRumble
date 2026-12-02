// The font of the screens: Selawik as a run-time TextMeshPro font asset, with Segoe UI and TextMeshPro's default next.
// The font comes from MonoGame NetRumble Content/Fonts/selawk.ttf, which every Content/Fonts/UI*.spritefont
// names (Selawik, Regular), under the SIL Open Font License in Selawik-LICENSE.txt beside it.
#nullable enable

using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace NetRumble.Screens
{
    /// <summary>
    /// The font of every text of the screens: a TextMeshPro font asset that this class makes
    /// at run time from Selawik, the font that ships with the game, with the system font
    /// Segoe UI and then TextMeshPro's default font asset as its fallbacks.
    /// </summary>
    /// <remarks>
    /// <para>
    /// MonoGame NetRumble draws every text of its screens with Selawik Regular, so this class
    /// loads the same font file from Resources. TextMeshPro adds a glyph to the atlas when a
    /// text first needs it.
    /// </para>
    /// <para>
    /// Selawik covers the Latin, Greek and Cyrillic scripts. Segoe UI, when the device has one
    /// that TextMeshPro can read, draws the characters that Selawik lacks. The last fallback is
    /// the default font asset that TextMeshPro's settings name: in this project, LiberationSans
    /// SDF, from the TextMeshPro Essential Resources. When Selawik does not load, Segoe UI or
    /// the default font draws every text, and this class logs a warning.
    /// </para>
    /// <para>
    /// This class owns the Selawik and Segoe UI font assets, because it made them.
    /// <see cref="Dispose"/> destroys them, and TextMeshPro destroys each asset's material and
    /// atlas textures with it. The default font asset is borrowed: it is an asset of the
    /// project, so this class never destroys it, its material or its atlas textures.
    /// </para>
    /// <para>
    /// To make a font asset, TextMeshPro needs its Essential Resources: its settings asset,
    /// its shaders and its default font asset. A Unity Editor session imports them into the
    /// project, so <see cref="Create"/> checks for them first and stops with a clear message
    /// when one is missing.
    /// </para>
    /// </remarks>
    public sealed class GameFonts : IDisposable
    {
        /// <summary>The Resources path of the Selawik font file.</summary>
        private const string GameFontPath = "NetRumble/UI/Fonts/selawk";

        /// <summary>The system font family of the first fallback, which the device finds by name.</summary>
        private const string SystemFamily = "Segoe UI";

        /// <summary>The regular face, as MonoGame's sprite fonts ask for Regular.</summary>
        private const string SystemStyle = "Regular";

        /// <summary>The start of each log line about the fonts of the screens.</summary>
        public const string LogPrefix = "NetRumble fonts: ";

        /// <summary>The shader that TextMeshPro gives each font asset that it makes at run time.</summary>
        private const string DistanceFieldShader = "TextMeshPro/Mobile/Distance Field";

        private const string ImportAdvice =
            "Import the TextMeshPro Essential Resources into NetRumble in the Unity Editor.";

        /// <summary>
        /// Owned: this class made it at run time, so this class destroys it. Null when Selawik did not load.
        /// </summary>
        private readonly TMP_FontAsset? _ownedGameFont;

        /// <summary>
        /// Owned: this class made it at run time, so this class destroys it. Null when the device
        /// has no Segoe UI that TextMeshPro can read.
        /// </summary>
        private readonly TMP_FontAsset? _ownedSystemFont;

        /// <summary>Borrowed from TextMeshPro's settings: this class uses it and never destroys it.</summary>
        private readonly TMP_FontAsset _borrowedDefaultFont;

        private bool _disposed;

        private GameFonts(
            TMP_FontAsset? ownedGameFont,
            TMP_FontAsset? ownedSystemFont,
            TMP_FontAsset borrowedDefaultFont)
        {
            _ownedGameFont = ownedGameFont;
            _ownedSystemFont = ownedSystemFont;
            _borrowedDefaultFont = borrowedDefaultFont;
        }

        /// <summary>
        /// The font asset of every text: Selawik with its fallbacks, or the first fallback that
        /// this class could make when Selawik did not load.
        /// </summary>
        public TMP_FontAsset FontAsset => _ownedGameFont != null
            ? _ownedGameFont
            : _ownedSystemFont != null ? _ownedSystemFont : _borrowedDefaultFont;

        /// <summary>
        /// Makes the Selawik font asset, with Segoe UI and TextMeshPro's default font asset as its fallbacks.
        /// </summary>
        /// <exception cref="InvalidOperationException">The TextMeshPro Essential Resources are missing.</exception>
        public static GameFonts Create()
        {
            if (TMP_Settings.instance == null)
            {
                throw new InvalidOperationException(
                    $"TextMeshPro has no settings asset, so it cannot make a font. {ImportAdvice}");
            }

            if (Shader.Find(DistanceFieldShader) == null)
            {
                throw new InvalidOperationException(
                    $"TextMeshPro has no shader {DistanceFieldShader}, so it cannot make a font. {ImportAdvice}");
            }

            var borrowedDefaultFont = TMP_Settings.defaultFontAsset;

            if (borrowedDefaultFont == null)
            {
                throw new InvalidOperationException(
                    $"TextMeshPro's settings name no default font asset, so the screens have no fallback font. {ImportAdvice}");
            }

            var ownedSystemFont = TMP_FontAsset.CreateFontAsset(SystemFamily, SystemStyle);

            if (ownedSystemFont != null)
            {
                ownedSystemFont.fallbackFontAssetTable = new List<TMP_FontAsset> { borrowedDefaultFont };
            }

            var ownedGameFont = CreateGameFont();

            if (ownedGameFont == null)
            {
                LogNoGameFont(ownedSystemFont != null ? Describe(ownedSystemFont) : borrowedDefaultFont.name);
                return new GameFonts(null, ownedSystemFont, borrowedDefaultFont);
            }

            ownedGameFont.fallbackFontAssetTable = ownedSystemFont != null
                ? new List<TMP_FontAsset> { ownedSystemFont, borrowedDefaultFont }
                : new List<TMP_FontAsset> { borrowedDefaultFont };
            return new GameFonts(ownedGameFont, ownedSystemFont, borrowedDefaultFont);
        }
        /// <summary>
        /// Adds the glyphs of <paramref name="text"/> to the atlases, and finds each character
        /// that no font of the chain has. TextMeshPro searches the font asset, then its fallbacks
        /// with their own fallbacks, then the fallback fonts and the default font of its
        /// settings. It adds a glyph only to a dynamic font asset.
        /// </summary>
        /// <param name="missingCharacters">The code points that no font has.
        /// Empty when every character has a glyph.</param>
        /// <returns>True when every character of the text has a glyph.</returns>
        public bool TryAddCharacters(string text, out uint[] missingCharacters)
        {
            var found = FontAsset.HasCharacters(text, out var missing, searchFallbacks: true, tryAddCharacter: true);
            missingCharacters = missing ?? Array.Empty<uint>();
            return found;
        }

        /// <summary>
        /// The number of characters of <paramref name="text"/> that no font of the chain has,
        /// or -1 when TextMeshPro cannot check, because the font asset has no character table.
        /// Like <see cref="TryAddCharacters"/>, it adds the glyphs that it finds to the atlases.
        /// </summary>
        public int CountMissingGlyphs(string text)
        {
            if (TryAddCharacters(text ?? throw new ArgumentNullException(nameof(text)), out var missing))
            {
                return 0;
            }

            return missing.Length == 0 ? -1 : missing.Length;
        }

        /// <summary>The fonts in use, for a log line.</summary>
        public override string ToString()
        {
            var fallbacks = _ownedSystemFont != null
                ? $"{Describe(_ownedSystemFont)} and TextMeshPro's default font {_borrowedDefaultFont.name}"
                : $"TextMeshPro's default font {_borrowedDefaultFont.name}, because TextMeshPro could not make {SystemFamily} {SystemStyle}";

            return _ownedGameFont != null
                ? $"{Describe(_ownedGameFont)}, with {fallbacks} as its fallbacks"
                : $"{Describe(FontAsset)}, because Selawik did not load, with {fallbacks}";
        }

        /// <summary>
        /// Destroys the Selawik and Segoe UI font assets, the only font assets that this class
        /// made. A TextMeshPro font asset destroys its own material and atlas textures when it
        /// is destroyed. The borrowed default font asset, with its material and atlas textures,
        /// stays. A second call does nothing.
        /// </summary>
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            DestroyOwnedFont(_ownedGameFont);
            DestroyOwnedFont(_ownedSystemFont);
        }

        /// <summary>
        /// Makes the Selawik font asset from the font file in Resources, or null when it does not load.
        /// </summary>
        private static TMP_FontAsset? CreateGameFont()
        {
            var font = Resources.Load<Font>(GameFontPath);
            return font == null ? null : TMP_FontAsset.CreateFontAsset(font);
        }

        private static string Describe(TMP_FontAsset font) => $"{font.faceInfo.familyName} {font.faceInfo.styleName}";

        /// <summary>Says why the screens draw every text with a fallback font.</summary>
        private static void LogNoGameFont(string fallbackName)
        {
            Debug.LogWarning(
                $"{LogPrefix}Selawik did not load from Resources/{GameFontPath}, so the screens use {fallbackName}.");
        }

        /// <summary>
        /// Destroys a font asset that this class made. A Unity Editor session can also make the
        /// fonts outside Play mode, to check them, and there only an immediate destroy works.
        /// </summary>
        private static void DestroyOwnedFont(TMP_FontAsset? ownedFont)
        {
            // Unity may have destroyed it already, for example when the game quits.
            if (ownedFont == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                UnityEngine.Object.Destroy(ownedFont);
            }
            else
            {
                UnityEngine.Object.DestroyImmediate(ownedFont);
            }
        }
    }
}