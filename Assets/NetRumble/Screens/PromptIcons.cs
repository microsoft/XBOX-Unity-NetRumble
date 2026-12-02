// The controller-button icons in the prompts: one TextMeshPro sprite asset per button texture, sized to the font.
// Ported from MonoGame NetRumble UI/ButtonPrompt.cs:40-59 (the tokens,
// their textures and the sizes) and :109-159 (an icon is a square of 1.15 line heights,
// padded by 0.12 line heights each side, centred on the line, in the text's colour).
#nullable enable

using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.TextCore;

namespace NetRumble.Screens
{
    /// <summary>
    /// The sprite assets that draw a controller button's icon inside a label's words, and the
    /// tag that names one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A label shows an icon through a <c>&lt;sprite&gt;</c> tag. Each button texture is a
    /// texture of its own, and a TextMeshPro sprite asset draws from one texture, so this class
    /// makes one sprite asset per button and chains them as the fallbacks of the first.
    /// </para>
    /// <para>
    /// The sprite assets live for the whole run, as the font of the screens does: each label of
    /// every screen points at them, and nothing makes them again.
    /// </para>
    /// </remarks>
    internal sealed class PromptIcons
    {
        /// <summary>The icon's side, in line heights: MonoGame ButtonPrompt.GlyphScale.</summary>
        private const float GlyphScale = 1.15f;

        /// <summary>The space at each side of an icon, in line heights: MonoGame ButtonPrompt.GlyphPadding.</summary>
        private const float GlyphPadding = 0.12f;

        private const string SpriteShader = "TextMeshPro/Sprite";

        /// <summary>
        /// The texture of each gamepad control name that has an icon. The names are those of
        /// the Input System in the XBOX Terminology List's forms, as ControlNames gives them.
        /// </summary>
        private static readonly IReadOnlyDictionary<string, string> Icons = new Dictionary<string, string>
        {
            ["A"] = UiArt.ControllerA,
            ["B"] = UiArt.ControllerB,
            ["X"] = UiArt.ControllerX,
            ["Y"] = UiArt.ControllerY,
            ["LB"] = UiArt.ControllerBumperLeft,
            ["RB"] = UiArt.ControllerBumperRight,
            ["Menu button"] = UiArt.ControllerMenu,
            ["View button"] = UiArt.ControllerView,
        };

        private PromptIcons(TMP_SpriteAsset spriteAsset)
        {
            SpriteAsset = spriteAsset;
        }

        /// <summary>The sprite asset of every label: the first icon, with the others as its fallbacks.</summary>
        public TMP_SpriteAsset SpriteAsset { get; }

        /// <summary>Makes the icons for text in <paramref name="font"/>.</summary>
        public static PromptIcons Create(TMP_FontAsset font)
        {
            var face = font.faceInfo;
            var shader = Shader.Find(SpriteShader);
            var assets = new List<TMP_SpriteAsset>();

            foreach (var icon in Icons)
            {
                assets.Add(CreateIcon(Name(icon.Value), UiArt.Sprite(icon.Value).texture, face, shader));
            }

            var first = assets[0];
            first.fallbackSpriteAssets = assets.GetRange(1, assets.Count - 1);
            return new PromptIcons(first);
        }

        /// <summary>
        /// The rich text of a gamepad control's prompt:
        /// the icon of <paramref name="controlName"/> when it has one, else the name itself.
        /// </summary>
        public static string Prompt(string controlName) => Icons.TryGetValue(controlName, out var path)
            ? $"<sprite name=\"{Name(path)}\" tint=1>"
            : Plain(controlName);

        /// <summary>Words that a rich-text label shows as they are.</summary>
        public static string Plain(string words) => $"<noparse>{words}</noparse>";

        private static string Name(string path) => path.Substring(path.LastIndexOf('/') + 1);

        /// <summary>
        /// A sprite asset of one icon. TextMeshPro scales a sprite of an asset without a point
        /// size to the font: a glyph's height in texels becomes the font's ascent, times the
        /// glyph's scale. So the glyph's scale makes the icon 1.15 line heights high, and its
        /// metrics, in texels, give the padding and centre it on the middle of the line.
        /// </summary>
        private static TMP_SpriteAsset CreateIcon(string name, Texture2D texture, FaceInfo face, Shader shader)
        {
            // MonoGame draws each icon as a square, so the glyph is as wide as it is high.
            var side = (float)texture.height;
            var unitsPerTexel = GlyphScale * face.lineHeight / side;
            var padding = GlyphPadding * face.lineHeight / unitsPerTexel;
            var middle = (face.ascentLine + face.descentLine) * 0.5f / unitsPerTexel;
            var metrics = new GlyphMetrics(side, side, padding, middle + (side * 0.5f), side + (2f * padding));
            var glyph = new TMP_SpriteGlyph(
                0,
                metrics,
                new GlyphRect(0, 0, texture.width, texture.height),
                GlyphScale * face.lineHeight / face.ascentLine,
                0);

            var asset = ScriptableObject.CreateInstance<TMP_SpriteAsset>();
            asset.name = name;
            asset.hideFlags = HideFlags.DontSave;
            asset.spriteSheet = texture;
            asset.spriteGlyphTable.Add(glyph);
            asset.spriteCharacterTable.Add(new TMP_SpriteCharacter(0xFFFE, asset, glyph) { name = name });

            // The lookup tables come first: TextMeshPro takes a sprite asset that has a material
            // and no version for one of its first format, and rebuilds its tables from that format.
            asset.UpdateLookupTables();

            var material = new Material(shader) { hideFlags = HideFlags.DontSave };
            material.SetTexture(ShaderUtilities.ID_MainTex, texture);
            asset.material = material;
            return asset;
        }
    }
}
